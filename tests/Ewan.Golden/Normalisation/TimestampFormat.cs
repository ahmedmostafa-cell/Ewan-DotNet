using System.Text.RegularExpressions;

namespace Ewan.Golden.Normalisation;

/// <summary>Turns a PHP-style date format (<c>Y-m-d H:i:s</c>, <c>d/m/Y</c>, <c>H:i a</c>, ISO with micros) into a strict regex.</summary>
public static class TimestampFormat
{
    public const string Iso8601Micros = "iso8601-micros";
    public const string Database = "Y-m-d H:i:s";

    private static readonly Dictionary<char, string> Tokens = new()
    {
        ['Y'] = @"\d{4}",
        ['m'] = @"\d{2}",
        ['d'] = @"\d{2}",
        ['H'] = @"\d{2}",
        ['i'] = @"\d{2}",
        ['s'] = @"\d{2}",
        ['h'] = @"\d{2}",
        ['g'] = @"\d{1,2}",
        ['G'] = @"\d{1,2}",
        ['j'] = @"\d{1,2}",
        ['n'] = @"\d{1,2}",
        ['a'] = "(am|pm)",
        ['A'] = "(AM|PM)",
    };

    public static Regex ToRegex(string format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        if (format == Iso8601Micros)
        {
            return new Regex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{6}Z$", RegexOptions.CultureInvariant);
        }

        var pattern = string.Concat(format.Select(c => Tokens.TryGetValue(c, out var token) ? token : Regex.Escape(c.ToString())));
        return new Regex("^" + pattern + "$", RegexOptions.CultureInvariant);
    }
}
