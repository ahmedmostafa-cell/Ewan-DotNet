using System.Text.Json.Nodes;
using Ewan.Golden;
using Ewan.Golden.Comparison;
using Ewan.Golden.Json;
using Ewan.Golden.Model;
using Ewan.Golden.Normalisation;

namespace Ewan.UnitTests.Golden;

/// <summary>Spec S-003 FR-002/FR-006/FR-008 (R-04: response contracts): canonical JSON, comparison, deltas, files, requests.</summary>
[Trait("Category", "S003")]
public sealed class HarnessCoreTests
{
    internal static readonly Scenario S = new("S-1", "GET /x", "s", "minimal", []);

    private static StepResult Result(int status = 200, string? body = """{"a":1}""") =>
        new(status, new Dictionary<string, string> { ["Content-Type"] = "application/json" },
            body is null ? null : JsonNode.Parse(body), body is null ? "plain" : null, []);

    [Fact]
    public void Canonical_json_keeps_key_order_and_number_text_but_not_escaping()
    {
        CanonicalJson.TryParse("""{"b":1.50,"a":"\u0645"}""", out var escaped).Should().BeTrue();
        CanonicalJson.TryParse("""{"b":1.50,"a":"م"}""", out var literal).Should().BeTrue();

        CanonicalJson.Write(escaped).Should().Be(CanonicalJson.Write(literal));
        CanonicalJson.Write(escaped).Should().Contain("1.50").And.Match("*\"b\"*\"a\"*");
        CanonicalJson.TryParse("not json", out _).Should().BeFalse();
        CanonicalJson.TryParse("  ", out _).Should().BeFalse();
        CanonicalJson.Write(null).Should().Be("null");
    }

    [Fact]
    public void Comparer_passes_equal_results_and_fails_any_difference()
    {
        GoldenComparer.Compare(S, [Result()], [Result()], []).Passed.Should().BeTrue();

        var outcome = GoldenComparer.Compare(S, [Result()], [Result(status: 201, body: """{"a":2}""")], []);
        outcome.Passed.Should().BeFalse();
        outcome.Unexplained.Select(d => d.Path).Should().Equal("status", "body");

        GoldenComparer.Compare(S, [Result(body: null)], [Result(body: null)], []).Passed.Should().BeTrue();
        GoldenComparer.Compare(S, [Result()], [], []).Unexplained.Single().Path.Should().Be("steps");
        var headerDiff = GoldenComparer.Compare(S, [Result()], [Result() with { Headers = new Dictionary<string, string>() }], []);
        headerDiff.Unexplained.Single().Path.Should().Be("header:content-type");
    }

    [Fact]
    public void Registered_delta_explains_exactly_its_difference_and_is_reported_used()
    {
        var delta = new Delta("S-001", "s", 0, "status", "500", "422", "class-1 fix", "§4 empty cart");
        var outcome = GoldenComparer.Compare(S, [Result(status: 500)], [Result(status: 422)], [delta]);

        outcome.Passed.Should().BeTrue();
        outcome.UsedDeltas.Should().Equal(delta);
        DeltaRegistry.Unused([delta], outcome.UsedDeltas).Should().BeEmpty();

        var wrongValue = GoldenComparer.Compare(S, [Result(status: 500)], [Result(status: 404)], [delta]);
        wrongValue.Passed.Should().BeFalse();
        DeltaRegistry.Unused([delta], wrongValue.UsedDeltas).Should().Equal(delta);

        FluentActions.Invoking(() => GoldenComparer.Compare(S, null!, [], [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => GoldenComparer.Compare(S, [], null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => GoldenComparer.Compare(S, [], [], null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => DeltaRegistry.Unused(null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => DeltaRegistry.Unused([], null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Delta_registry_loads_json_files_and_tolerates_a_missing_folder()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.json"), """[{"story":"S-1","scenario":"s","step":0,"path":"status","laravel":"500","dotNet":"422","reason":"r","designRef":"§4"}]""");
            DeltaRegistry.Load(dir).Single().DotNet.Should().Be("422");
            DeltaRegistry.Load(Path.Combine(dir, "missing")).Should().BeEmpty();
            FluentActions.Invoking(() => DeltaRegistry.Load(null!)).Should().Throw<ArgumentNullException>();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Golden_files_round_trip()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var scenarioPath = Path.Combine(dir, "x" + GoldenFiles.ScenarioSuffix);
            File.WriteAllText(scenarioPath, """{"story":"S-1","routeId":"GET /x","name":"x","seed":"minimal","steps":[{"method":"GET","path":"/x"}]}""");
            var scenario = GoldenFiles.ReadScenario(scenarioPath);
            scenario.Steps.Single().Path.Should().Be("/x");

            var goldenPath = GoldenFiles.GoldenPathFor(scenarioPath);
            goldenPath.Should().EndWith(GoldenFiles.GoldenSuffix);
            GoldenFiles.WriteGolden(goldenPath, new Ewan.Golden.Model.Golden(new GoldenMetadata("laravel", "r", "8", "d", "minimal"), [Result()]));
            GoldenFiles.ReadGolden(goldenPath).Steps.Single().Status.Should().Be(200);

            File.WriteAllText(scenarioPath, "null");
            FluentActions.Invoking(() => GoldenFiles.ReadScenario(scenarioPath)).Should().Throw<InvalidOperationException>();
            File.WriteAllText(goldenPath, "null");
            FluentActions.Invoking(() => GoldenFiles.ReadGolden(goldenPath)).Should().Throw<InvalidOperationException>();
            FluentActions.Invoking(() => GoldenFiles.GoldenPathFor(null!)).Should().Throw<ArgumentNullException>();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task Requests_carry_host_headers_bodies_and_captures()
    {
        var captures = new Dictionary<string, string> { ["token"] = "T" };
        var json = ScenarioRunner.BuildRequest(new ScenarioStep("POST", "/a/{{token}}", new Dictionary<string, string> { ["Authorization"] = "Bearer {{token}}" }, JsonNode.Parse("""{"t":"{{token}}"}""")), captures);
        json.RequestUri!.ToString().Should().Be("/a/T");
        json.Headers.Host.Should().Be(RecordingEnvironment.Host);
        json.Headers.GetValues("Authorization").Single().Should().Be("Bearer T");
        (await json.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("""{"t":"T"}""");

        var form = ScenarioRunner.BuildRequest(new ScenarioStep("POST", "/f", Form: [new FormField("ar[name]", "x"), new FormField("_method", "PUT")]), captures);
        (await form.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("ar[name]").And.Contain("_method");

        ScenarioRunner.BuildRequest(new ScenarioStep("GET", "/g"), captures).Content.Should().BeNull();
        ScenarioRunner.Substitute("a{{repeat:x:3}}b{{token}}", captures).Should().Be("axxxbT");
        var listed = new Dictionary<string, string>();
        ScenarioRunner.Capture(new ScenarioStep("GET", "/l", Captures: new Dictionary<string, string> { ["first"] = "data.1.id" }), JsonNode.Parse("""{"data":[{"id":4},{"id":7}]}"""), listed);
        listed["first"].Should().Be("7", "captures index into arrays");
        FluentActions.Invoking(() => ScenarioRunner.Capture(new ScenarioStep("GET", "/l", Captures: new Dictionary<string, string> { ["x"] = "data.5.id" }), JsonNode.Parse("""{"data":[]}"""), listed))
            .Should().Throw<InvalidOperationException>();
        var token = ScenarioRunner.Substitute("{{jwt:1}}", captures);
        FluentActions.Invoking(() => JwtValidator.Validate(token, RecordingEnvironment.JwtSecret)).Should().NotThrow("fixture tokens are valid Laravel tokens");
        ScenarioRunner.Substitute("{{jwt:1}}", captures).Should().Be(token, "deterministic");
    }

    [Fact]
    public void Small_helpers_behave()
    {
        var map = new CorrelationMap();
        map.Placeholder("id:a", "5").Should().Be("<id:a#1>");
        map.Placeholder("id:a", "5").Should().Be("<id:a#1>");
        map.Placeholder("id:a", "6").Should().Be("<id:a#2>");
        FluentActions.Invoking(() => map.Placeholder(null!, "x")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => map.Placeholder("x", null!)).Should().Throw<ArgumentNullException>();

        ContractHeaders.Select([new("content-type", ["application/json"]), new("Date", ["x"]), new("X-RateLimit-Limit", ["60"])])
            .Keys.Should().Equal("content-type", "X-RateLimit-Limit");
        FluentActions.Invoking(() => ContractHeaders.Select(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => TimestampFormat.ToRegex(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => JwtValidator.Validate(null!, "s")).Should().Throw<ArgumentNullException>();
    }
}
