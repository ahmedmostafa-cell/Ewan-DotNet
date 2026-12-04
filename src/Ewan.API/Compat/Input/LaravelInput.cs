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
    public LaravelInput(PhpMap all, PhpMap? query = null, PhpMap? files = null)
    {
        ArgumentNullException.ThrowIfNull(all);
        Query = query ?? new PhpMap();
        Files = files ?? new PhpMap();
        All = ReplaceRecursive(all, Files);
    }

    /// <summary>The files bag (<c>$request-&gt;allFiles()</c>): <see cref="Ewan.Application.Storage.UploadedFileContent"/> leaves.</summary>
    public PhpMap Files { get; }

    /// <summary>
    /// <c>$request-&gt;hasFile($key)</c>: a file that reached PHP's temp storage (error 0), or a list holding one.
    /// </summary>
    public bool HasFile(string path) => TryResolveIn(Files, path, out var value) && value switch
    {
        Ewan.Application.Storage.UploadedFileContent file => file.IsValid,
        PhpMap list => list.Entries.Any(e => e.Value is Ewan.Application.Storage.UploadedFileContent { IsValid: true }),
        _ => false,
    };

    /// <summary>PHP <c>array_replace_recursive($input, $files)</c> — how <c>$request-&gt;all()</c> adds files (files win).</summary>
    internal static PhpMap ReplaceRecursive(PhpMap target, PhpMap replacement)
    {
        var result = new PhpMap();
        foreach (var (key, value) in target.Entries)
        {
            result.Set(key, value);
        }

        foreach (var (key, value) in replacement.Entries)
        {
            result.Set(key, result.TryGet(key, out var existing) && existing is PhpMap left && value is PhpMap right
                ? ReplaceRecursive(left, right)
                : value);
        }

        return result;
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

    private bool TryResolve(string path, out object? value) => TryResolveIn(All, path, out value);

    private static bool TryResolveIn(PhpMap root, string path, out object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        object? current = root;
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
