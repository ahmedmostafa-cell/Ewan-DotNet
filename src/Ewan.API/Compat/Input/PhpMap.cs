using System.Globalization;

namespace Ewan.API.Compat.Input;

/// <summary>
/// A PHP array as Laravel sees request input: an insertion-ordered map whose keys are ints or strings (numeric
/// strings in canonical form become ints, as PHP does). Values are <see cref="string"/>, <see cref="long"/>,
/// <see cref="double"/>, <see cref="bool"/>, <c>null</c> or a nested <see cref="PhpMap"/>.
/// </summary>
public sealed class PhpMap
{
    private readonly List<KeyValuePair<object, object?>> _entries = [];
    private long _nextIndex;

    public IReadOnlyList<KeyValuePair<object, object?>> Entries => _entries;

    public int Count => _entries.Count;

    public bool TryGet(object key, out object? value)
    {
        var index = IndexOf(Normalise(key));
        value = index >= 0 ? _entries[index].Value : null;
        return index >= 0;
    }

    /// <summary>Sets a key (last write wins, position kept), as <c>$a[$key] = $value</c>.</summary>
    public void Set(object key, object? value)
    {
        key = Normalise(key);
        var index = IndexOf(key);
        if (index >= 0)
        {
            _entries[index] = new KeyValuePair<object, object?>(key, value);
        }
        else
        {
            _entries.Add(new KeyValuePair<object, object?>(key, value));
        }

        if (key is long number && number >= _nextIndex)
        {
            _nextIndex = number + 1;
        }
    }

    /// <summary>Appends with the next integer key, as <c>$a[] = $value</c>.</summary>
    public long Append(object? value)
    {
        var key = _nextIndex;
        Set(key, value);
        return key;
    }

    /// <summary>PHP key normalisation: canonical decimal integer strings become integers.</summary>
    public static object Normalise(object key) => key switch
    {
        int i => (long)i,
        long l => l,
        string s when IsCanonicalInteger(s) => long.Parse(s, CultureInfo.InvariantCulture),
        string s => s,
        _ => throw new ArgumentException("PHP array keys are integers or strings", nameof(key)),
    };

    private static bool IsCanonicalInteger(string s)
    {
        if (s.Length == 0 || s.Length > 19)
        {
            return false;
        }

        var digits = s[0] == '-' ? s.AsSpan(1) : s.AsSpan();
        return digits.Length > 0
               && (digits[0] != '0' || digits.Length == 1)
               && !(s[0] == '-' && digits is "0")
               && digits.ToString().All(char.IsAsciiDigit)
               && long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
    }

    private int IndexOf(object key) => _entries.FindIndex(e => e.Key.Equals(key));
}
