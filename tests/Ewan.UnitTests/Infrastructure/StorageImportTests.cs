using System.IO.Compression;
using System.Net;
using System.Text;
using Ewan.API.Hosting;
using Microsoft.Extensions.Configuration;

namespace Ewan.UnitTests.Infrastructure;

/// <summary>G-09 decision 3: <c>import-storage</c> unpacks an uploads archive into the public disk.</summary>
[Trait("Category", "G09")]
public sealed class StorageImportTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ewan-g09-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Disk => Path.Combine(_root, "public");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private IConfiguration Config(bool withRoot = true) => new ConfigurationBuilder()
        .AddInMemoryCollection(withRoot ? [new KeyValuePair<string, string?>("Laravel:StorageRoot", _root)] : []).Build();

    private string Zip(params string[] names)
    {
        var path = Path.Combine(_root, $"in-{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var name in names)
        {
            if (name.EndsWith('/'))
            {
                archive.CreateEntry(name);
                continue;
            }

            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write("bytes of " + name);
        }

        return path;
    }

    private async Task<(int Code, string Output)> RunAsync(string? source, IConfiguration? config = null, HttpMessageHandler? handler = null)
    {
        var output = new StringWriter();
        var code = await StorageImport.RunAsync(source, config ?? Config(), handler, output, Ct);
        return (code, output.ToString());
    }

    [Fact]
    public async Task A_laravel_storage_archive_lands_under_the_public_disk_and_overwrites()
    {
        Directory.CreateDirectory(Path.Combine(Disk, "products"));
        await File.WriteAllTextAsync(Path.Combine(Disk, "products", "a.png"), "old", Ct);

        var (code, output) = await RunAsync(Zip("storage/app/public/", "storage/app/public/products/a.png", "storage/app/public/users/b.jpg"));

        (code, output.Trim()).Should().Be((0, $"Imported 2 file(s) into {Disk}."));
        (await File.ReadAllTextAsync(Path.Combine(Disk, "products", "a.png"), Ct)).Should().Be("bytes of storage/app/public/products/a.png");
        File.Exists(Path.Combine(Disk, "users", "b.jpg")).Should().BeTrue();
    }

    [Theory]
    [InlineData("public/products/c.png", "products/c.png")]
    [InlineData("app/public/products/c.png", "products/c.png")]
    [InlineData("products/c.png", "products/c.png")]
    public async Task A_shared_storage_prefix_is_dropped_and_a_plain_archive_kept(string entry, string expected)
    {
        (await RunAsync(Zip(entry))).Code.Should().Be(0);
        File.Exists(Path.Combine(Disk, expected)).Should().BeTrue();
    }

    [Fact]
    public async Task An_entry_outside_the_disk_refuses_the_whole_archive()
    {
        var (code, output) = await RunAsync(Zip("products/ok.png", "../escape.png"));

        (code, output).Should().Match<(int, string)>(r => r.Item1 == 1 && r.Item2.Contains("outside the public disk", StringComparison.Ordinal));
        File.Exists(Path.Combine(Disk, "products", "ok.png")).Should().BeFalse("nothing is written when one entry is refused");
        File.Exists(Path.Combine(_root, "escape.png")).Should().BeFalse();
    }

    [Fact]
    public async Task A_url_is_downloaded_into_the_volume_then_removed()
    {
        var bytes = await File.ReadAllBytesAsync(Zip("public/sliders/s.png"), Ct);
        using var handler = new Stub(HttpStatusCode.OK, bytes);

        (await RunAsync("https://files.example/ewan-storage.zip", handler: handler)).Code.Should().Be(0);

        handler.Asked.Should().Be(new Uri("https://files.example/ewan-storage.zip"));
        File.Exists(Path.Combine(Disk, "sliders", "s.png")).Should().BeTrue();
        Directory.GetFiles(_root, "import-*.zip").Should().BeEmpty("the download is deleted");
    }

    [Fact]
    public async Task A_failed_download_or_a_page_that_is_not_a_zip_is_reported()
    {
        using (var missing = new Stub(HttpStatusCode.NotFound, []))
        {
            var (code, output) = await RunAsync("http://files.example/missing.zip", handler: missing);
            (code, output).Should().Match<(int, string)>(r => r.Item1 == 1 && r.Item2.StartsWith("Failed: HttpRequestException", StringComparison.Ordinal));
        }

        using var html = new Stub(HttpStatusCode.OK, Encoding.UTF8.GetBytes("<html>confirm download</html>"));
        var (pageCode, page) = await RunAsync("https://drive.example/view", handler: html);
        (pageCode, page).Should().Match<(int, string)>(r => r.Item1 == 1 && r.Item2.StartsWith("Failed: InvalidDataException", StringComparison.Ordinal));
        Directory.GetFiles(_root, "import-*.zip").Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_file_source_or_storage_root_is_refused()
    {
        (await RunAsync(Path.Combine(_root, "none.zip"))).Should().Match<(int, string)>(r => r.Item1 == 1 && r.Item2.StartsWith("Failed: FileNotFoundException", StringComparison.Ordinal));
        (await RunAsync(null)).Should().Be((2, "Usage: dotnet Ewan.API.dll import-storage <zip path or http(s) URL>" + Environment.NewLine));
        (await RunAsync("x.zip", Config(withRoot: false))).Should().Be((2, "Refused: Laravel:StorageRoot is not set (uploaded images)." + Environment.NewLine));
    }

    private sealed class Stub(HttpStatusCode status, byte[] body) : HttpMessageHandler
    {
        public Uri? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }
}
