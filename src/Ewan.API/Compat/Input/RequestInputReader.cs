using System.Globalization;
using System.Text;
using System.Text.Json;
using Ewan.Application.Storage;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Ewan.API.Compat.Input;

/// <summary>
/// Reads query and body exactly as PHP + Laravel would: raw query in order; urlencoded bodies for POST (SAPI) and
/// PUT/PATCH/DELETE (Symfony); multipart only for a real POST (PHP never parses it otherwise — analysis 10 §7
/// rule 12) and in field order; JSON for any method (Laravel's JSON input source). Multipart file parts become the
/// files bag (S-011) as PHP's rfc1867 + Symfony shape it (recorded: tools/compat/multipart-probe).
/// </summary>
public static class RequestInputReader
{
    /// <summary>Production <c>upload_max_filesize</c> (20M, origin/release docker/php.ini) and PHP's default <c>max_file_uploads</c>.</summary>
    public static readonly UploadLimits ProductionLimits = new(20L * 1024 * 1024, 20);

    private static readonly HashSet<string> UrlEncodedMethods = new(StringComparer.Ordinal) { "POST", "PUT", "PATCH", "DELETE" };

    public static PhpMap Query(string? queryString) =>
        PhpFormParser.Parse(DecodePairs((queryString ?? "").TrimStart('?')));

    public static async Task<PhpMap> BodyAsync(HttpRequest request, CancellationToken cancellationToken) =>
        (await BodyAndFilesAsync(request, ProductionLimits, cancellationToken).ConfigureAwait(false)).Body;

    /// <summary>The body input and the files bag (only multipart POST bodies carry files).</summary>
    public static async Task<(PhpMap Body, PhpMap Files)> BodyAndFilesAsync(HttpRequest request, UploadLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(limits);
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType))
        {
            return (new PhpMap(), new PhpMap());
        }

        var mediaType = contentType.MediaType.ToString().ToLowerInvariant();
        var method = request.Method.ToUpperInvariant();

        if (mediaType == "application/x-www-form-urlencoded" && UrlEncodedMethods.Contains(method))
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
            return (PhpFormParser.Parse(DecodePairs(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false))), new PhpMap());
        }

        if (mediaType == "multipart/form-data" && method == "POST")
        {
            var (fields, files) = await MultipartAsync(request, contentType, limits, cancellationToken).ConfigureAwait(false);
            return (PhpFormParser.Parse(fields), PhpFormParser.ParseValues(files));
        }

        if (mediaType.EndsWith("/json", StringComparison.Ordinal) || mediaType.EndsWith("+json", StringComparison.Ordinal))
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
            return (FromJson(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false)), new PhpMap());
        }

        return (new PhpMap(), new PhpMap());
    }

    /// <summary><c>(array) json_decode($content, true)</c>: invalid JSON or a scalar root gives an empty array.</summary>
    public static PhpMap FromJson(string content)
    {
        try
        {
            using var json = JsonDocument.Parse(content);
            return json.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                ? (PhpMap)Convert(json.RootElement)!
                : new PhpMap();
        }
        catch (JsonException)
        {
            return new PhpMap();
        }
    }

    internal static IEnumerable<KeyValuePair<string, string>> DecodePairs(string text)
    {
        foreach (var part in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=', StringComparison.Ordinal);
            var name = equals >= 0 ? part[..equals] : part;
            var value = equals >= 0 ? part[(equals + 1)..] : "";
            yield return new(Decode(name), Decode(value));
        }
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

    private static async Task<(List<KeyValuePair<string, string>> Fields, List<KeyValuePair<string, object?>> Files)> MultipartAsync(
        HttpRequest request, MediaTypeHeaderValue contentType, UploadLimits limits, CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>();
        var files = new List<KeyValuePair<string, object?>>();
        var boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;
        if (string.IsNullOrEmpty(boundary))
        {
            return (fields, files);
        }

        var reader = new MultipartReader(boundary, request.Body);
        while (await reader.ReadNextSectionAsync(ct).ConfigureAwait(false) is { } section)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                || !disposition.DispositionType.Equals("form-data"))
            {
                continue;
            }

            var name = HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? "";
            if (!disposition.FileName.HasValue && !disposition.FileNameStar.HasValue)
            {
                using var sectionReader = new StreamReader(section.Body, Encoding.UTF8);
                fields.Add(new(name, await sectionReader.ReadToEndAsync(ct).ConfigureAwait(false)));
                continue;
            }

            var fileName = BaseName(HeaderUtilities.RemoveQuotes(disposition.FileName).Value ?? "");
            if (fileName.Length == 0 || files.Count >= limits.MaxFiles)
            {
                // Empty file name: UPLOAD_ERR_NO_FILE, which Symfony drops; beyond max_file_uploads PHP skips the part.
                continue;
            }

            using var buffer = new MemoryStream();
            await section.Body.CopyToAsync(buffer, ct).ConfigureAwait(false);
            var mime = string.IsNullOrEmpty(section.ContentType) ? "application/octet-stream" : section.ContentType;
            var field = FieldPath(name, files.Count(f => f.Key == name));
            files.Add(new(name, buffer.Length > limits.MaxFileBytes
                ? new UploadedFileContent(fileName, "application/octet-stream", [], UploadedFileContent.ErrorIniSize) { FieldName = field }
                : new UploadedFileContent(fileName, mime, buffer.ToArray()) { FieldName = field }));
        }

        return (fields, files);
    }

    /// <summary>
    /// E-01: a multipart field name as Laravel's dotted error key: <c>a[b][0]</c> → <c>a.b.0</c>; an empty <c>[]</c>
    /// takes <paramref name="sameNameIndex"/> (the part's position among parts with the same name, as PHP appends).
    /// Names PHP would not parse as an array (<c>a[b</c>, <c>[a]</c>) are returned as sent.
    /// </summary>
    internal static string FieldPath(string name, int sameNameIndex)
    {
        var open = name.IndexOf('[', StringComparison.Ordinal);
        if (open <= 0)
        {
            return name;
        }

        var parts = new List<string> { name[..open] };
        var rest = name.AsSpan(open);
        while (rest.Length > 0)
        {
            var close = rest.IndexOf(']');
            if (rest[0] != '[' || close < 0)
            {
                return name;
            }

            var segment = rest[1..close];
            parts.Add(segment.IsEmpty ? sameNameIndex.ToString(CultureInfo.InvariantCulture) : segment.ToString());
            rest = rest[(close + 1)..];
        }

        return string.Join('.', parts);
    }

    /// <summary>PHP keeps the client file name after the last <c>/</c> or <c>\</c>.</summary>
    private static string BaseName(string fileName) => fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>Eloquent's <c>json</c> cast: <c>json_decode($value, true)</c>, null for null or invalid JSON.</summary>
    internal static object? JsonColumn(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return Convert(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static object? Convert(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var map = new PhpMap();
                foreach (var property in element.EnumerateObject())
                {
                    map.Set(property.Name, Convert(property.Value));
                }

                return map;
            case JsonValueKind.Array:
                var list = new PhpMap();
                foreach (var item in element.EnumerateArray())
                {
                    list.Append(Convert(item));
                }

                return list;
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                // PHP json_decode: integer literals stay integers, anything with a fraction/exponent (or out of range) is a float.
                // (object) on both arms: a plain ternary would widen long to double.
                return element.TryGetInt64(out var whole) && !element.GetRawText().Contains('.', StringComparison.Ordinal)
                       && !element.GetRawText().Contains('e', StringComparison.OrdinalIgnoreCase)
                    ? (object)whole
                    : (object)element.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }
}

/// <summary>PHP upload limits applied while reading multipart bodies.</summary>
public sealed record UploadLimits(long MaxFileBytes, int MaxFiles);
