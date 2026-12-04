namespace Ewan.API.Compat.Input;

/// <summary>
/// PHP's field-name parsing for form and multipart bodies and query strings (<c>php_register_variable_ex</c>):
/// bracket keys build nested arrays, <c>[]</c> appends, later values win, and in the top-level name before the first
/// bracket <c>.</c> and space become <c>_</c>; an unmatched <c>[</c> also becomes <c>_</c>. Verified against PHP
/// (tools/compat/request-parity-probe.php).
/// </summary>
public static class PhpFormParser
{
    public static PhpMap Parse(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        return ParseValues(pairs.Select(p => new KeyValuePair<string, object?>(p.Key, p.Value)));
    }

    /// <summary>The same name rules for non-string values (multipart file parts, S-011).</summary>
    public static PhpMap ParseValues(IEnumerable<KeyValuePair<string, object?>> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var root = new PhpMap();
        foreach (var (name, value) in pairs)
        {
            Register(root, name, value);
        }

        return root;
    }

    private static void Register(PhpMap root, string rawName, object? value)
    {
        var name = rawName.TrimStart(' ');
        var open = name.IndexOf('[', StringComparison.Ordinal);
        if (open >= 0 && name.IndexOf(']', open) < 0)
        {
            // Unmatched '[': PHP replaces it with '_' and treats the whole name as a plain key.
            name = name[..open] + "_" + name[(open + 1)..];
            open = -1;
        }

        var baseName = Mangle(open >= 0 ? name[..open] : name);
        if (baseName.Length == 0)
        {
            return;
        }

        var segments = new List<string?>();
        var position = open;
        while (position >= 0 && position < name.Length && name[position] == '[')
        {
            var close = name.IndexOf(']', position + 1);
            if (close < 0)
            {
                break;
            }

            var inner = name[(position + 1)..close];
            segments.Add(inner.Length == 0 ? null : inner);
            position = close + 1;
        }

        Assign(root, baseName, segments, 0, value);
    }

    private static void Assign(PhpMap container, object key, List<string?> segments, int index, object? value)
    {
        if (index == segments.Count)
        {
            container.Set(key, value);
            return;
        }

        if (!container.TryGet(key, out var existing) || existing is not PhpMap child)
        {
            child = new PhpMap();
            container.Set(key, child);
        }

        AssignInto(child, segments, index, value);
    }

    private static void AssignInto(PhpMap container, List<string?> segments, int index, object? value)
    {
        var next = segments[index];
        if (next is not null)
        {
            Assign(container, next, segments, index + 1, value);
            return;
        }

        if (index == segments.Count - 1)
        {
            container.Append(value);
            return;
        }

        var appended = new PhpMap();
        container.Append(appended);
        AssignInto(appended, segments, index + 1, value);
    }

    private static string Mangle(string topLevel) => topLevel.Replace('.', '_').Replace(' ', '_');
}
