using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using Ewan.Application.Errors;
using Ewan.Application.Storage;

namespace Ewan.Application.Validation;

/// <summary>
/// The request data a validator reads (<c>$request-&gt;all()</c>, files included). Arrays are non-string
/// <see cref="IEnumerable"/> values; files are <see cref="UploadedFileContent"/>.
/// </summary>
public interface IValidationData
{
    /// <summary><c>Arr::has</c> by dotted path.</summary>
    bool Has(string path);

    /// <summary><c>Arr::get</c> by dotted path (null when absent).</summary>
    object? Value(string path);

    /// <summary>The concrete attributes a wildcard pattern (<c>area.*.lat</c>) expands to, in data order.</summary>
    IReadOnlyList<string> Expand(string pattern);
}

/// <summary>A <c>unique</c> rule check: true when no other row holds the value (Laravel's <c>Rule::unique</c>).</summary>
public delegate Task<bool> UniqueCheck(string attribute, object? value, IReadOnlyList<string> parameters, CancellationToken cancellationToken);

/// <summary>A closure rule (<c>function ($attribute, $value, $fail)</c>): the message it fails with, or null when it passes.</summary>
public delegate Task<string?> CustomRule(string attribute, object? value, CancellationToken cancellationToken);

/// <summary>
/// Laravel 8 <c>Validator::passes</c> for the rules Ewan's FormRequests use (S-016 FR-005): rules are the FormRequest's
/// rule strings verbatim (<c>required|string|between:2,45</c>), in declaration order; wildcard keys expand over the data.
/// Semantics follow <c>validateAttribute</c>: non-implicit rules skip absent or blank values, <c>nullable</c> skips
/// null, <c>unique</c>/<c>exists</c> run only while the attribute has no failure, and a failed implicit rule stops the attribute.
/// Failures are formatted by <see cref="LaravelValidationMessages"/> and thrown as <see cref="LaravelValidationException"/>.
/// </summary>
public static partial class LaravelValidator
{
    /// <summary>PHP <c>trim()</c>'s default characters.</summary>
    private static readonly char[] PhpTrim = [' ', '\t', '\n', '\r', '\0', '\v'];

    /// <summary>
    /// Ewan's <c>App\Rules\PhoneNumberByCountry</c> rule object, written <c>phone_number_by_country:&lt;phone code&gt;</c> (the
    /// caller resolves the code as the rule does: the given code, else the country's). Its message is the object's own text.
    /// </summary>
    public const string PhoneNumberByCountry = "PhoneNumberByCountry";

    private static readonly HashSet<string> Implicit = new(StringComparer.Ordinal) { "Required", "RequiredWith", "RequiredWithout", "RequiredIf" };
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "Required", "RequiredWith", "RequiredWithout", "RequiredIf", "Distinct", "Nullable", "String", "Numeric", "Integer", "Url", "Email", "Digits", "DigitsBetween", "In", "File", "Image", "Mimes", "Array", "Min", "Max", "Between", "Regex", "Unique", "Exists", "Gt", "Lt",
        "Confirmed", "Same", "Boolean", "Date", "After", "Custom", PhoneNumberByCountry,
    };

    public static async Task ValidateAsync(
        IValidationData data,
        IReadOnlyList<KeyValuePair<string, string>> rules,
        string locale,
        CancellationToken cancellationToken,
        UniqueCheck? unique = null,
        UniqueCheck? exists = null,
        CustomRule? custom = null,
        IReadOnlyDictionary<string, string>? messages = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(rules);
        var ruleMap = rules.ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal);
        var formatter = new LaravelValidationMessages(new ValidationScope(locale, data.Value, ruleMap));
        var errors = new List<KeyValuePair<string, IReadOnlyList<string>>>();

        // ValidationRuleParser::explode: explicit attributes keep their place; wildcard expansions are appended after
        // them (array_merge_recursive), in wildcard-rule order.
        var expanded = rules.Where(r => !r.Key.Contains('*', StringComparison.Ordinal)).Select(r => (Attribute: r.Key, Rules: r.Value, Pattern: r.Key))
            .Concat(rules.Where(r => r.Key.Contains('*', StringComparison.Ordinal)).SelectMany(r => data.Expand(r.Key).Select(a => (Attribute: a, Rules: r.Value, Pattern: r.Key))));
        foreach (var (attribute, text, pattern) in expanded)
        {
            var parsed = text.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToList();
            var failures = new List<string>();
            var failedImplicit = false;
            string? customMessage = null;
            foreach (var (rule, parameters) in parsed)
            {
                if (failedImplicit)
                {
                    break;
                }

                var value = data.Value(attribute);
                // gt/lt sit outside the switch: two more two-letter cases change its lowering into unreachable branches.
                if (!Validatable(data, attribute, value, rule, parsed, failures.Count > 0)
                    || (rule is "Gt" or "Lt" ? Compare(data, value, parameters[0], parsed, greater: rule == "Gt") : rule switch
                    {
                        "RequiredWith" => !parameters.Any(other => Present(data.Value(other))) || Present(value),
                        "RequiredWithout" => parameters.All(other => Present(data.Value(other))) || Present(value),
                        "After" => After(value, parameters[0], data),
                        "RequiredIf" => !RequiredIf(data.Value(parameters[0]), parameters.Skip(1)) || Present(value),
                        // validateSame / validateConfirmed: strict (===) comparison with the other field.
                        "Same" => StrictEquals(value, data.Value(parameters[0])),
                        "Confirmed" => StrictEquals(value, data.Value(attribute + "_confirmation")),
                        "Distinct" => !data.Expand(pattern).Where(other => other != attribute).Any(other => PhpEquals(data.Value(other), value)),
                        "Custom" => (customMessage = await (custom ?? throw new InvalidOperationException($"rule custom on '{attribute}' needs a closure"))(attribute, value, cancellationToken)
                            .ConfigureAwait(false)) is null,
                        _ => await PassesAsync(attribute, value, rule, parameters, parsed, rule == "Exists" ? exists : unique, cancellationToken).ConfigureAwait(false),
                    }))
                {
                    continue;
                }

                // FormRequest::messages() entries are keyed "<attribute>.<snake rule>" and win over the defaults.
                failures.Add(rule switch
                {
                    PhoneNumberByCountry => formatter.FormatCustom(attribute, PhoneMessage(parameters[0])),
                    "Custom" => formatter.FormatCustom(attribute, customMessage!),
                    _ when messages?.GetValueOrDefault(attribute + "." + Snake(rule)) is { } own => formatter.FormatCustom(attribute, own),
                    _ => formatter.Format(attribute, rule, parameters),
                });
                failedImplicit = Implicit.Contains(rule);
            }

            if (failures.Count > 0)
            {
                errors.Add(new KeyValuePair<string, IReadOnlyList<string>>(attribute, failures));
            }
        }

        if (errors.Count > 0)
        {
            throw new LaravelValidationException(errors);
        }
    }

    /// <summary>
    /// <c>validateRequiredIf</c>'s condition: the other field's value is among the values — strictly for a null other (with
    /// <c>"null"</c> read as null, <c>convertValuesToNull</c>) or a boolean one (<c>convertValuesToBoolean</c>), loosely otherwise.
    /// </summary>
    private static bool RequiredIf(object? other, IEnumerable<string> values) => other switch
    {
        null => values.Any(v => string.Equals(v, "null", StringComparison.OrdinalIgnoreCase)),
        bool flag => values.Any(v => (v == "true" && flag) || (v == "false" && !flag)),
        _ => values.Any(v => PhpEquals(other, v)),
    };

    /// <summary><c>presentOrRuleIsImplicit</c> + <c>isNotNullIfMarkedAsNullable</c> + <c>hasNotFailedPreviousRuleIfPresenceRule</c>.</summary>
    private static bool Validatable(IValidationData data, string attribute, object? value, string rule, List<(string Rule, string[] Parameters)> rules, bool failedBefore)
    {
        var isImplicit = Implicit.Contains(rule);
        var present = value is string text && text.Trim(PhpTrim).Length == 0 ? isImplicit : data.Has(attribute) || isImplicit;
        var nullableOk = isImplicit || !rules.Any(r => r.Rule == "Nullable") || value is not null;
        return present && nullableOk && !(rule is "Unique" or "Exists" && failedBefore);
    }

    private static async Task<bool> PassesAsync(string attribute, object? value, string rule, string[] parameters, List<(string Rule, string[] Parameters)> rules, UniqueCheck? check, CancellationToken cancellationToken) => rule switch
    {
        "Required" => Present(value),
        "Nullable" => true,
        "String" => value is string,
        "Numeric" => IsNumeric(value),
        "Integer" => value is long or int || (value is string integer && PhpInt().IsMatch(integer)),
        "Url" => value is string url && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "ftp" or "ftps" && uri.Host.Length > 0,
        "Email" => value is string email && IsEmail(email),
        "Digits" => Text(value) is var exact && !NonDigit().IsMatch(exact) && int.TryParse(parameters[0], NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                    && exact.Length == length,
        "DigitsBetween" => Text(value) is var digits && !NonDigit().IsMatch(digits)
                           && digits.Length >= Number(parameters, 0) && digits.Length <= Number(parameters, 1),
        "In" => !IsArray(value) && parameters.Contains(Text(value), StringComparer.Ordinal),
        "File" => value is UploadedFileContent { IsValid: true },
        "Image" => value is UploadedFileContent { IsValid: true } image && ImageExtension(image) is not null,
        "Mimes" => value is UploadedFileContent { IsValid: true } upload && ImageExtension(upload) is { } extension
                   && (parameters.Contains(extension, StringComparer.Ordinal) || (extension == "jpg" && parameters.Contains("jpeg", StringComparer.Ordinal))),
        "Array" => IsArray(value),
        "Min" => Size(value, rules) >= Number(parameters, 0),
        "Max" => Size(value, rules) <= Number(parameters, 0),
        "Between" => Size(value, rules) is var size && size >= Number(parameters, 0) && size <= Number(parameters, 1),
        "Boolean" => value is bool or 0L or 1L or 0 or 1 or "0" or "1",
        "Date" => LaravelDate(value) is not null,
        "Regex" => (value is string || IsNumeric(value)) && PhpRegex(parameters[0]).IsMatch(Text(value)),
        PhoneNumberByCountry => NonDigit().Replace(Text(value), "").Length is var length && parameters[0] switch
        {
            "20" => length == 10 && !NonDigit().Replace(Text(value), "").StartsWith('0'),
            "966" => length == 9,
            _ => length is >= 8 and <= 15,
        },
        _ => check is null // Unique / Exists: Parse admits only the known rules
            ? throw new InvalidOperationException($"rule {rule.ToLowerInvariant()} on '{attribute}' needs a database check")
            : await check(attribute, value, parameters, cancellationToken).ConfigureAwait(false),
    };

    /// <summary><c>PhoneNumberByCountry::message()</c>.</summary>
    private static string PhoneMessage(string phoneCode) => phoneCode switch
    {
        "20" => "The :attribute must be exactly 10 digits and cannot start with 0 for Egypt.",
        "966" => "The :attribute must be exactly 9 digits for Saudi Arabia.",
        _ => "The :attribute format is invalid for the selected country.",
    };

    /// <summary>A PHP PCRE pattern (<c>/…/flags</c>) as a .NET regex; Ewan's patterns use only the <c>i</c>, <c>m</c>, <c>s</c>, <c>u</c> and <c>x</c> flags.</summary>
    internal static Regex PhpRegex(string pattern)
    {
        var end = pattern.LastIndexOf(pattern[0]);
        var options = RegexOptions.CultureInvariant;
        foreach (var flag in pattern[(end + 1)..])
        {
            options |= flag switch
            {
                'i' => RegexOptions.IgnoreCase,
                'm' => RegexOptions.Multiline,
                's' => RegexOptions.Singleline,
                'x' => RegexOptions.IgnorePatternWhitespace,
                'u' => RegexOptions.None,
                _ => throw new InvalidOperationException($"regex flag '{flag}' is not supported"),
            };
        }

        return new Regex(pattern[1..end], options, TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Laravel 8 <c>validateGt</c> / <c>validateLt</c>: a numeric parameter compares the size when no field has that name;
    /// a field compares numerically under a numeric rule, else only values of the same PHP type by size.
    /// </summary>
    private static bool Compare(IValidationData data, object? value, string parameter, List<(string Rule, string[] Parameters)> rules, bool greater)
    {
        var other = data.Value(parameter);
        bool Check(double left, double right) => greater ? left > right : left < right;
        if (other is null && IsNumeric(value) && IsNumeric(parameter))
        {
            return Check(Size(value, rules), double.Parse(parameter, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        if (IsNumeric(parameter))
        {
            return false;
        }

        if (rules.Any(r => r.Rule is "Numeric" or "Integer") && IsNumeric(value) && IsNumeric(other))
        {
            return Check(double.Parse(Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), double.Parse(Text(other).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        return PhpType(value) == PhpType(other) && Check(Size(value, rules), Size(other, rules));
    }

    /// <summary><c>gettype</c> as <c>isSameType</c> compares it.</summary>
    private static string PhpType(object? value) => value switch
    {
        null => "NULL",
        string => "string",
        long => "integer",
        double => "double",
        bool => "boolean",
        _ => value.GetType().Name,
    };

    /// <summary><c>getSize</c>: numeric value under a numeric rule, array count, file KB, else string length.</summary>
    private static double Size(object? value, List<(string Rule, string[] Parameters)> rules) => value switch
    {
        _ when IsNumeric(value) && rules.Any(r => r.Rule is "Numeric" or "Integer") => double.Parse(Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture),
        UploadedFileContent file => file.Length / 1024.0,
        IEnumerable items and not string => items.Cast<object?>().Count(),
        _ => Text(value).EnumerateRunes().Count(),
    };

    /// <summary>PHP 8 <c>is_numeric</c>: ints and floats, or a numeric string (surrounding whitespace allowed).</summary>
    internal static bool IsNumeric(object? value) => value switch
    {
        long or int or double => true,
        string text => NumericString().IsMatch(text),
        _ => false,
    };

    /// <summary><c>filter_var($value, FILTER_VALIDATE_EMAIL)</c> as the auth requests use it (same check as the rule).</summary>
    internal static bool IsEmailAddress(string text) => IsEmail(text);

    /// <summary>The <c>email</c> rule (RFC validation): one <c>@</c>, a non-empty local part and domain, no spaces.</summary>
    private static bool IsEmail(string text)
    {
        try
        {
            return new System.Net.Mail.MailAddress(text).Address == text;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Symfony's <c>guessExtension()</c> for the image types Laravel's <c>image</c> rule accepts; null otherwise.</summary>
    private static string? ImageExtension(UploadedFileContent file) => LaravelFileTypes.MimeType(file.Content) switch
    {
        "image/jpeg" => "jpg",
        "image/png" => "png",
        "image/gif" => "gif",
        "image/webp" => "webp",
        _ => null,
    };

    /// <summary><c>validateRequired</c> as <c>required_without</c> uses it for the other fields and the attribute.</summary>
    private static bool Present(object? value) => value switch
    {
        null => false,
        string text => text.Trim(PhpTrim).Length > 0,
        UploadedFileContent file => file.IsValid,
        IEnumerable items => items.Cast<object?>().Any(),
        _ => true,
    };

    /// <summary><c>distinct</c>'s loose <c>in_array</c>: scalars compared as PHP strings.</summary>
    private static bool PhpEquals(object? one, object? other) => !IsArray(one) && !IsArray(other) && Text(one) == Text(other);

    private static bool IsArray(object? value) => value is IEnumerable and not string;

    private static string Text(object? value) => value switch
    {
        null => "",
        bool flag => flag ? "1" : "",
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };

    /// <summary>A size rule's parameter; a non-numeric one (<c>max:</c> of an absent field) is NaN, so the rule fails as PHP 8's string comparison does.</summary>
    private static double Number(string[] parameters, int index) =>
        double.TryParse(parameters[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN;

    private static readonly string[] DateFormats =
    [
        "yyyy-M-d", "yyyy-M-d H:mm", "yyyy-M-d H:mm:ss", "yyyy-M-d'T'H:mm", "yyyy-M-d'T'H:mm:ss", "yyyy/M/d", "yyyy/M/d H:mm", "yyyy/M/d H:mm:ss",
    ];

    /// <summary>
    /// <c>validateDate</c>: a string (or number) that <c>strtotime</c> reads and <c>date_parse</c> gives a real calendar date —
    /// Ewan's forms send <c>Y-m-d</c> with an optional time; relative words have no date, so they fail as in Laravel.
    /// </summary>
    public static DateTime? LaravelDate(object? value) =>
        value is string or long or double && DateTime.TryParseExact(Text(value).Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    /// <summary>
    /// <c>validateAfter</c>: the value is a date later than the parameter — a date, else the named field's date. A parameter
    /// that is neither compares with <c>false</c>, so any date passes (Laravel's <c>compareDates</c>).
    /// </summary>
    private static bool After(object? value, string parameter, IValidationData data)
    {
        if (LaravelDate(value) is not { } date)
        {
            return false;
        }

        return (LaravelDate(parameter) ?? LaravelDate(data.Value(parameter))) is not { } other || date > other;
    }

    /// <summary>PHP <c>===</c> on decoded input: same type and value (a JSON number never equals its string).</summary>
    private static bool StrictEquals(object? value, object? other) => Equals(value, other);

    /// <summary><c>DigitsBetween</c> → <c>digits_between</c>.</summary>
    private static string Snake(string rule) => string.Concat(rule.Select((c, i) => char.IsUpper(c) ? (i == 0 ? "" : "_") + char.ToLowerInvariant(c) : c.ToString()));

    private static (string Rule, string[] Parameters) Parse(string text)
    {
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        var name = colon < 0 ? text : text[..colon];
        var rule = string.Concat(name.Split('_').Select(p => p.Length == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..])) switch
        {
            "Bool" => "Boolean", // ValidationRuleParser::normalizeRule
            "Int" => "Integer",
            var studly => studly,
        };

        // ValidationRuleParser::parseParameters: a regex keeps its commas.
        var parameters = colon < 0 ? [] : rule == "Regex" ? [text[(colon + 1)..]] : text[(colon + 1)..].Split(',');
        return Known.Contains(rule) ? (rule, parameters) : throw new InvalidOperationException($"rule '{name}' is not supported");
    }

    [GeneratedRegex(@"^[ \t\n\r\v\f]*[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?[ \t\n\r\v\f]*$")]
    private static partial Regex NumericString();

    /// <summary>PHP <c>FILTER_VALIDATE_INT</c>: optional sign, no leading zeros, surrounding whitespace allowed.</summary>
    [GeneratedRegex(@"^[ \t\n\r\v]*[+-]?(0|[1-9][0-9]*)[ \t\n\r\v]*$")]
    private static partial Regex PhpInt();

    [GeneratedRegex("[^0-9]")]
    private static partial Regex NonDigit();
}
