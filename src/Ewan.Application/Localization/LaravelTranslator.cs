using System.Text.Json.Nodes;

namespace Ewan.Application.Localization;

/// <summary>
/// Laravel 8's <c>Illuminate\Translation\Translator</c> over Ewan's ported <c>resources/lang</c> (design D12; exported
/// verbatim by tools/compat/lang-export.php): the request locale first, then the <c>en</c> fallback, else the key
/// itself; <c>:name</c> / <c>:Name</c> / <c>:NAME</c> replacements via <c>strtr</c>. Unknown locales use <c>en</c>.
/// </summary>
public sealed class LaravelTranslator
{
    public const string FallbackLocale = "en";
    public const string DefaultLocale = "ar";

    private readonly IReadOnlyDictionary<string, JsonObject> _locales;

    public LaravelTranslator(IReadOnlyDictionary<string, JsonObject> locales) =>
        _locales = locales ?? throw new ArgumentNullException(nameof(locales));

    public static LaravelTranslator Default { get; } = new(new Dictionary<string, JsonObject>(StringComparer.Ordinal)
    {
        ["ar"] = LoadEmbedded("ar"),
        ["en"] = LoadEmbedded("en"),
    });

    /// <summary><c>__($key, $replace)</c> for a string line; returns the key when the line is missing or is an array.</summary>
    public string Get(string key, string locale, IReadOnlyDictionary<string, string>? replace = null) =>
        GetNode(key, locale) is JsonValue line ? Replace(line.GetValue<string>(), replace) : Replace(key, replace);

    /// <summary>
    /// The raw line (string or array) as <c>__($key)</c> resolves it, or null when no locale has it (Laravel then
    /// returns the key). Arrays count only when non-empty, as in <c>Translator::getLine</c>.
    /// </summary>
    public JsonNode? GetNode(string key, string locale)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(locale);
        var dot = key.IndexOf('.', StringComparison.Ordinal);
        var group = dot < 0 ? key : key[..dot];
        var item = dot < 0 ? null : key[(dot + 1)..];
        foreach (var candidate in new[] { locale, FallbackLocale }.Where(l => l.Length > 0))
        {
            var groupNode = _locales.TryGetValue(candidate, out var lines) ? lines[group] : null;
            var line = item is null ? groupNode : ArrGet(groupNode, item);
            if (line is JsonValue || line is JsonObject { Count: > 0 } || line is JsonArray { Count: > 0 })
            {
                return line;
            }
        }

        return null;
    }

    /// <summary><c>Arr::get($array, $key)</c>: a literal key containing dots wins, then dot-path traversal.</summary>
    public static JsonNode? ArrGet(JsonNode? node, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Child(node, key) is { } direct)
        {
            return direct;
        }

        if (!key.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        foreach (var segment in key.Split('.'))
        {
            node = Child(node, segment);
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    private static JsonNode? Child(JsonNode? node, string key) => node switch
    {
        JsonObject obj => obj.TryGetPropertyValue(key, out var value) ? value : null,
        JsonArray list when int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index) && index < list.Count => list[index],
        _ => null,
    };

    private static string Replace(string line, IReadOnlyDictionary<string, string>? replace)
    {
        if (replace is null || replace.Count == 0)
        {
            return line;
        }

        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in replace)
        {
            pairs[":" + LaravelStr.UcFirst(name)] = LaravelStr.UcFirst(value);
            pairs[":" + LaravelStr.Upper(name)] = LaravelStr.Upper(value);
            pairs[":" + name] = value;
        }

        return LaravelStr.Strtr(line, pairs);
    }

    internal static JsonObject LoadEmbedded(string locale)
    {
        using var stream = typeof(LaravelTranslator).Assembly.GetManifestResourceStream($"Ewan.Application.Localization.Lang.{locale}.json")
            ?? throw new InvalidOperationException($"missing embedded lang resource for '{locale}'");
        return JsonNode.Parse(stream)!.AsObject();
    }
}
