using System.Data;
using System.Text.Json.Nodes;
using Ewan.Golden;
using Ewan.Golden.Comparison;
using Ewan.Golden.Database;
using Ewan.Golden.Json;
using Ewan.Golden.Model;
using Ewan.Golden.Normalisation;
using MySqlConnector;

namespace Ewan.UnitTests.Golden;

/// <summary>Spec S-003 FR-002/FR-004/FR-006/FR-008: canonical JSON, diffs, comparison, deltas, files, requests.</summary>
[Trait("Category", "S003")]
public sealed class HarnessCoreTests
{
    private static StepResult Result(int status = 200, string? body = """{"a":1}""", IReadOnlyList<RowChange>? db = null) =>
        new(status, new Dictionary<string, string> { ["Content-Type"] = "application/json" },
            body is null ? null : JsonNode.Parse(body), body is null ? "plain" : null, db ?? [], [], []);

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
    public void Db_differ_reports_added_removed_and_changed_rows_deterministically()
    {
        var before = DatabaseSnapshot.FromTables(new()
        {
            ["users"] = new() { ["1"] = new() { ["id"] = "1", ["name"] = "a" }, ["2"] = new() { ["id"] = "2", ["name"] = "b" } },
            ["gone"] = new() { ["9"] = new() { ["id"] = "9" } },
        });
        var after = DatabaseSnapshot.FromTables(new()
        {
            ["users"] = new() { ["1"] = new() { ["id"] = "1", ["name"] = "z" }, ["3"] = new() { ["id"] = "3", ["name"] = "c" } },
            ["new"] = new() { ["1"] = new() { ["id"] = "1" } },
        });

        var diff = DbDiffer.Diff(before, after);

        diff.Select(d => $"{d.Table}:{d.Kind}:{d.Key}").Should().Equal("gone:removed:9", "new:added:1", "users:changed:1", "users:removed:2", "users:added:3");
        diff.Single(d => d.Kind == "changed").Before.Should().ContainKey("name").And.HaveCount(1);
        FluentActions.Invoking(() => DbDiffer.Diff(null!, after)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => DbDiffer.Diff(before, null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Redis_diff_reports_changes_and_ignores_equal_values()
    {
        var before = RedisSnapshot.FromValues(new() { [(0, "a")] = "1", [(1, "b")] = "x", [(1, "same")] = "s" });
        var after = RedisSnapshot.FromValues(new() { [(0, "a")] = "2", [(1, "c")] = "y", [(1, "same")] = "s" });

        RedisSnapshot.Diff(before, after).Select(c => $"{c.Database}:{c.Key}:{c.Kind}").Should().Equal("0:a:changed", "1:b:removed", "1:c:added");
        FluentActions.Invoking(() => RedisSnapshot.Diff(null!, after)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => RedisSnapshot.Diff(before, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Awaiting(() => RedisSnapshot.TakeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Canonical_db_values_are_runtime_independent()
    {
        var table = new DataTable();
        foreach (var (name, type) in new[] { ("dt", typeof(DateTime)), ("zero", typeof(DateTime)), ("d", typeof(double)), ("f", typeof(float)), ("m", typeof(decimal)), ("b", typeof(bool)), ("bf", typeof(bool)), ("bytes", typeof(byte[])), ("n", typeof(long)), ("s", typeof(string)), ("my", typeof(MySqlDateTime)), ("myzero", typeof(MySqlDateTime)), ("g", typeof(Guid)), ("nul", typeof(string)) })
        {
            table.Columns.Add(name, type);
        }

        table.Rows.Add(new DateTime(2026, 12, 4, 10, 11, 12), DateTime.MinValue, 0.1 + 0.2, 1.5f, 12.35m, true, false, new byte[] { 1, 255 }, 42L, "x",
            new MySqlDateTime(2026, 1, 2, 3, 4, 5, 0), new MySqlDateTime(), Guid.Empty, DBNull.Value);
        using var reader = table.CreateDataReader();
        reader.Read();

        Enumerable.Range(0, reader.FieldCount).Select(i => DatabaseSnapshot.Canonical(reader, i)).Should().Equal(
            "2026-12-04 10:11:12", "0000-00-00 00:00:00", "0.30000000000000004", "1.5", "12.35", "1", "0", "0x01FF", "42", "x",
            "2026-01-02 03:04:05", "0000-00-00 00:00:00", "00000000-0000-0000-0000-000000000000", null);
        FluentActions.Awaiting(() => DatabaseSnapshot.TakeAsync(null!)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Comparer_passes_equal_results_and_fails_any_difference()
    {
        GoldenComparer.Compare("s", [Result()], [Result()], []).Passed.Should().BeTrue();

        var outcome = GoldenComparer.Compare("s", [Result()], [Result(status: 201, body: """{"a":2}""")], []);
        outcome.Passed.Should().BeFalse();
        outcome.Unexplained.Select(d => d.Path).Should().Equal("status", "body");

        GoldenComparer.Compare("s", [Result(body: null)], [Result(body: null)], []).Passed.Should().BeTrue();
        GoldenComparer.Compare("s", [Result()], [], []).Unexplained.Single().Path.Should().Be("steps");
        var headerDiff = GoldenComparer.Compare("s", [Result()], [Result() with { Headers = new Dictionary<string, string>() }], []);
        headerDiff.Unexplained.Single().Path.Should().Be("header:content-type");
    }

    [Fact]
    public void Registered_delta_explains_exactly_its_difference_and_is_reported_used()
    {
        var delta = new Delta("S-001", "s", 0, "status", "500", "422", "class-1 fix", "§4 empty cart");
        var outcome = GoldenComparer.Compare("s", [Result(status: 500)], [Result(status: 422)], [delta]);

        outcome.Passed.Should().BeTrue();
        outcome.UsedDeltas.Should().Equal(delta);
        DeltaRegistry.Unused([delta], outcome.UsedDeltas).Should().BeEmpty();

        var wrongValue = GoldenComparer.Compare("s", [Result(status: 500)], [Result(status: 404)], [delta]);
        wrongValue.Passed.Should().BeFalse();
        DeltaRegistry.Unused([delta], wrongValue.UsedDeltas).Should().Equal(delta);

        FluentActions.Invoking(() => GoldenComparer.Compare("s", null!, [], [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => GoldenComparer.Compare("s", [], null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => GoldenComparer.Compare("s", [], [], null!)).Should().Throw<ArgumentNullException>();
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
    }

    [Fact]
    public void Small_helpers_behave()
    {
        var map = new CorrelationMap();
        map.Placeholder("id:a", "5").Should().Be("<id:a#1>");
        map.Placeholder("id:a", "5").Should().Be("<id:a#1>");
        map.Placeholder("id:a", "6").Should().Be("<id:a#2>");
        map.TryGet("id:a", "7", out _).Should().BeFalse();
        FluentActions.Invoking(() => map.Placeholder(null!, "x")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => map.Placeholder("x", null!)).Should().Throw<ArgumentNullException>();

        ContractHeaders.Select([new("content-type", ["application/json"]), new("Date", ["x"]), new("X-RateLimit-Limit", ["60"])])
            .Keys.Should().Equal("content-type", "X-RateLimit-Limit");
        FluentActions.Invoking(() => ContractHeaders.Select(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => TimestampFormat.ToRegex(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => JwtValidator.Validate(null!, "s")).Should().Throw<ArgumentNullException>();

        HarnessConnection.Options("Server=x;Database=y").Should().Contain("Treat Tiny As Boolean=False");
    }
}
