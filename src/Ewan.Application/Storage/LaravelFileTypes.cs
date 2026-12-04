using System.Security.Cryptography;
using System.Text;

namespace Ewan.Application.Storage;

/// <summary>
/// Server-side file typing as Laravel does it: <c>getMimeType()</c> (PHP finfo, content-based) and
/// <c>guessExtension()</c> (Symfony MimeTypes, first extension), for the formats Ewan receives; plus
/// <c>hashName()</c> = 40 random alphanumerics + "." + guessed extension (no dot when none). Verified against Laravel
/// (tools/compat/storage-parity-probe.php).
/// </summary>
public static class LaravelFileTypes
{
    private static readonly Dictionary<string, string> Extensions = new(StringComparer.Ordinal)
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/gif"] = "gif",
        ["image/webp"] = "webp",
        ["image/x-ms-bmp"] = "bmp",
        ["image/svg+xml"] = "svg",
        ["application/pdf"] = "pdf",
        ["text/plain"] = "txt",
        ["application/octet-stream"] = "bin",
    };

    /// <summary>finfo's answer for the formats in use; unknown binary content is <c>application/octet-stream</c>.</summary>
    public static string MimeType(ReadOnlySpan<byte> content)
    {
        if (content.IsEmpty)
        {
            return "application/x-empty";
        }

        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (content.StartsWith("GIF87a"u8) || content.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        if (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        if (content.StartsWith("BM"u8))
        {
            return "image/x-ms-bmp";
        }

        if (content.StartsWith("%PDF-"u8))
        {
            return "application/pdf";
        }

        if (content.Contains((byte)0))
        {
            return "application/octet-stream";
        }

        return Encoding.UTF8.GetString(content).Contains("<svg", StringComparison.OrdinalIgnoreCase) ? "image/svg+xml" : "text/plain";
    }

    public static string? GuessExtension(string mimeType) => Extensions.GetValueOrDefault(mimeType);

    public static string HashName(ReadOnlySpan<byte> content)
    {
        var extension = GuessExtension(MimeType(content));
        return RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 40)
            + (extension is null ? "" : "." + extension);
    }
}
