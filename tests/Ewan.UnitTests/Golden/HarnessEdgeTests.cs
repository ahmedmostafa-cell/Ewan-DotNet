using System.Text.Json.Nodes;
using Ewan.Golden;
using Ewan.Golden.Comparison;
using Ewan.Golden.Model;
using Ewan.Golden.Normalisation;

namespace Ewan.UnitTests.Golden;

/// <summary>Edge branches of the harness that the happy paths do not reach.</summary>
[Trait("Category", "S003")]
public sealed class HarnessEdgeTests
{
    private static StepResult Plain(string? text, IReadOnlyDictionary<string, string>? headers = null, IReadOnlyList<SideEffect>? effects = null) =>
        new(200, headers ?? new Dictionary<string, string>(), null, text, [], [], effects ?? []);

    [Fact]
    public void Captures_take_nested_values_and_fail_on_missing_paths()
    {
        var captures = new Dictionary<string, string>();
        var step = new ScenarioStep("POST", "/login", Captures: new Dictionary<string, string> { ["token"] = "data.token", ["id"] = "data.id" });

        ScenarioRunner.Capture(step, JsonNode.Parse("""{"data":{"token":"abc","id":7}}"""), captures);
        captures.Should().Contain("token", "abc").And.Contain("id", "7");

        FluentActions.Invoking(() => ScenarioRunner.Capture(step, JsonNode.Parse("""{"data":{}}"""), captures)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => ScenarioRunner.Capture(step, null, captures)).Should().Throw<InvalidOperationException>();
        ScenarioRunner.Capture(new ScenarioStep("GET", "/"), null, captures);
    }

    [Fact]
    public void Comparer_reports_absent_headers_empty_bodies_and_side_effect_differences()
    {
        var withHeader = Plain(null, new Dictionary<string, string> { ["X-RateLimit-Limit"] = "60" });
        GoldenComparer.Compare("s", [withHeader], [Plain(null)], []).Unexplained.Single().DotNet.Should().Be("<absent>");
        GoldenComparer.Compare("s", [Plain(null)], [withHeader], []).Unexplained.Single().Laravel.Should().Be("<absent>");
        GoldenComparer.Compare("s", [Plain("ok")], [Plain(null)], []).Unexplained.Single().DotNet.Should().Be("<empty>");

        var push = new SideEffect("fcm.googleapis.com", "POST", "/v1/projects/ewanapp-119ff/messages:send", JsonNode.Parse("""{"m":1}"""), null);
        GoldenComparer.Compare("s", [Plain("ok", effects: [push])], [Plain("ok")], []).Unexplained.Single().Path.Should().Be("sideEffects");
        GoldenComparer.Compare("s", [Plain("ok", effects: [push])], [Plain("ok", effects: [push with { }])], []).Passed.Should().BeTrue();
    }

    [Fact]
    public void Deltas_for_other_scenarios_do_not_apply()
    {
        var delta = new Delta("S-1", "other", 0, "status", "500", "200", "r", "§4");
        var outcome = GoldenComparer.Compare("s", [Plain("ok") with { Status = 500 }], [Plain("ok")], [delta]);
        outcome.Passed.Should().BeFalse();
    }

    [Fact]
    public void Delta_must_match_step_path_and_both_values()
    {
        var golden = Plain("ok") with { Status = 500 };
        var actual = Plain("ok");
        foreach (var delta in new[]
        {
            new Delta("S-1", "s", 1, "status", "500", "200", "r", "§4"),
            new Delta("S-1", "s", 0, "body", "500", "200", "r", "§4"),
            new Delta("S-1", "s", 0, "status", "501", "200", "r", "§4"),
            new Delta("S-1", "s", 0, "status", "500", "201", "r", "§4"),
        })
        {
            GoldenComparer.Compare("s", [golden], [actual], [delta]).Passed.Should().BeFalse();
        }
    }

    [Fact]
    public void Rules_reject_objects_where_values_are_expected()
    {
        var step = new StepResult(200, new Dictionary<string, string>(), JsonNode.Parse("""{"id":{"x":1},"token":["a"]}"""), null, [], [], []);
        var normaliser = new Normaliser(RecordingEnvironment.JwtSecret);
        FluentActions.Invoking(() => normaliser.Normalise(step, 0, [new NormalisationRule("id", "newId", "t")])).Should().Throw<NormalisationException>();
        FluentActions.Invoking(() => normaliser.Normalise(step, 0, [new NormalisationRule("token", "jwt")])).Should().Throw<NormalisationException>();
    }

    [Fact]
    public void Null_delta_file_loads_as_empty()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "n.json"), "null");
            DeltaRegistry.Load(dir).Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Jwt_without_sub_is_rejected()
    {
        var claims = JwtFixture.Laravel();
        claims.Remove("sub");
        claims["sub"] = null!;
        FluentActions.Invoking(() => JwtValidator.Validate(JwtFixture.Token(claims), RecordingEnvironment.JwtSecret))
            .Should().Throw<NormalisationException>();
    }

    [Fact]
    public void Recording_environment_lists_every_captured_external_host() =>
        RecordingEnvironment.CapturedHosts.Should().Equal("fcm.googleapis.com", "oauth2.googleapis.com", "api.oursms.com");
}

/// <summary>Spec S-012: rows inserted under random UUID keys are ordered by content, so goldens are stable.</summary>
[Trait("Category", "S012")]
public sealed class UuidRowOrderTests
{
    [Fact]
    public void Added_uuid_rows_are_ordered_by_content_and_other_keys_by_key()
    {
        static Dictionary<string, string?> Row(string id, string user) => new(StringComparer.Ordinal) { ["id"] = id, ["notifiable_id"] = user };
        var before = Ewan.Golden.Database.DatabaseSnapshot.FromTables(new() { ["notifications"] = [], ["users"] = new() { ["2"] = new() { ["id"] = "2" } } });
        var first = Ewan.Golden.Database.DatabaseSnapshot.FromTables(new()
        {
            ["notifications"] = new() { ["ffffffff-0000-4000-8000-000000000000"] = Row("ffffffff-0000-4000-8000-000000000000", "3"), ["00000000-0000-4000-8000-000000000000"] = Row("00000000-0000-4000-8000-000000000000", "4") },
            ["users"] = new() { ["2"] = new() { ["id"] = "2" }, ["10"] = new() { ["id"] = "10" } },
        });

        var changes = Ewan.Golden.Database.DbDiffer.Diff(before, first);

        changes.Where(c => c.Table == "notifications").Select(c => c.After!["notifiable_id"]).Should().Equal("3", "4");
        changes.Where(c => c.Table == "users").Select(c => c.Key).Should().Equal("10");
    }
}
