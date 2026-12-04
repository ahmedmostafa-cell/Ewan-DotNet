using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ewan.Application.Storage;
using Ewan.Infrastructure.Storage;
using Ewan.UnitTests.Infrastructure;
using SkiaSharp;

namespace Ewan.UnitTests.Storage;

/// <summary>
/// Spec S-011 / design D13: uploads are typed, named, placed, re-encoded and addressed as origin/release Laravel does
/// (tools/compat/storage-parity-probe.php ran the release helpers on a temp root).
/// </summary>
[Trait("Category", "S011")]
public sealed class StorageParityTests : IDisposable
{
    private static readonly JsonObject Recorded = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "Storage", "storage-parity.expected.json")))!.AsObject();

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ewan-storage-" + Guid.NewGuid().ToString("N"));

    public static TheoryData<string> Files => new(Recorded["files"]!.AsObject().Select(f => f.Key));

    public static TheoryData<string, string> UploadCases => new(Recorded["uploads"]!.AsObject()
        .SelectMany(d => d.Value!.AsObject().Where(u => u.Key is not ("array" or "uploadFile" or "photo.jpg resized width=15")).Select(u => (d.Key, u.Key))));

    public static TheoryData<int> Urls => new(Enumerable.Range(0, Recorded["urls"]!.AsArray().Count));

    [Theory]
    [MemberData(nameof(Files))]
    public void Types_and_hash_names_match_laravel(string name)
    {
        var f = Recorded["files"]![name]!;
        var bytes = Convert.FromBase64String((string)f["bytesBase64"]!);

        LaravelFileTypes.MimeType(bytes).Should().Be((string)f["mime"]!);
        LaravelFileTypes.GuessExtension((string)f["mime"]!).Should().Be((string?)f["guessedExtension"]);
        LaravelFileTypes.HashName(bytes).Should().MatchRegex(Shape((string)f["hashNameShape"]!));
    }

    [Theory]
    [MemberData(nameof(UploadCases))]
    public void Images_are_stored_like_upload_img(string disk, string original)
    {
        var recorded = Recorded["uploads"]![disk]![original]!;
        var uploads = Uploads(disk, out var diskRoot);
        var file = Upload(original);

        if (recorded["exception"] is not null)
        {
            FluentActions.Invoking(() => uploads.UploadImage(file, "categories")).Should().Throw<Exception>("Laravel answers 500");
            return;
        }

        var name = uploads.UploadImage(file, "categories");
        var stored = File.ReadAllBytes(Path.Combine(diskRoot, "images", "categories", name));
        using var image = SKBitmap.Decode(stored);

        name.Should().MatchRegex(Shape((string)recorded["nameShape"]!));
        LaravelFileTypes.MimeType(stored).Replace("x-ms-bmp", "bmp", StringComparison.Ordinal).Should().Be((string)recorded["storedMime"]!);
        (image.Width, image.Height).Should().Be(((int)recorded["width"]!, (int)recorded["height"]!));
        if (LaravelFileTypes.MimeType(file.Content) == "image/gif")
        {
            stored.Should().Equal(file.Content, "GIFs are stored as uploaded");
        }
        else
        {
            stored.Should().NotEqual(file.Content, "every other image is re-encoded");
        }
    }

    [Fact]
    public void Arrays_and_files_follow_the_release_helpers()
    {
        foreach (var disk in new[] { "local", "public" })
        {
            var uploads = Uploads(disk, out var diskRoot);
            var array = Recorded["uploads"]![disk]!["array"]!.AsArray();

            var names = uploads.UploadImages([Upload("photo.png"), Upload("anim.gif")], "sliders");
            names.Should().HaveCount(array.Count);
            names.Zip(array).Should().OnlyContain(p => Regex.IsMatch(p.First, Shape((string)p.Second!["nameShape"]!)));

            var fileName = uploads.UploadFile(new UploadedFileContent("Doc Name.pdf", "application/pdf", [1, 2]), "user");
            fileName.Should().MatchRegex(Shape(((string)Recorded["uploads"]![disk]!["uploadFile"]!["nameShape"]!).Replace("{time}", "1764851400", StringComparison.Ordinal)));
            File.Exists(Path.Combine(diskRoot, "files", "user", fileName)).Should().BeTrue();
        }
    }

    [Theory]
    [MemberData(nameof(Urls))]
    public void Urls_match_public_storage_url(int index)
    {
        var u = Recorded["urls"]![index]!;
        var disk = new LocalPublicDisk(new LaravelStorageOptions { Root = _root, Driver = (string)u["disk"]!, AppUrl = (string)u["appUrl"]! });

        disk.Url((string)u["path"]!, "https://api.ewan.example").Should().Be((string)u["url"]!);
    }

    [Fact]
    public void Exists_and_delete_look_under_storage_app_public_as_the_helpers_do()
    {
        var local = new LocalPublicDisk(new LaravelStorageOptions { Root = _root, Driver = "local" });
        local.Put("images/a/x.png", [1]);
        local.Exists("images/a/x.png").Should().BeFalse("the local driver writes to storage/app, the helpers check storage/app/public");

        var pub = new LocalPublicDisk(new LaravelStorageOptions { Root = _root, Driver = "public" });
        pub.Put("/images/a/y.png", [1]);
        pub.Exists("images/a/y.png").Should().BeTrue();
        pub.Delete("images/a/y.png").Should().BeTrue();
        pub.Delete("images/a/y.png").Should().BeFalse();
        new LocalPublicDisk(new LaravelStorageOptions { Root = _root, Driver = "local", AssetUrl = "https://cdn.example/" })
            .Url("p.png", "https://ignored").Should().Be("https://cdn.example/storage/p.png");
    }

    [Fact]
    public void Edge_paths_fail_like_laravel()
    {
        FluentActions.Invoking(() => new LocalPublicDisk(new LaravelStorageOptions { Root = _root, Driver = "s3" })).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => new LocalPublicDisk(null!)).Should().Throw<ArgumentNullException>();
        var disk = new LocalPublicDisk(new LaravelStorageOptions { Root = _root, Driver = "public" });
        FluentActions.Invoking(() => disk.Put(null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => disk.Put("p", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => disk.Exists(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => disk.Delete(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => disk.Url(null!, "r")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => disk.Url("p", null!)).Should().Throw<ArgumentNullException>();

        var encoder = new SkiaImageReencoder();
        FluentActions.Invoking(() => encoder.Reencode([1, 2, 3], "image/tiff")).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => encoder.Reencode([0xFF, 0xD8, 0xFF, 0, 0], "image/jpeg")).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => encoder.Reencode(null!, "image/png")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => encoder.Reencode([], null!)).Should().Throw<ArgumentNullException>();

        var uploads = Uploads("public", out _);
        FluentActions.Invoking(() => uploads.UploadImage(null!, "f")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => uploads.UploadImage(Upload("photo.png"), null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => uploads.UploadImages(null!, "f")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => uploads.UploadFile(null!, "f")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => uploads.UploadFile(Upload("photo.png"), null!)).Should().Throw<ArgumentNullException>();
        LaravelFileTypes.GuessExtension("application/x-unknown").Should().BeNull();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private LaravelUploads Uploads(string driver, out string diskRoot)
    {
        var root = Path.Combine(_root, driver);
        diskRoot = driver == "public" ? Path.Combine(root, "public") : root;
        return new LaravelUploads(new LocalPublicDisk(new LaravelStorageOptions { Root = root, Driver = driver }), new SkiaImageReencoder(), new FixedTime());
    }

    private static UploadedFileContent Upload(string original) =>
        new(original, "application/octet-stream", Convert.FromBase64String((string)Recorded["files"]![original]!["bytesBase64"]!));

    private static string Shape(string recordedShape) =>
        "^" + Regex.Escape(recordedShape).Replace(@"\{40}", "[A-Za-z0-9]{40}", StringComparison.Ordinal)
            .Replace(@"\{uuid}", "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", StringComparison.Ordinal) + "$";

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1_764_851_400);
    }
}
