using System.IO.Compression;

namespace Ewan.API.Hosting;

/// <summary>
/// G-09 decision 3: <c>dotnet Ewan.API.dll import-storage &lt;zip path or http(s) URL&gt;</c> unpacks an uploads archive (the
/// front-end's <c>ewan-storage.zip</c> of Laravel's <c>storage/app/public</c>) into the public disk
/// (<c>{StorageRoot}/public</c>), so a restored SQL dump finds its images. The runtime image has no unzip or curl, and a
/// Railway volume cannot be written from outside, so the API image does it. A leading <c>storage/app/public/</c>,
/// <c>app/public/</c> or <c>public/</c> shared by every file is dropped; entries that would land outside the disk are refused;
/// existing files are overwritten. Nothing is read from or written to the database.
/// </summary>
public static class StorageImport
{
    private static readonly string[] Prefixes = ["storage/app/public/", "app/public/", "public/"];

    /// <summary>Imports <paramref name="source"/>; the process exit code (0 = success, 1 = failure, 2 = usage).</summary>
    public static async Task<int> RunAsync(string? source, IConfiguration configuration, HttpMessageHandler? handler, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(output);
        var root = StaticAssets.PublicDiskRoot(configuration);
        if (string.IsNullOrWhiteSpace(source) || root is null)
        {
            await output.WriteLineAsync(root is null
                ? "Refused: Laravel:StorageRoot is not set (uploaded images)."
                : $"Usage: dotnet Ewan.API.dll {HostCommands.ImportStorage} <zip path or http(s) URL>").ConfigureAwait(false);
            return 2;
        }

        Directory.CreateDirectory(root);
        var download = Uri.TryCreate(source, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"
            ? Path.Combine(Path.GetDirectoryName(root)!, $"import-{Guid.NewGuid():N}.zip")
            : null;
        try
        {
            if (download is not null)
            {
                using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
                http.Timeout = TimeSpan.FromHours(1);
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await using var file = File.Create(download);
                await response.Content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            }

            var count = Extract(download ?? source, root);
            await output.WriteLineAsync($"Imported {count} file(s) into {root}.").ConfigureAwait(false);
            return 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException)
        {
            await output.WriteLineAsync($"Failed: {e.GetType().Name}: {e.Message}").ConfigureAwait(false);
            return 1;
        }
        finally
        {
            if (download is not null)
            {
                File.Delete(download);
            }
        }
    }

    /// <summary>Unpacks the archive's files under <paramref name="root"/>; the number of files written.</summary>
    private static int Extract(string zip, string root)
    {
        using var archive = ZipFile.OpenRead(zip);
        var files = archive.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
        string Name(ZipArchiveEntry e) => e.FullName.Replace('\\', '/');
        var prefix = Prefixes.FirstOrDefault(p => files.Count > 0 && files.TrueForAll(e => Name(e).StartsWith(p, StringComparison.OrdinalIgnoreCase))) ?? "";
        var full = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var targets = files.Select(e => (Entry: e, Target: Path.GetFullPath(Path.Combine(full, Name(e)[prefix.Length..])))).ToList();

        // Every path is checked before the first file is written, so a refused archive leaves the disk untouched.
        if (targets.Find(t => !t.Target.StartsWith(full, StringComparison.Ordinal)) is { Entry: { } outside })
        {
            throw new InvalidDataException($"'{outside.FullName}' points outside the public disk.");
        }

        foreach (var (entry, target) in targets)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }

        return targets.Count;
    }
}
