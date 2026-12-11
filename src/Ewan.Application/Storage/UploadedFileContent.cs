using Ewan.Application.Validation;

namespace Ewan.Application.Storage;

/// <summary>
/// A file part as PHP's rfc1867 + Symfony/Laravel <c>UploadedFile</c> see it (S-011): the client file name after the
/// last <c>/</c> or <c>\</c>, the client content type, the bytes, and PHP's upload error (0 = OK,
/// 1 = over <c>upload_max_filesize</c> — content discarded). An empty file name is <c>UPLOAD_ERR_NO_FILE</c>, which
/// Symfony turns into <c>null</c> in the files bag, so it never becomes an instance.
/// </summary>
public sealed class UploadedFileContent(string clientOriginalName, string clientMimeType, byte[] content, int error = 0) : IUploadedFile
{
    /// <summary>PHP <c>UPLOAD_ERR_INI_SIZE</c>.</summary>
    public const int ErrorIniSize = 1;

    public string ClientOriginalName { get; } = clientOriginalName ?? throw new ArgumentNullException(nameof(clientOriginalName));

    public string ClientMimeType { get; } = clientMimeType ?? throw new ArgumentNullException(nameof(clientMimeType));

    public byte[] Content { get; } = content ?? throw new ArgumentNullException(nameof(content));

    public int Error { get; } = error;

    /// <summary>E-01: the multipart field as a Laravel dotted path (<c>image</c>, <c>images.0</c>); null when not from a request.</summary>
    public string? FieldName { get; init; }

    /// <summary>Symfony <c>getSize()</c>: the bytes received (0 when PHP discarded an oversized file).</summary>
    public long Length => Content.Length;

    /// <summary>Symfony <c>isValid()</c>.</summary>
    public bool IsValid => Error == 0;
}
