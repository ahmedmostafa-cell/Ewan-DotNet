using System.Collections;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ewan.Application.Localization;

namespace Ewan.Application.Validation;

/// <summary>An uploaded file as Laravel's validator sees it (type <c>file</c>; size in KB = bytes / 1024).</summary>
public interface IUploadedFile
{
    long Length { get; }
}

/// <summary>
/// What a Laravel validator knows when it formats a failure: the locale, the request data (<c>Arr::get</c> by dotted
/// path), the rules per attribute (Laravel rule strings, keys may contain <c>*</c>), and the FormRequest's
/// <c>messages()</c> (string, or per-type map for size rules) and <c>attributes()</c>.
/// </summary>
public sealed record ValidationScope(
    string Locale,
    Func<string, object?> Value,
    IReadOnlyDictionary<string, string> Rules,
    IReadOnlyDictionary<string, object>? Messages = null,
    IReadOnlyDictionary<string, string>? Attributes = null);

/// <summary>
/// Laravel 8.83 <c>FormatsMessages</c> + <c>ReplacesAttributes</c>: the exact text <c>Validator::addFailure</c> stores
/// for (attribute, rule, parameters) — inline messages, <c>validation.custom</c>, per-type size messages, Ewan's
/// translated attribute names, implicit (wildcard) attributes, <c>:input</c> and every rule replacer. Verified
/// against Laravel (tools/compat/validation-parity-probe.php). Failures Laravel raises as PHP warnings (an array where
/// a string is expected, a missing parameter) throw here too, and surface as Laravel's 500.
/// </summary>
public sealed partial class LaravelValidationMessages(ValidationScope scope, LaravelTranslator? translator = null)
{
    private static readonly HashSet<string> SizeRules = new(StringComparer.Ordinal) { "Size", "Between", "Min", "Max", "Gt", "Lt", "Gte", "Lte" };
    private static readonly string[] NumericRules = ["Numeric", "Integer"];

    private readonly ValidationScope _scope = scope ?? throw new ArgumentNullException(nameof(scope));
    private readonly LaravelTranslator _t = translator ?? LaravelTranslator.Default;

    /// <summary><c>makeReplacements(getMessage($attribute, $rule), $attribute, $rule, $parameters)</c>; rule in StudlyCase.</summary>
    public string Format(string attribute, string rule, IReadOnlyList<string> parameters)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(parameters);
        return MakeReplacements(GetMessage(attribute, rule), attribute, rule, parameters);
    }

    /// <summary><c>validateUsingCustomRule</c>: a rule object's own <c>message()</c> with the attribute replacements.</summary>
    public string FormatCustom(string attribute, string message)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(message);
        return MakeReplacements(message, attribute, "Custom", []);
    }

    /// <summary><c>getDisplayableAttribute</c>: custom attributes, then <c>validation.attributes</c>, else raw (implicit) or snake → spaces.</summary>
    public string DisplayableAttribute(string attribute)
    {
        var primary = PrimaryAttribute(attribute);
        foreach (var name in attribute == primary ? [attribute] : new[] { attribute, primary })
        {
            if (_scope.Attributes is not null && _scope.Attributes.TryGetValue(name, out var custom))
            {
                return custom;
            }

            if (LaravelTranslator.ArrGet(_t.GetNode("validation.attributes", _scope.Locale), name) is JsonValue line
                && line.GetValue<string>() is { Length: > 0 } text && text != "0")
            {
                return text;
            }
        }

        return attribute != primary ? attribute : LaravelStr.Snake(attribute).Replace('_', ' ');
    }

    private string GetMessage(string attribute, string rule)
    {
        if (InlineMessage(attribute, rule) is { } inline)
        {
            return inline;
        }

        var lowerRule = LaravelStr.Snake(rule);
        var customKey = $"validation.custom.{attribute}.{lowerRule}";
        var custom = CustomMessageFromTranslator(customKey);
        if (custom != customKey)
        {
            return custom;
        }

        return SizeRules.Contains(rule)
            ? _t.Get($"validation.{lowerRule}.{AttributeType(attribute)}", _scope.Locale)
            : _t.Get($"validation.{lowerRule}", _scope.Locale);
    }

    private string? InlineMessage(string attribute, string rule)
    {
        var lowerRule = LaravelStr.Snake(rule);
        var source = _scope.Messages ?? new Dictionary<string, object>();
        foreach (var key in new[] { $"{attribute}.{lowerRule}", lowerRule })
        {
            foreach (var (sourceKey, entry) in source)
            {
                var matches = sourceKey.Contains('*', StringComparison.Ordinal)
                    ? Regex.IsMatch(key, "^" + Regex.Escape(sourceKey).Replace(@"\*", "([^.]*)", StringComparison.Ordinal) + @"\z")
                    : sourceKey == key;
                if (matches)
                {
                    return entry switch
                    {
                        string text => text,
                        IReadOnlyDictionary<string, string> perType when SizeRules.Contains(rule) => perType[AttributeType(attribute)],
                        _ => throw new InvalidOperationException("Array to string conversion"),
                    };
                }
            }
        }

        return null;
    }

    /// <summary><c>getCustomMessageFromTranslator</c>: exact <c>validation.custom</c> line, else a wildcard key in it, else the key.</summary>
    private string CustomMessageFromTranslator(string key)
    {
        if (_t.GetNode(key, _scope.Locale) is JsonValue exact)
        {
            return exact.GetValue<string>();
        }

        var search = key["validation.custom.".Length..];
        foreach (var (dotted, message) in Dot(_t.GetNode("validation.custom", _scope.Locale), ""))
        {
            if (search == dotted || (dotted.Contains('*', StringComparison.Ordinal) && StrIs(dotted, search)))
            {
                return message;
            }
        }

        return key;
    }

    private string MakeReplacements(string message, string attribute, string rule, IReadOnlyList<string> p)
    {
        var display = DisplayableAttribute(attribute);
        message = message.Replace(":attribute", display, StringComparison.Ordinal)
            .Replace(":ATTRIBUTE", LaravelStr.Upper(display), StringComparison.Ordinal)
            .Replace(":Attribute", LaravelStr.UcFirst(display), StringComparison.Ordinal);
        var input = _scope.Value(attribute);
        if (input is not IUploadedFile && (input is string || input is not IEnumerable))
        {
            message = message.Replace(":input", DisplayableValue(attribute, input), StringComparison.Ordinal);
        }

        return rule switch
        {
            "Between" or "DigitsBetween" => StrReplace(message, [":min", ":max"], p),
            "DateFormat" => message.Replace(":format", Param(p, 0), StringComparison.Ordinal),
            "Different" or "Same" or "InArray" => message.Replace(":other", DisplayableAttribute(Param(p, 0)), StringComparison.Ordinal),
            "Digits" => message.Replace(":digits", Param(p, 0), StringComparison.Ordinal),
            "Min" => message.Replace(":min", Param(p, 0), StringComparison.Ordinal),
            "Max" => message.Replace(":max", Param(p, 0), StringComparison.Ordinal),
            "Size" => message.Replace(":size", Param(p, 0), StringComparison.Ordinal),
            "MultipleOf" => message.Replace(":value", p.Count > 0 ? p[0] : "", StringComparison.Ordinal),
            "In" or "NotIn" or "EndsWith" or "StartsWith" or "RequiredArrayKeys" =>
                message.Replace(":values", string.Join(", ", p.Select(v => DisplayableValue(attribute, v))), StringComparison.Ordinal),
            "Mimetypes" or "Mimes" => message.Replace(":values", string.Join(", ", p), StringComparison.Ordinal),
            "RequiredWith" or "RequiredWithAll" or "RequiredWithout" or "RequiredWithoutAll" =>
                message.Replace(":values", string.Join(" / ", p.Select(DisplayableAttribute)), StringComparison.Ordinal),
            "Prohibits" => message.Replace(":other", string.Join(" / ", p.Select(DisplayableAttribute)), StringComparison.Ordinal),
            "Gt" or "Lt" or "Gte" or "Lte" => message.Replace(":value", CompareTarget(attribute, Param(p, 0)), StringComparison.Ordinal),
            "RequiredIf" or "AcceptedIf" or "DeclinedIf" or "ProhibitedIf" => StrReplace(message, [":other", ":value"],
                [DisplayableAttribute(Param(p, 0)), DisplayableValue(p[0], _scope.Value(p[0]))]),
            "RequiredUnless" or "ProhibitedUnless" => StrReplace(message, [":other", ":values"],
                [DisplayableAttribute(Param(p, 0)), string.Join(", ", p.Skip(1).Select(v => DisplayableValue(p[0], v)))]),
            "Before" or "BeforeOrEqual" or "After" or "AfterOrEqual" or "DateEquals" => message.Replace(":date",
                IsStrToTime(Param(p, 0)) ? DisplayableValue(attribute, p[0]) : DisplayableAttribute(p[0]), StringComparison.Ordinal),
            "Dimensions" => ReplaceNamed(message, p),
            _ => message,
        };
    }

    /// <summary><c>getDisplayableValue</c>: <c>validation.values.{attribute}.{value}</c>, then true/false/empty, else the PHP string.</summary>
    private string DisplayableValue(string attribute, object? value)
    {
        var key = $"validation.values.{attribute}.{LaravelStr.PhpString(value)}";
        var line = _t.Get(key, _scope.Locale);
        if (line != key)
        {
            return line;
        }

        return value switch
        {
            bool flag => flag ? "true" : "false",
            null => "empty",
            _ => LaravelStr.PhpString(value),
        };
    }

    /// <summary><c>replaceGt</c> & co: the other field's displayable name when it is absent, else its size.</summary>
    private string CompareTarget(string attribute, string other)
    {
        var value = _scope.Value(other);
        if (value is null)
        {
            return DisplayableAttribute(other);
        }

        if (LaravelStr.IsNumeric(value) && HasRule(attribute, NumericRules))
        {
            return LaravelStr.PhpString(value);
        }

        return value switch
        {
            string text => text.EnumerateRunes().Count().ToString(CultureInfo.InvariantCulture),
            IUploadedFile file => file.Length % 1024 == 0
                ? (file.Length / 1024).ToString(CultureInfo.InvariantCulture)
                : LaravelStr.PhpString(file.Length / 1024.0),
            IEnumerable items => items.Cast<object?>().Count().ToString(CultureInfo.InvariantCulture),
            _ => LaravelStr.PhpString(value).EnumerateRunes().Count().ToString(CultureInfo.InvariantCulture),
        };
    }

    private string AttributeType(string attribute)
    {
        if (HasRule(attribute, NumericRules))
        {
            return "numeric";
        }

        if (HasRule(attribute, ["Array"]))
        {
            return "array";
        }

        return _scope.Value(attribute) is IUploadedFile ? "file" : "string";
    }

    private bool HasRule(string attribute, string[] names)
    {
        var rules = _scope.Rules.TryGetValue(attribute, out var exact) ? exact
            : _scope.Rules.TryGetValue(PrimaryAttribute(attribute), out var wildcard) ? wildcard : "";
        return rules.Split('|').Any(r => names.Contains(LaravelStr.StudlyRule(r.Split(':', 2)[0])));
    }

    /// <summary>The wildcard rule key an attribute was expanded from (<c>items.*.id</c> for <c>items.0.id</c>), else itself.</summary>
    private string PrimaryAttribute(string attribute) =>
        _scope.Rules.Keys.FirstOrDefault(key => key.Contains('*', StringComparison.Ordinal)
            && Regex.IsMatch(attribute, "^" + Regex.Escape(key).Replace(@"\*", "[^.]*", StringComparison.Ordinal) + @"\z")) ?? attribute;

    private static string Param(IReadOnlyList<string> parameters, int index) =>
        index < parameters.Count ? parameters[index] : throw new InvalidOperationException($"Undefined array key {index}");

    /// <summary>PHP <c>str_replace(array $search, array $replace, $subject)</c>: pairwise, in order, missing replacements empty.</summary>
    private static string StrReplace(string subject, string[] search, IReadOnlyList<string> replace)
    {
        for (var i = 0; i < search.Length; i++)
        {
            subject = subject.Replace(search[i], i < replace.Count ? replace[i] : "", StringComparison.Ordinal);
        }

        return subject;
    }

    private static string ReplaceNamed(string message, IReadOnlyList<string> parameters)
    {
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parameter in parameters)
        {
            var pair = parameter.Split('=', 2);
            named[pair[0]] = pair.Length > 1 ? pair[1] : "";
        }

        return named.Aggregate(message, (current, entry) => current.Replace(":" + entry.Key, entry.Value, StringComparison.Ordinal));
    }

    /// <summary><c>Str::is</c> with a <c>*</c> pattern.</summary>
    private static bool StrIs(string pattern, string value) =>
        Regex.IsMatch(value, "^" + Regex.Escape(pattern).Replace(@"\*", ".*", StringComparison.Ordinal) + @"\z");

    /// <summary><c>Arr::dot</c> over a translation array (string leaves only).</summary>
    private static IEnumerable<(string Key, string Value)> Dot(JsonNode? node, string prefix)
    {
        if (node is not JsonObject obj)
        {
            yield break;
        }

        foreach (var (key, child) in obj)
        {
            if (child is JsonObject { Count: > 0 })
            {
                foreach (var nested in Dot(child, prefix + key + "."))
                {
                    yield return nested;
                }
            }
            else if (child is JsonValue leaf)
            {
                yield return (prefix + key, leaf.GetValue<string>());
            }
        }
    }

    /// <summary>
    /// Whether PHP <c>strtotime</c> accepts the rule parameter — Ewan passes field names (false) or <c>now()</c> /
    /// <c>date('Y-m-d')</c> strings; relative phrases and keywords are accepted as PHP does.
    /// </summary>
    private static bool IsStrToTime(string text) =>
        DateTime.TryParseExact(text, ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm:ss"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
        || RelativeTime().IsMatch(text);

    [GeneratedRegex(@"^\s*((now|today|tomorrow|yesterday|midnight|noon)|[+-]?\d+\s*(sec|second|min|minute|hour|day|week|fortnight|month|year)s?(\s+ago)?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex RelativeTime();
}
