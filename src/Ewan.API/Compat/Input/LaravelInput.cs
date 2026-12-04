using System.Globalization;
using System.Text.Json;

namespace Ewan.API.Compat.Input;

/// <summary>
/// What a Laravel controller sees as <c>$request-&gt;all()</c> after the app's TrimStrings and
/// ConvertEmptyStringsToNull middleware (design D8, analysis 10 §7 rules 7–12): body input first, then query keys
/// the body does not have. Read with dotted paths like Laravel's <c>input('ar.name')</c>.
/// </summary>
public sealed class LaravelInput
{
    public LaravelInput(PhpMap all, PhpMap? query = null)
    {
        All = all ?? throw new ArgumentNullException(nameof(all));
        Query = query ?? new PhpMap();
    }

    public PhpMap All { get; }

    /// <summary>The transformed query bag alone (<c>$request-&gt;query()</c>), e.g. for tymon's <c>?token=</c> parser.</summary>
    public PhpMap Query { get; }

    public bool Has(string path) => TryResolve(path, out _);

    public object? Get(string path) => TryResolve(path, out var value) ? value : null;

    /// <summary>PHP string conversion of a scalar input value; arrays (and missing keys) give null.</summary>
    public string? GetString(string path) => Scalar(Get(path));

    private static string? Scalar(object? value)
    {
        if (value is string text)
        {
            return text;
        }

        if (value is long whole)
        {
            return whole.ToString(CultureInfo.InvariantCulture);
        }

        if (value is double real)
        {
            return real.ToString("R", CultureInfo.InvariantCulture);
        }

        if (value is bool flag)
        {
            return flag ? "1" : "";
        }

        return null;
    }

    /// <summary>
    /// A list field sent either as bracket array (<c>color_ids[]=1</c>) or as a JSON-array string
    /// (<c>color_ids=[1,2]</c>) — analysis 10 §7 rule 11. Anything else yields an empty list.
    /// </summary>
    public IReadOnlyList<string> GetList(string path)
    {
        switch (Get(path))
        {
            case PhpMap map:
                return map.Entries.Select(e => Scalar(e.Value) ?? "").ToList();
            case string text when text.TrimStart().StartsWith('['):
                try
                {
                    using var json = JsonDocument.Parse(text);
                    return json.RootElement.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : e.GetRawText()).ToList();
                }
                catch (JsonException)
                {
                    return [];
                }

            default:
                return [];
        }
    }

    private bool TryResolve(string path, out object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        object? current = All;
        foreach (var segment in path.Split('.'))
        {
            if (current is not PhpMap map || !map.TryGet(segment, out current))
            {
                value = null;
                return false;
            }
        }

        value = current;
        return true;
    }
}
