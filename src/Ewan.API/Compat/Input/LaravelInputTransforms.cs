namespace Ewan.API.Compat.Input;

/// <summary>
/// The app's global input middleware, in Laravel's order: TrimStrings (except <c>current_password</c>,
/// <c>password</c>, <c>password_confirmation</c> — compared against the full dotted key, so only top-level keys
/// are exempt) then ConvertEmptyStringsToNull. Applied to body, JSON and query input alike.
/// </summary>
public static class LaravelInputTransforms
{
    private static readonly HashSet<string> TrimExcept = new(StringComparer.Ordinal) { "current_password", "password", "password_confirmation" };

    private static readonly char[] PhpTrimCharacters = [' ', '\t', '\n', '\r', '\0', '\x0B'];

    public static PhpMap Apply(PhpMap input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Transform(input, prefix: null);
    }

    private static PhpMap Transform(PhpMap map, string? prefix)
    {
        var result = new PhpMap();
        foreach (var (key, value) in map.Entries)
        {
            var name = key is long index ? index.ToString(System.Globalization.CultureInfo.InvariantCulture) : (string)key;
            var dotted = prefix is null ? name : prefix + "." + name;
            result.Set(key, value switch
            {
                PhpMap nested => Transform(nested, dotted),
                string s => Clean(dotted, s),
                _ => value,
            });
        }

        return result;
    }

    private static string? Clean(string dottedKey, string value)
    {
        var trimmed = TrimExcept.Contains(dottedKey) ? value : value.Trim(PhpTrimCharacters);
        return trimmed.Length == 0 ? null : trimmed;
    }
}
