using System.Collections.Specialized;
using System.Globalization;
using Ewan.Application.Validation;

namespace Ewan.API.Compat.Input;

/// <summary>
/// <c>$request-&gt;all()</c> (files merged) as the validator reads it (S-016): scalars and uploads as they are; PHP arrays
/// as ordered <see cref="System.Collections.IDictionary"/> views (string keys), so the validator counts them and features
/// read <c>$value['lat']</c>.
/// </summary>
public sealed class LaravelValidationData(LaravelInput input) : IValidationData
{
    public bool Has(string path) => input.Has(path);

    public object? Value(string path) => View(input.Get(path));

    public IReadOnlyList<string> Expand(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        IEnumerable<string> paths = [""];
        foreach (var segment in pattern.Split('.'))
        {
            paths = segment == "*"
                ? paths.SelectMany(prefix => (prefix.Length == 0 ? input.All : input.Get(prefix)) is PhpMap map
                    ? map.Entries.Select(e => Join(prefix, Key(e.Key)))
                    : [])
                : paths.Select(prefix => Join(prefix, segment));
        }

        // Laravel's initializeAttributeOnData: data_set($data, $pattern, null, false) fills the segments after the last
        // wildcard, so 'values.*.en.value' exists (null) under every values item that is an array.
        var segments = pattern.Split('.');
        var lastWildcard = Array.LastIndexOf(segments, "*");
        return paths.Where(path => input.Has(path) || Filled(path, lastWildcard)).ToList();
    }

    private bool Filled(string path, int lastWildcard)
    {
        // Walk up to the nearest existing ancestor (at worst the wildcard item itself): the tail is filled only under an array.
        var segments = path.Split('.');
        var depth = segments.Length - 1;
        while (depth > lastWildcard + 1 && !input.Has(string.Join('.', segments.Take(depth))))
        {
            depth--;
        }

        return input.Get(string.Join('.', segments.Take(depth))) is PhpMap;
    }

    private static object? View(object? value)
    {
        if (value is not PhpMap map)
        {
            return value;
        }

        var view = new OrderedDictionary(StringComparer.Ordinal);
        foreach (var (key, item) in map.Entries)
        {
            view[Key(key)] = View(item);
        }

        return view;
    }

    private static string Key(object key) => Convert.ToString(key, CultureInfo.InvariantCulture)!;

    private static string Join(string prefix, string segment) => prefix.Length == 0 ? segment : prefix + "." + segment;
}
