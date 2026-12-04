using Ewan.API.Compat.Input;

namespace Ewan.API.Compat.Output;

/// <summary>Builds response arrays the way Laravel resources return them (ordered keys, PHP array semantics).</summary>
public static class Php
{
    /// <summary>An associative array: <c>['id' =&gt; 1, 'name' =&gt; 'x']</c>.</summary>
    public static PhpMap Obj(params (string Key, object? Value)[] entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var map = new PhpMap();
        foreach (var (key, value) in entries)
        {
            map.Set(key, value);
        }

        return map;
    }

    /// <summary>A list: <c>[$a, $b]</c>.</summary>
    public static PhpMap List(IEnumerable<object?> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var map = new PhpMap();
        foreach (var item in items)
        {
            map.Append(item);
        }

        return map;
    }
}
