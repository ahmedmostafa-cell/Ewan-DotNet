using Ewan.Application.Storage;

namespace Ewan.Infrastructure.Storage;

/// <summary>Laravel filesystem settings shared with the Laravel container (design D25; env-provided).</summary>
public sealed class LaravelStorageOptions
{
    /// <summary>Absolute path of Laravel's <c>storage/app</c> (the shared Railway volume).</summary>
    public string Root { get; set; } = "";

    /// <summary><c>FILESYSTEM_DRIVER</c>: <c>local</c> (Laravel's default) or <c>public</c>. Production value: S-015.</summary>
    public string Driver { get; set; } = "local";

    /// <summary><c>APP_URL</c>, used verbatim by the public disk's URL (a trailing slash gives Laravel's <c>//</c>).</summary>
    public string AppUrl { get; set; } = "";

    /// <summary><c>ASSET_URL</c>; when empty, <c>asset()</c> uses the request's scheme and host.</summary>
    public string? AssetUrl { get; set; }
}

/// <summary>
/// origin/release disk behaviour (D13): writes go to the default disk (<c>local</c> = <c>storage/app</c>,
/// <c>public</c> = <c>storage/app/public</c>); the <c>public_storage_exists/delete</c> helpers always look under
/// <c>storage/app/public</c> (as Laravel's do for the local driver); URLs: local → <c>asset('storage/'.$path)</c>
/// (request host), public → <c>APP_URL/storage</c> + path. Directories 0755, files 0644 (Flysystem public visibility).
/// </summary>
public sealed class LocalPublicDisk : IPublicDisk
{
    private readonly LaravelStorageOptions _options;
    private readonly string _diskRoot;
    private readonly string _publicRoot;

    public LocalPublicDisk(LaravelStorageOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _publicRoot = Path.Combine(options.Root, "public");
        _diskRoot = options.Driver switch
        {
            "local" => options.Root,
            "public" => _publicRoot,
            _ => throw new NotSupportedException($"FILESYSTEM_DRIVER '{options.Driver}' is not supported by the shared-volume design (D25)."),
        };
    }

    public void Put(string path, byte[] contents)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(contents);
        var full = Full(_diskRoot, path);
        CreateDirectories(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, contents);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(full, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    public byte[]? Read(string path)
    {
        var full = Full(_diskRoot, path ?? throw new ArgumentNullException(nameof(path)));
        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    public bool Exists(string path) => File.Exists(Full(_publicRoot, path ?? throw new ArgumentNullException(nameof(path))));

    public bool Delete(string path)
    {
        var full = Full(_publicRoot, path ?? throw new ArgumentNullException(nameof(path)));
        if (!File.Exists(full))
        {
            return false;
        }

        File.Delete(full);
        return true;
    }

    public string Url(string path, string requestRoot)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(requestRoot);
        var relative = path.TrimStart('/');
        return _options.Driver == "local"
            ? (string.IsNullOrEmpty(_options.AssetUrl) ? requestRoot : _options.AssetUrl).TrimEnd('/') + "/" + ("storage/" + relative).Trim('/')
            : (_options.AppUrl + "/storage").TrimEnd('/') + "/" + relative;
    }

    private static string Full(string root, string path) => Path.Combine(root, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    private static void CreateDirectories(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
            return;
        }

        Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }
}
