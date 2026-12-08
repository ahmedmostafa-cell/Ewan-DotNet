using System.Text.Json.Nodes;
using Ewan.Golden.Comparison;
using Ewan.Golden.Model;

namespace Ewan.UnitTests.Golden;

/// <summary>R-04 FR-004: shape comparison for goldens whose values depend on seed data; exact paths stay exact.</summary>
[Trait("Category", "R04")]
public sealed class ShapeComparisonTests
{
    private static readonly Scenario Shape = new("S-1", "GET /x", "s", "full", [], Compare: "shape", ExactPaths: ["status", "data[*].type", "sideEffects[*].path"]);

    private static StepResult Json(string body, params SideEffect[] effects) =>
        new(200, new Dictionary<string, string>(), JsonNode.Parse(body), null, effects);

    private static IEnumerable<string> Differences(Scenario scenario, StepResult golden, StepResult actual) =>
        GoldenComparer.Compare(scenario, [golden], [actual], []).Unexplained.Select(d => $"{d.Path} {d.Laravel}->{d.DotNet}");

    [Fact]
    public void Different_values_of_the_same_kind_pass_and_listed_paths_stay_exact()
    {
        var golden = Json("""{"status":true,"data":[{"id":1,"name":"Saudi","type":"a","flag":null}]}""");

        Differences(Shape, golden, Json("""{"status":true,"data":[{"id":7,"name":"Egypt","type":"a","flag":"x.png"},{"id":8,"name":"UAE","type":"a","flag":null}]}"""))
            .Should().BeEmpty("values and row counts are seed data; null matches any kind");
        Differences(Shape, golden, Json("""{"status":false,"data":[{"id":7,"name":"Egypt","type":"b","flag":null}]}"""))
            .Should().Equal("body:status true->false", "body:data[*].type \"a\"->\"b\"");
        Differences(Shape, golden, Json("""{"status":true,"data":[]}""")).Should().BeEmpty("an empty list is data");
        Differences(Shape, Json("""{"images":[]}"""), Json("""{"images":{"ar":"u"}}""")).Should().BeEmpty("PHP's empty map is []");
        Differences(Shape, Json("""{"images":{"ar":"u"}}"""), Json("""{"images":[]}""")).Should().BeEmpty();
        Differences(Shape, Json("""{"images":[1]}"""), Json("""{"images":{"ar":"u"}}""")).Should().Equal("body:images array->object");
    }

    [Fact]
    public void Kinds_and_keys_are_contract()
    {
        var golden = Json("""{"status":true,"data":{"id":1,"items":[{"n":1}]}}""");

        Differences(Shape, golden, Json("""{"status":true,"data":{"id":"1","items":[{"n":1}]}}""")).Should().Equal("body:data.id number->string");
        Differences(Shape, golden, Json("""{"status":true,"data":{"id":1,"items":[{"n":1}],"extra":0}}""")).Should().Equal("body:data.extra <absent>->present");
        Differences(Shape, golden, Json("""{"status":true,"data":{"items":[{"n":1}]}}""")).Should().Equal("body:data.id present-><absent>");
        Differences(Shape, golden, Json("""{"status":true,"data":{"id":1,"items":{"n":1}}}""")).Should().Equal("body:data.items array->object");
        Differences(Shape, golden, Json("""{"status":true,"data":{"id":1,"items":[{"n":true}]}}""")).Should().Equal("body:data.items[*].n number->boolean");
        Differences(Shape, golden, Json("""[1]""")).Should().Equal("body object->array");
    }

    [Fact]
    public void A_list_of_differently_shaped_entries_is_compared_entry_by_entry()
    {
        var golden = Json("""{"data":[{"type":"a","data":null},{"type":"b","data":[],"count":0},["x"],1]}""");

        Differences(Shape, golden, Json("""{"data":[{"type":"a","data":{"id":1}},{"type":"b","data":[{"id":2}],"count":-3},["y"],2]}""")).Should().BeEmpty();
        Differences(Shape, golden, Json("""{"data":[{"type":"a","data":null,"count":0},{"type":"b","data":[]},["x"],1]}"""))
            .Should().Equal("body:data[*].count <absent>->present", "body:data[*].count present-><absent>");
        Differences(Shape, golden, Json("""{"data":[{"type":"a","data":null}]}""")).Should().Equal("body:data 4 entries->1 entries");
    }

    [Fact]
    public void Side_effects_compare_by_shape_with_exact_paths()
    {
        var push = new SideEffect("fcm.googleapis.com", "POST", "/v1/send", JsonNode.Parse("""{"token":"a"}"""), null);

        Differences(Shape, Json("{}", push), Json("{}", push with { Body = JsonNode.Parse("""{"token":"b"}""") }, push)).Should().BeEmpty();
        Differences(Shape, Json("{}", push), Json("{}", push with { Path = "/other" })).Should().Equal("sideEffects[*].path \"/v1/send\"->\"/other\"");
    }

    [Fact]
    public void Exact_mode_is_the_default_and_unknown_modes_are_rejected()
    {
        var exact = Shape with { Compare = null };

        Differences(exact, Json("""{"id":1}"""), Json("""{"id":2}""")).Should().ContainSingle().Which.Should().StartWith("body ");
        Differences(Shape, Json("""{"id":1}"""), new StepResult(200, new Dictionary<string, string>(), null, "text", [])).Should().ContainSingle().Which.Should().StartWith("body ");
        FluentActions.Invoking(() => GoldenComparer.Compare(Shape with { Compare = "fuzzy" }, [], [], [])).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => GoldenComparer.Compare(null!, [], [], [])).Should().Throw<ArgumentNullException>();
    }
}
