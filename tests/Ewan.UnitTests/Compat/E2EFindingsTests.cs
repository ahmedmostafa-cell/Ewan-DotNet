using System.Text;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Input;
using Ewan.Application.Errors;
using Ewan.Application.Storage;
using Ewan.Infrastructure.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace Ewan.UnitTests.Compat;

/// <summary>Spec E-01: the backend findings of the E2E run — E2E-02 (unreadable image → 422) and E2E-03 (aborted requests).</summary>
[Trait("Category", "E01")]
public sealed class E2EFindingsTests
{
    private static readonly byte[] PngHeaderAndJunk = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];

    [Fact]
    public void A_png_that_cannot_be_decoded_is_the_clients_error_and_nothing_is_stored()
    {
        var disk = new RecordingDisk();
        var uploads = new LaravelUploads(disk, new SkiaImageReencoder(), TimeProvider.System);

        FluentActions.Invoking(() => uploads.UploadImage(new UploadedFileContent("x.png", "image/png", PngHeaderAndJunk) { FieldName = "image" }, "coupons"))
            .Should().Throw<UnreadableImageException>()
            .Where(e => e.Field == "image" && e.InnerException is InvalidOperationException);
        disk.Puts.Should().BeEmpty();
    }

    [Fact]
    public void A_type_the_pipeline_cannot_write_is_unreadable_too_and_other_failures_still_propagate()
    {
        var file = new UploadedFileContent("x.png", "image/png", PngHeaderAndJunk);
        file.FieldName.Should().BeNull("files built outside a request have no field");

        FluentActions.Invoking(() => new LaravelUploads(new RecordingDisk(), new ThrowingReencoder(new NotSupportedException()), TimeProvider.System).UploadImage(file, "f"))
            .Should().Throw<UnreadableImageException>().Where(e => e.Field == null && e.InnerException is NotSupportedException);
        FluentActions.Invoking(() => new LaravelUploads(new RecordingDisk(), new ThrowingReencoder(new ArgumentException("bug")), TimeProvider.System).UploadImage(file, "f"))
            .Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("image", 0, "image")]
    [InlineData("images[]", 2, "images.2")]
    [InlineData("product_details[0][images][]", 1, "product_details.0.images.1")]
    [InlineData("a[b][c]", 0, "a.b.c")]
    [InlineData("a[b", 0, "a[b")]
    [InlineData("a[b]x", 0, "a[b]x")]
    [InlineData("[a]", 0, "[a]")]
    public void Field_names_become_laravel_dotted_paths(string name, int index, string expected) =>
        RequestInputReader.FieldPath(name, index).Should().Be(expected);

    [Fact]
    public async Task The_reader_records_each_files_field_with_php_array_positions()
    {
        const string boundary = "b0";
        var body = new StringBuilder();
        foreach (var name in new[] { "image", "images[]", "images[]" })
        {
            body.Append("--").Append(boundary).Append("\r\nContent-Disposition: form-data; name=\"").Append(name)
                .Append("\"; filename=\"x.png\"\r\nContent-Type: image/png\r\n\r\nPNG\r\n");
        }

        body.Append("--").Append(boundary).Append("--\r\n");
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = "multipart/form-data; boundary=" + boundary;
        context.Request.Body = new MemoryStream(Encoding.ASCII.GetBytes(body.ToString()));

        var (_, files) = await RequestInputReader.BodyAndFilesAsync(context.Request, new UploadLimits(2, 10), CancellationToken.None);
        var input = new LaravelInput(new PhpMap(), null, files);

        ((UploadedFileContent)input.Get("image")!).FieldName.Should().Be("image");
        ((UploadedFileContent)input.Get("images.0")!).FieldName.Should().Be("images.0");
        ((UploadedFileContent)input.Get("images.1")!).FieldName.Should().Be("images.1");
        ((UploadedFileContent)input.Get("images.1")!).Error.Should().Be(UploadedFileContent.ErrorIniSize, "over the 2-byte limit");
    }

    [Theory]
    [InlineData("en", "image", "{\"message\":\"The given data was invalid.\",\"errors\":{\"image\":[\"The image must be an image.\"]}}")]
    [InlineData("en", null, "{\"message\":\"The given data was invalid.\",\"errors\":{\"image\":[\"The image must be an image.\"]}}")]
    [InlineData("en", "images.0", "{\"message\":\"The given data was invalid.\",\"errors\":{\"images.0\":[\"The images.0 must be an image.\"]}}")]
    public async Task An_unreadable_image_answers_422_on_its_field(string language, string? field, string expected)
    {
        var context = Context();
        context.Request.Headers.AcceptLanguage = language;
        var logger = new CapturingLogger();

        await new LaravelExceptionMiddleware(_ => throw new UnreadableImageException(field, new InvalidOperationException()), logger).InvokeAsync(context);

        context.Response.StatusCode.Should().Be(422);
        Body(context).Should().Be(expected);
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task The_arabic_message_is_laravels_translated_image_rule()
    {
        var context = Context();

        await new LaravelExceptionMiddleware(_ => throw new UnreadableImageException("image", new InvalidOperationException()), new CapturingLogger()).InvokeAsync(context);

        context.Response.StatusCode.Should().Be(422);
        var message = (string)System.Text.Json.Nodes.JsonNode.Parse(Body(context))!["errors"]!["image"]![0]!;
        message.Should().StartWith("يجب أن يكون").And.EndWith("صورة.").And.NotContain(":attribute");
    }

    [Fact]
    public async Task A_cancellation_caused_by_the_client_leaving_ends_quietly_with_499()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = Context();
        context.RequestAborted = aborted.Token;
        var logger = new CapturingLogger();

        await new LaravelExceptionMiddleware(_ => throw new OperationCanceledException(aborted.Token), logger).InvokeAsync(context);

        context.Response.StatusCode.Should().Be(LaravelExceptionMiddleware.StatusClientClosedRequest);
        Body(context).Should().BeEmpty();
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Debug);

        var started = Context();
        started.RequestAborted = aborted.Token;
        started.Features.Set<IHttpResponseFeature>(new StartedResponse());
        await new LaravelExceptionMiddleware(_ => throw new TaskCanceledException(), logger).InvokeAsync(started);
        started.Response.StatusCode.Should().Be(200, "a started response is left as it is; nobody reads it");
    }

    [Fact]
    public async Task A_cancellation_without_an_aborted_request_is_still_a_logged_500()
    {
        var context = Context();
        var logger = new CapturingLogger();

        await new LaravelExceptionMiddleware(_ => throw new OperationCanceledException(), logger).InvokeAsync(context);

        context.Response.StatusCode.Should().Be(500);
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Error);
    }

    private static DefaultHttpContext Context() =>
        new() { Request = { Path = "/api/dashboard/coupon", Method = "POST" }, Response = { Body = new MemoryStream() } };

    private static string Body(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body).ReadToEnd();
    }

    private sealed class StartedResponse : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class ThrowingReencoder(Exception exception) : IImageReencoder
    {
        public byte[] Reencode(byte[] content, string mimeType) => throw exception;
    }

    private sealed class RecordingDisk : IPublicDisk
    {
        public List<string> Puts { get; } = [];

        public void Put(string path, byte[] contents) => Puts.Add(path);

        public bool Exists(string path) => false;

        public byte[]? Read(string path) => null;

        public bool Delete(string path) => false;

        public string Url(string path, string requestRoot) => path;
    }

    private sealed class CapturingLogger : ILogger<LaravelExceptionMiddleware>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception));
    }
}
