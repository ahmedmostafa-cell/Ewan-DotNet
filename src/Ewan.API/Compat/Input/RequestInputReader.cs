using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Ewan.API.Compat.Input;

/// <summary>
/// Reads query and body exactly as PHP + Laravel would: raw query in order; urlencoded bodies for POST (SAPI) and
/// PUT/PATCH/DELETE (Symfony); multipart only for a real POST (PHP never parses it otherwise — analysis 10 §7
/// rule 12) and in field order; JSON for any method (Laravel's JSON input source). Files are left to S-011.
/// </summary>
public static class RequestInputReader
{
    private static readonly HashSet<string> UrlEncodedMethods = new(StringComparer.Ordinal) { "POST", "PUT", "PATCH", "DELETE" };

    public static PhpMap Query(string? queryString) =>
        PhpFormParser.Parse(DecodePairs((queryString ?? "").TrimStart('?')));

    public static async Task<PhpMap> BodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType))
        {
            return new PhpMap();
        }

        var mediaType = contentType.MediaType.ToString().ToLowerInvariant();
        var method = request.Method.ToUpperInvariant();

        if (mediaType == "application/x-www-form-urlencoded" && UrlEncodedMethods.Contains(method))
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
            return PhpFormParser.Parse(DecodePairs(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false)));
        }

        if (mediaType == "multipart/form-data" && method == "POST")
        {
            return PhpFormParser.Parse(await MultipartFieldsAsync(request, contentType, cancellationToken).ConfigureAwait(false));
        }

        if (mediaType.EndsWith("/json", StringComparison.Ordinal) || mediaType.EndsWith("+json", StringComparison.Ordinal))
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
            return FromJson(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
        }

        return new PhpMap();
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

    private static async Task<List<KeyValuePair<string, string>>> MultipartFieldsAsync(HttpRequest request, MediaTypeHeaderValue contentType, CancellationToken ct)
    {
        var fields = new List<KeyValuePair<string, string>>();
        var boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;
        if (string.IsNullOrEmpty(boundary))
        {
            return fields;
        }

        var reader = new MultipartReader(boundary, request.Body);
        while (await reader.ReadNextSectionAsync(ct).ConfigureAwait(false) is { } section)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                || !disposition.DispositionType.Equals("form-data")
                || disposition.FileName.HasValue || disposition.FileNameStar.HasValue)
            {
                continue;
            }

            using var sectionReader = new StreamReader(section.Body, Encoding.UTF8);
            fields.Add(new(HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? "", await sectionReader.ReadToEndAsync(ct).ConfigureAwait(false)));
        }

        return fields;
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
