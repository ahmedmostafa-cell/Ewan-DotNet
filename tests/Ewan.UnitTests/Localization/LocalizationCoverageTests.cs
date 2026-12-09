using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ewan.Application.Localization;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Localization;

/// <summary>
/// Q-03 (QC F308, F403, F404, F503): each locale answers its own language. Every translation key the source names —
/// literally, or under a prefix it completes at run time — must be in both lang files (no raw key, no answer borrowed
/// from the other language): the English line without Arabic script, the Arabic line with it. A structural fence: a key
/// added to the code without its two lines fails here.
/// </summary>
[Trait("Category", "Q03")]
public sealed partial class LocalizationCoverageTests
{
    /// <summary>Prefixes the code completes at run time (an order status, a wallet movement type, a sort key, …).</summary>
    private static readonly string[] DynamicPrefixes =
    [
        "dashboard.statistics", "api.orders", "dashboard.provider.order", "api.sort", "dashboard.wallet", "validation",
    ];

    /// <summary>Keys built from a literal the scan cannot see as a whole (the staff login answers, <c>dashboard.auth.{message}</c>).</summary>
    private static readonly string[] BuiltKeys =
    [
        "dashboard.auth.credentials_not_found", "dashboard.auth.not_active", "dashboard.auth.is_ban", "dashboard.auth.login_success",
        "dashboard.auth.logout_success",
    ];

    private static readonly Dictionary<string, JsonObject> Files = new(StringComparer.Ordinal)
    {
        ["en"] = Load("en"),
        ["ar"] = Load("ar"),
    };

    private static JsonObject Load(string locale) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Src, "Ewan.Application", "Localization", "Lang", locale + ".json")))!.AsObject();

    /// <summary>The line in <paramref name="locale"/>'s own file (no fallback to the other language).</summary>
    private static JsonNode? Own(string locale, string key)
    {
        var dot = key.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? Files[locale][key] : LaravelTranslator.ArrGet(Files[locale][key[..dot]], key[(dot + 1)..]);
    }

    public static TheoryData<string> SourceKeys()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(RepoPaths.Src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("Migrations", StringComparison.Ordinal)))
        {
            foreach (Match match in KeyLiteral().Matches(File.ReadAllText(file)))
            {
                keys.Add(match.Groups[1].Value);
            }
        }

        keys.UnionWith(BuiltKeys);
        foreach (var prefix in DynamicPrefixes)
        {
            foreach (var locale in Files.Keys)
            {
                keys.UnionWith(Leaves(Own(locale, prefix), prefix));
            }
        }

        // Attribute names are optional in either file (Laravel then prints the field name); the English file's are checked
        // for Arabic by The_english_file_holds_no_arabic_line.
        keys.RemoveWhere(k => k.StartsWith("validation.attributes.", StringComparison.Ordinal));

        // Laravel's stock placeholder (no field is called attribute-name).
        keys.Remove("validation.custom.attribute-name.rule-name");
        return new TheoryData<string>(keys);
    }

    private static IEnumerable<string> Leaves(JsonNode? node, string path) => node switch
    {
        JsonObject map => map.SelectMany(p => Leaves(p.Value, path + "." + p.Key)),
        JsonValue => [path],
        _ => [],
    };

    [Theory]
    [MemberData(nameof(SourceKeys))]
    public void Every_key_the_api_answers_has_an_english_and_an_arabic_line(string key)
    {
        var english = Own("en", key);
        var arabic = Own("ar", key);
        if (english is JsonObject || arabic is JsonObject)
        {
            // A group the code passes on (validation.attributes, a resource's whole map) — its leaves are checked one by one.
            return;
        }

        english.Should().NotBeNull($"en has no line for {key}, so English answers print the raw key or the Arabic line");
        arabic.Should().NotBeNull($"ar has no line for {key}, so Arabic answers fall back to English");
        ArabicScript().IsMatch(english!.GetValue<string>()).Should().BeFalse($"the English line of {key} is Arabic");
        ArabicScript().IsMatch(arabic!.GetValue<string>()).Should().BeTrue($"the Arabic line of {key} is not Arabic");
    }

    [Fact]
    public void The_english_file_holds_no_arabic_line()
    {
        Leaves(Files["en"], "").Select(path => path[1..])
            .Where(key => Own("en", key) is JsonValue line && ArabicScript().IsMatch(line.GetValue<string>()))
            .Should().BeEmpty("English answers must not borrow Arabic text (validation attribute names included)");
    }

    [Fact]
    public void Error_answers_follow_the_request_language()
    {
        LaravelTranslator.Default.Get("api.errors.model_not_found", "en").Should().Be("No data found");
        LaravelTranslator.Default.Get("api.errors.model_not_found", "ar").Should().Be("لم يتم العثور علي بيانات", "the Arabic text is Laravel's");
        LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", "en").Should().Be("The data was not saved, please try again");
        LaravelTranslator.Default.Get("dashboard/api.update.fail", "en").Should().NotBe("dashboard/api.update.fail");
    }

    [GeneratedRegex(@"""((?:api|dashboard|auth|validation|passwords|pagination|app/driver|dashboard/api|dashboard/admin)[./][A-Za-z0-9_./\-]*[A-Za-z0-9_])""")]
    private static partial Regex KeyLiteral();

    [GeneratedRegex(@"[؀-ۿ]")]
    private static partial Regex ArabicScript();
}
