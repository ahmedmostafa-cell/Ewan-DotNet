using System.Text.Json.Nodes;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.UnitTests.Infrastructure;

namespace Ewan.UnitTests.Compat;

/// <summary>
/// Spec S-007: .NET output equals Laravel 8's byte-for-byte (tools/compat/response-parity-probe.php boots the real
/// Ewan-Laravel app: response()->json, JsonResource::collection(paginator), Carbon format/toJSON/diffForHumans).
/// </summary>
[Trait("Category", "S007")]
public sealed class ResponseParityTests
{
    private static readonly JsonObject Expected = JsonNode.Parse(File.ReadAllText(Path.Combine(
        RepoPaths.Root, "tests", "Ewan.UnitTests", "Compat", "response-parity.expected.json")))!.AsObject();

    private static readonly Dictionary<string, object?> JsonCorpus = new()
    {
        ["ints"] = new object[] { 0L, 5L, -3L, 2147483648L, long.MaxValue },
        ["floats"] = new object[] { 0.0, 15.0, -2.0, 1.5, 0.1 + 0.2, 12.345, 999999.99, 1e15, 1e16, 1.0e25, 0.0001, 0.00001, 1.0e-7, 123456789.123, 46.6753 },
        ["strings"] = new object[] { "plain", "مرحبا", "a/b", "q\"uote", "line\nbreak", "tab\t", @"back\slash", "<tag>&amp;", "\U0001F600", "" },
        ["literals"] = new object?[] { true, false, null },
        ["empty"] = new PhpMap(),
        ["list"] = Php.List([1L, 2L]),
        ["keyed_from_one"] = Keyed((1L, "a"), (2L, "b")),
        ["sparse"] = Keyed((0L, "a"), (2L, "b")),
        ["string_keys"] = Php.Obj(("x", 1L), ("y", Php.Obj(("z", null)))),
        ["numeric_string_keys"] = Keyed(("5", "five"), ("05", "oh-five")),
    };

    public static TheoryData<string> JsonCases => new(JsonCorpus.Keys);

    public static TheoryData<string> PageCases => new(Expected["pages"]!.AsObject().Select(p => p.Key));

    public static TheoryData<string, string> DiffCases => new(
        Expected["diffForHumans"]!.AsObject().SelectMany(l => l.Value!.AsObject().Select(d => (l.Key, d.Key))));

    [Theory]
    [MemberData(nameof(JsonCases))]
    public void Json_encoding_is_byte_identical(string name) =>
        PhpJson.Serialize(JsonCorpus[name]).Should().Be((string)Expected["json"]![name]!);

    [Fact]
    public void Json_content_type_matches() => ((string)Expected["jsonContentType"]!).Should().Be("application/json");

    [Theory]
    [MemberData(nameof(PageCases))]
    public void Paginated_resource_collections_are_byte_identical(string key)
    {
        var parts = key.Split('_');
        var total = int.Parse(parts[0][1..], System.Globalization.CultureInfo.InvariantCulture);
        var perPage = int.Parse(parts[1][2..], System.Globalization.CultureInfo.InvariantCulture);
        var page = int.Parse(parts[2][1..], System.Globalization.CultureInfo.InvariantCulture);
        var first = ((page - 1) * perPage) + 1;
        var items = total == 0 ? [] : Enumerable.Range(first, Math.Min(total, page * perPage) - first + 1)
            .Select(id => (object?)Php.Obj(("id", (long)id))).ToList();

        var response = LaravelPaginator.ResourceCollection(items, total, perPage, page, new PageUrl("http://ewan.test/api/client/orders", new()), parts[3],
            Php.Obj(("status", "success"), ("message", "")));

        PhpJson.Serialize(response).Should().Be((string)Expected["pages"]![key]!);
    }

    [Fact]
    public void Formats_and_toJson_match_carbon()
    {
        var moment = new DateTime(2026, 3, 5, 9, 7, 3).AddTicks(1234560);
        foreach (var (format, expected) in Expected["formats"]!.AsObject())
        {
            LaravelDates.Format(moment, format).Should().Be((string)expected!, format);
        }

        LaravelDates.ToJson(moment).Should().Be((string)Expected["toJSON"]!);
    }

    [Theory]
    [MemberData(nameof(DiffCases))]
    public void Diff_for_humans_matches_carbon(string locale, string delta)
    {
        var now = new DateTime(2026, 12, 4, 15, 30, 0);
        var seconds = delta[0] == '+' ? Seconds(delta[1..]) : -Seconds(delta);

        LaravelDates.DiffForHumans(now.AddSeconds(seconds), now, locale)
            .Should().Be((string)Expected["diffForHumans"]![locale]![delta]!);
    }

    private static int Seconds(string delta) => delta[^1] switch
    {
        's' => int.Parse(delta[..^1], System.Globalization.CultureInfo.InvariantCulture),
        'm' => int.Parse(delta[..^1], System.Globalization.CultureInfo.InvariantCulture) * 60,
        'h' => int.Parse(delta[..^1], System.Globalization.CultureInfo.InvariantCulture) * 3600,
        _ => int.Parse(delta[..^1], System.Globalization.CultureInfo.InvariantCulture) * 86400,
    };

    private static PhpMap Keyed(params (object Key, object? Value)[] entries)
    {
        var map = new PhpMap();
        foreach (var (key, value) in entries)
        {
            map.Set(key, value);
        }

        return map;
    }
}
