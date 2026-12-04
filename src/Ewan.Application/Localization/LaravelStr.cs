using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ewan.Application.Localization;

/// <summary>The <c>Illuminate\Support\Str</c> / PHP string functions Laravel's translator and validator rely on.</summary>
public static partial class LaravelStr
{
    /// <summary><c>Str::snake</c>: untouched when all lower-case ASCII letters, else ucwords + strip whitespace + <c>_</c> before capitals + lower.</summary>
    public static string Snake(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 0 && value.All(c => c is >= 'a' and <= 'z'))
        {
            return value;
        }

        var words = Whitespace().Replace(UcWords(value), "");
        return CapitalBoundary().Replace(words, "$1_").ToLowerInvariant();
    }

    /// <summary><c>Str::studly</c> + ValidationRuleParser::normalizeRule (<c>Int</c> → <c>Integer</c>, <c>Bool</c> → <c>Boolean</c>).</summary>
    public static string StudlyRule(string rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var studly = UcWords(rule.Trim().Replace('-', ' ').Replace('_', ' ')).Replace(" ", "", StringComparison.Ordinal);
        return studly switch
        {
            "Int" => "Integer",
            "Bool" => "Boolean",
            _ => studly,
        };
    }

    /// <summary><c>Str::upper</c> (mb_strtoupper).</summary>
    public static string Upper(string value) => value.ToUpperInvariant();

    /// <summary><c>Str::ucfirst</c>: upper-cases the first code point.</summary>
    public static string UcFirst(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0)
        {
            return value;
        }

        var first = Rune.GetRuneAt(value, 0);
        return Rune.ToUpperInvariant(first) + value[first.Utf16SequenceLength..];
    }

    /// <summary>PHP <c>strtr($subject, $pairs)</c>: longest key first at each position, replaced text is never rescanned.</summary>
    public static string Strtr(string subject, IReadOnlyDictionary<string, string> pairs)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(pairs);
        var keys = pairs.Keys.Where(k => k.Length > 0).OrderByDescending(k => k.Length).ToList();
        var b = new StringBuilder();
        var i = 0;
        while (i < subject.Length)
        {
            var match = keys.FirstOrDefault(k => string.CompareOrdinal(subject, i, k, 0, k.Length) == 0);
            if (match is null)
            {
                b.Append(subject[i++]);
                continue;
            }

            b.Append(pairs[match]);
            i += match.Length;
        }

        return b.ToString();
    }

    /// <summary>PHP <c>(string) $value</c> for scalars (float with the default <c>precision=14</c>).</summary>
    public static string PhpString(object? value) => value switch
    {
        null => "",
        string text => text,
        bool flag => flag ? "1" : "",
        double real => FormatPrecision14(real),
        float single => FormatPrecision14(single),
        decimal money => FormatPrecision14((double)money),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new InvalidOperationException("Array to string conversion"),
    };

    /// <summary>PHP <c>is_numeric</c>: optional surrounding whitespace, sign, digits with optional fraction, optional exponent.</summary>
    public static bool IsNumeric(object? value) => value switch
    {
        long or int or double or float or decimal => true,
        string text => NumericString().IsMatch(text),
        _ => false,
    };

    /// <summary>PHP <c>%.14G</c>: 14 significant digits; exponent form as <c>1.0E+20</c> / <c>2.5E-5</c>.</summary>
    private static string FormatPrecision14(double value)
    {
        var text = value.ToString("G14", CultureInfo.InvariantCulture);
        var e = text.IndexOf('E', StringComparison.Ordinal);
        if (e < 0)
        {
            return text;
        }

        var mantissa = text[..e];
        var exponent = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
        return (mantissa.Contains('.', StringComparison.Ordinal) ? mantissa : mantissa + ".0")
            + "E" + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>PHP <c>ucwords</c>: ASCII upper-case after start or a space/tab/CR/LF/FF/VT.</summary>
    private static string UcWords(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if ((i == 0 || chars[i - 1] is ' ' or '\t' or '\r' or '\n' or '\f' or '\v') && chars[i] is >= 'a' and <= 'z')
            {
                chars[i] = (char)(chars[i] - 32);
            }
        }

        return new string(chars);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("(.)(?=[A-Z])")]
    private static partial Regex CapitalBoundary();

    [GeneratedRegex(@"^[ \t\n\r\v\f]*[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?[ \t\n\r\v\f]*$")]
    private static partial Regex NumericString();
}
