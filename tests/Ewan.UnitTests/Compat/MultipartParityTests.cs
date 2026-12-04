using System.Text.Json.Nodes;
using Ewan.API.Compat.Input;
using Ewan.Application.Storage;
using Ewan.UnitTests.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace Ewan.UnitTests.Compat;

/// <summary>
/// Spec S-011: multipart file parts become the files bag exactly as PHP's rfc1867 + Symfony + Laravel shape them —
/// recorded through a real <c>php -S</c> server (tools/compat/multipart-probe; limits shrunk to 1K / 3 files).
/// </summary>
[Trait("Category", "S011")]
public sealed class MultipartParityTests
{
    private static readonly JsonObject Recorded = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "Compat", "multipart-parity.expected.json")))!.AsObject();

    private static readonly UploadLimits ProbeLimits = new(1024, 3);

    public static TheoryData<string> Cases => new(Recorded["cases"]!.AsArray().Select(c => (string)c!["name"]!));

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Files_bag_and_all_match_laravel(string name)
    {
        var c = Recorded["cases"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = (string)c["contentType"]!;
        context.Request.Body = new MemoryStream(Convert.FromBase64String((string)c["bodyBase64"]!));

        var (body, files) = await RequestInputReader.BodyAndFilesAsync(context.Request, ProbeLimits, CancellationToken.None);
        var input = new LaravelInput(body, null, files);

        JsonNode.DeepEquals(Describe(input.All), c["laravel"]!["all"]).Should().BeTrue($"{name}: {Describe(input.All).ToJsonString()} vs {c["laravel"]!["all"]!.ToJsonString()}");
        input.HasFile("image").Should().Be((bool)c["laravel"]!["hasFile"]!["image"]!);
        input.HasFile("avatar").Should().Be((bool)c["laravel"]!["hasFile"]!["avatar"]!);
    }

    [Fact]
    public void Production_limits_follow_the_release_php_ini()
    {
        RequestInputReader.ProductionLimits.Should().Be(new UploadLimits(20L * 1024 * 1024, 20));
        var input = new LaravelInput(new PhpMap(), null, Map(("list", Map((0L, new UploadedFileContent("a", "image/png", [], UploadedFileContent.ErrorIniSize)), (1L, new UploadedFileContent("b", "image/png", [1]))))));

        input.HasFile("list").Should().BeTrue("one valid file in a list is enough");
        input.HasFile("missing").Should().BeFalse();
        new LaravelInput(new PhpMap(), null, Map(("x", "text"))).HasFile("x").Should().BeFalse();
        FluentActions.Invoking(() => new UploadedFileContent(null!, "m", [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new UploadedFileContent("n", null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new UploadedFileContent("n", "m", null!)).Should().Throw<ArgumentNullException>();
    }

    private static PhpMap Map(params (object Key, object? Value)[] entries)
    {
        var map = new PhpMap();
        foreach (var (key, value) in entries)
        {
            map.Set(key, value);
        }

        return map;
    }

    /// <summary>The probe router's <c>$describe</c>, in C#.</summary>
    private static JsonObject Describe(object? value) => value switch
    {
        UploadedFileContent file => new JsonObject
        {
            ["file"] = file.ClientOriginalName,
            ["clientMime"] = file.ClientMimeType,
            ["size"] = file.IsValid ? file.Length : 0,
            ["error"] = file.Error,
            ["valid"] = file.IsValid,
        },
        PhpMap map => new JsonObject
        {
            ["array"] = new JsonArray(map.Entries.Select(e => (JsonNode)new JsonArray(
                e.Key is long number ? JsonValue.Create(number) : JsonValue.Create((string)e.Key), Describe(e.Value))).ToArray()),
        },
        _ => new JsonObject { ["scalar"] = JsonValue.Create(value) },
    };
}
