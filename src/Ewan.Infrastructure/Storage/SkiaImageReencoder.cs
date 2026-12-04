using Ewan.Application.Storage;
using SkiaSharp;

namespace Ewan.Infrastructure.Storage;

/// <summary>
/// Intervention Image (GD) <c>make()-&gt;resize(own size)-&gt;encode()</c> with SkiaSharp: same format, same dimensions,
/// JPEG/WebP at quality 90 (Intervention's default), PNG with alpha; BMP written as 24-bit uncompressed. Bytes differ
/// from GD's — the contract is format, dimensions and a re-encoded (metadata-free) file (design D13).
/// </summary>
public sealed class SkiaImageReencoder : IImageReencoder
{
    public const int Quality = 90;

    public byte[] Reencode(byte[] content, string mimeType)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(mimeType);
        var format = mimeType switch
        {
            "image/jpeg" => SKEncodedImageFormat.Jpeg,
            "image/png" => SKEncodedImageFormat.Png,
            "image/webp" => SKEncodedImageFormat.Webp,
            "image/x-ms-bmp" => SKEncodedImageFormat.Bmp,
            _ => throw new NotSupportedException($"Intervention Image cannot read '{mimeType}' content."),
        };
        using var source = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(source) ?? throw new InvalidOperationException("Image source not readable.");
        using var bitmap = SKBitmap.Decode(codec) ?? throw new InvalidOperationException("Image source not readable.");
        if (format == SKEncodedImageFormat.Bmp)
        {
            return Bmp24(bitmap);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, Quality);
        return data.ToArray();
    }

    /// <summary>Uncompressed 24-bit bottom-up BMP (BITMAPINFOHEADER), as GD's <c>imagebmp</c> writes truecolor images.</summary>
    private static byte[] Bmp24(SKBitmap bitmap)
    {
        var rowSize = ((bitmap.Width * 3) + 3) & ~3;
        var pixelBytes = rowSize * bitmap.Height;
        var file = new byte[54 + pixelBytes];
        void Int(int offset, int value) => BitConverter.TryWriteBytes(file.AsSpan(offset, 4), value);
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        Int(2, file.Length);
        Int(10, 54);
        Int(14, 40);
        Int(18, bitmap.Width);
        Int(22, bitmap.Height);
        BitConverter.TryWriteBytes(file.AsSpan(26, 2), (short)1);
        BitConverter.TryWriteBytes(file.AsSpan(28, 2), (short)24);
        Int(34, pixelBytes);
        for (var y = 0; y < bitmap.Height; y++)
        {
            var row = 54 + ((bitmap.Height - 1 - y) * rowSize);
            for (var x = 0; x < bitmap.Width; x++)
            {
                var color = bitmap.GetPixel(x, y);
                file[row + (x * 3)] = color.Blue;
                file[row + (x * 3) + 1] = color.Green;
                file[row + (x * 3) + 2] = color.Red;
            }
        }

        return file;
    }
}
