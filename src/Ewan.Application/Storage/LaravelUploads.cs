using Ewan.Application.Errors;

namespace Ewan.Application.Storage;

/// <summary>The default filesystem disk as Ewan's storage helpers use it (design D13/D25: the shared volume).</summary>
public interface IPublicDisk
{
    /// <summary><c>Storage::disk(default)-&gt;put($path, $contents)</c>.</summary>
    void Put(string path, byte[] contents);

    /// <summary><c>public_storage_exists($path)</c>.</summary>
    bool Exists(string path);

    /// <summary><c>public_storage_delete($path)</c>: false when the file is absent.</summary>
    bool Delete(string path);

    /// <summary><c>Storage::disk(default)-&gt;get($path)</c>; null when the file is absent.</summary>
    byte[]? Read(string path);

    /// <summary><c>public_storage_url($path)</c>; <paramref name="requestRoot"/> is the current request's scheme and host.</summary>
    string Url(string path, string requestRoot);
}

/// <summary>Intervention Image <c>make()-&gt;resize(own size)-&gt;encode()</c>: decode and re-encode in the same format.</summary>
public interface IImageReencoder
{
    /// <summary>Throws when the content is not a decodable image of a supported format (Laravel answers 500).</summary>
    byte[] Reencode(byte[] content, string mimeType);
}

/// <summary>
/// origin/release <c>uploadImg</c> / <c>uploadGIFImg</c> / <c>uploadFile</c> (design D13): images re-encoded at their
/// own size under <c>images/{folder}/{hashName}</c>; GIFs byte-for-byte as <c>{uuid}___{original}</c>; files as
/// <c>files/{folder}/{time}___file_{original}</c>. The stored name is returned (the DB keeps only the name).
/// </summary>
public sealed class LaravelUploads(IPublicDisk disk, IImageReencoder images, TimeProvider clock)
{
    public string UploadImage(UploadedFileContent file, string folder)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(folder);
        var mime = LaravelFileTypes.MimeType(file.Content);
        if (mime == "image/gif")
        {
            var gifName = Guid.NewGuid().ToString("D") + "___" + file.ClientOriginalName;
            disk.Put($"images/{folder}/{gifName}", file.Content);
            return gifName;
        }

        byte[] encoded;
        try
        {
            encoded = images.Reencode(file.Content, mime);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            // E-01 (E2E-02): unreadable content or a type the pipeline cannot write is the client's error, not a 500.
            throw new UnreadableImageException(file.FieldName, exception);
        }

        var name = LaravelFileTypes.HashName(file.Content);
        disk.Put($"images/{folder}/{name}", encoded);
        return name;
    }

    /// <summary>The array form: one name per file, in order.</summary>
    public IReadOnlyList<string> UploadImages(IEnumerable<UploadedFileContent> files, string folder)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.Select(f => UploadImage(f, folder)).ToList();
    }

    public string UploadFile(UploadedFileContent file, string folder)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(folder);
        var name = clock.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) + "___file_" + file.ClientOriginalName;
        disk.Put($"files/{folder}/{name}", file.Content);
        return name;
    }
}
