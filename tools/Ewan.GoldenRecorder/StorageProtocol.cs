using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Storage;
using Ewan.Golden;
using Ewan.Infrastructure.Storage;

namespace Ewan.GoldenRecorder;

/// <summary>
/// Design D13/D25 cross-runtime storage test: Laravel origin/release (php-fpm as www-data, nginx) and .NET's
/// <see cref="LaravelUploads"/> share one <c>storage/app</c> directory (bind mount) with FILESYSTEM_DRIVER=public.
/// .NET-written uploads are served by Laravel byte-for-byte (rollback guarantee); Laravel-written uploads are seen and
/// deleted by .NET; Laravel deletes .NET's files; URLs agree. Writes
/// tests/Ewan.ContractTests/Storage/storage-protocol.evidence.json; exit code 1 on any failed check.
/// </summary>
internal static class StorageProtocol
{
    private const string Bootstrap = "require 'vendor/autoload.php'; $app = require 'bootstrap/app.php'; $app->make(Illuminate\\Contracts\\Console\\Kernel::class)->bootstrap(); ";

    public static async Task<int> RunAsync(LaravelTarget laravel, string repo, CancellationToken ct)
    {
        var checks = new JsonArray();
        var failures = 0;
        void Check(string name, object? expected, object? actual)
        {
            var pass = Equals(expected, actual);
            failures += pass ? 0 : 1;
            checks.Add(new JsonObject { ["check"] = name, ["expected"] = expected?.ToString(), ["actual"] = actual?.ToString(), ["pass"] = pass });
            Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}: expected {expected}, got {actual}");
        }

        var shared = Path.Combine(Path.GetTempPath(), "ewan-shared-storage-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(shared, "public"));
        await laravel.ReplaceLaravelAsync("storage", _ => { }, new Dictionary<string, string> { ["FILESYSTEM_DRIVER"] = "public" }, ct, shared).ConfigureAwait(false);

        var corpus = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(repo, "tests", "Ewan.UnitTests", "Storage", "storage-parity.expected.json"), ct).ConfigureAwait(false))!;
        byte[] Sample(string name) => Convert.FromBase64String((string)corpus["files"]![name]!["bytesBase64"]!);
        var disk = new LocalPublicDisk(new LaravelStorageOptions { Root = shared, Driver = "public", AppUrl = RecordingEnvironment.AppUrl });
        var uploads = new LaravelUploads(disk, new SkiaImageReencoder(), TimeProvider.System);

        // .NET writes, Laravel serves (what a rollback relies on).
        foreach (var sample in new[] { "photo.jpg", "anim.gif" })
        {
            var name = uploads.UploadImage(new UploadedFileContent(sample, "application/octet-stream", Sample(sample)), "categories");
            var written = await File.ReadAllBytesAsync(Path.Combine(shared, "public", "images", "categories", name), ct).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Get, "storage/images/categories/" + Uri.EscapeDataString(name));
            request.Headers.Host = RecordingEnvironment.Host;
            using var response = await laravel.Http.SendAsync(request, ct).ConfigureAwait(false);
            Check($"laravel serves .NET upload ({sample})", "200 bytes-equal", $"{(int)response.StatusCode} {((await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false)).SequenceEqual(written) ? "bytes-equal" : "bytes-differ")}");
            var laravelUrl = (await Php(laravel, $"echo public_storage_url('images/categories/{name}');", ct).ConfigureAwait(false)).Trim();
            Check($"URL agrees ({sample})", laravelUrl, disk.Url("images/categories/" + name, "http://unused"));
        }

        // Laravel writes (as php-fpm's user), .NET sees and deletes.
        await laravel.CopyAsync(Sample("photo.png"), "/tmp/sample.png", ct).ConfigureAwait(false);
        var laravelName = (await Php(laravel, "echo uploadImg(new Illuminate\\Http\\UploadedFile('/tmp/sample.png', 'sample.png', null, null, true), 'sliders');", ct).ConfigureAwait(false)).Trim();
        Check("laravel upload name shape", true, System.Text.RegularExpressions.Regex.IsMatch(laravelName, "^[A-Za-z0-9]{40}\\.png$"));
        Check(".NET sees Laravel upload", true, disk.Exists("images/sliders/" + laravelName));
        var modes = (await laravel.ExecAsync(["sh", "-c", $"stat -c '%a %U' /var/www/html/storage/app/public/images /var/www/html/storage/app/public/images/sliders /var/www/html/storage/app/public/images/sliders/{laravelName}"], ct).ConfigureAwait(false)).Stdout.Trim();
        Check(".NET deletes Laravel upload", true, disk.Delete("images/sliders/" + laravelName));
        Check("laravel sees the deletion", "no", (await Php(laravel, $"echo public_storage_exists('images/sliders/{laravelName}') ? 'yes' : 'no';", ct).ConfigureAwait(false)).Trim());

        // Laravel deletes a .NET upload.
        var dotnetName = uploads.UploadImage(new UploadedFileContent("photo.webp", "image/webp", Sample("photo.webp")), "providers");
        Check("laravel deletes .NET upload", "1", (await Php(laravel, $"echo (int) public_storage_delete('images/providers/{dotnetName}');", ct).ConfigureAwait(false)).Trim());
        Check(".NET sees the deletion", false, disk.Exists("images/providers/" + dotnetName));

        var evidence = new JsonObject
        {
            ["laravelRef"] = laravel.LaravelRef,
            ["recordedAtUtc"] = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["filesystemDriver"] = "public",
            ["laravelModes"] = "images, images/sliders, file (mode owner): " + modes.Replace('\n', ';'),
            ["checks"] = checks,
            ["failures"] = failures,
        };
        var path = Path.Combine(repo, "tests", "Ewan.ContractTests", "Storage", "storage-protocol.evidence.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, evidence.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true, NewLine = "\n" }) + "\n", ct).ConfigureAwait(false);
        Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed → {Path.GetRelativePath(repo, path)}");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>Runs PHP in the booted app as www-data (php-fpm's user), from the app root.</summary>
    private static async Task<string> Php(LaravelTarget laravel, string code, CancellationToken ct)
    {
        var script = "cd /var/www/html && php -r " + Quote(Bootstrap + code);
        var result = await laravel.ExecAsync(["su", "-s", "/bin/sh", "www-data", "-c", script], ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"php failed ({result.ExitCode}): {result.Stderr}");
        }

        return result.Stdout;
    }

    private static string Quote(string text) => "'" + text.Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";
}
