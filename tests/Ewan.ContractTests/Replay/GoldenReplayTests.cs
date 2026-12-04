using Ewan.Golden;
using Ewan.Golden.Comparison;

namespace Ewan.ContractTests.Replay;

/// <summary>
/// Replays every golden of every active story against .NET and fails on any unexplained difference or any delta
/// that no longer applies (spec S-003 FR-006/FR-007, design D16).
/// </summary>
[Trait("Category", "S003")]
public sealed class GoldenReplayTests(DotNetTarget target) : IClassFixture<DotNetTarget>
{
    private static readonly IReadOnlyList<Delta> Deltas = DeltaRegistry.Load(Paths.Contract("deltas"));

    public static TheoryData<string> ActiveScenarios => new(GoldenCatalog.Active.Select(p => Path.GetRelativePath(Paths.Contract("Goldens"), p)));

    [Theory]
    [MemberData(nameof(ActiveScenarios))]
    public async Task Golden_replays_identically_on_dotnet(string relativePath)
    {
        var scenarioPath = Paths.Contract("Goldens", relativePath);
        var scenario = GoldenFiles.ReadScenario(scenarioPath);
        var golden = GoldenFiles.ReadGolden(GoldenFiles.GoldenPathFor(scenarioPath));
        var seed = await File.ReadAllTextAsync(Paths.Contract("Seeds", scenario.Seed + ".sql"), TestContext.Current.CancellationToken);

        var actual = await ScenarioRunner.RunAsync(scenario, seed, target, TestContext.Current.CancellationToken);
        var outcome = GoldenComparer.Compare(scenario.Name, golden.Steps, actual, Deltas);

        outcome.Unexplained.Should().BeEmpty($"{relativePath} must match Laravel (or a registered delta)");
        DeltaRegistry.Unused(Deltas.Where(d => d.Scenario == scenario.Name && d.Story == scenario.Story), outcome.UsedDeltas)
            .Should().BeEmpty("a registered delta that no longer applies is stale and must be removed");
    }

    [Fact]
    public void Every_delta_belongs_to_an_active_golden()
    {
        var activeNames = GoldenCatalog.Active.Select(p => (GoldenCatalog.StoryOf(p), GoldenFiles.ReadScenario(p).Name)).ToHashSet();

        Deltas.Where(d => !activeNames.Contains((d.Story, d.Scenario))).Should().BeEmpty();
    }

    [Fact]
    public void Every_scenario_has_a_recorded_golden_and_pending_stories_are_reported()
    {
        GoldenCatalog.AllScenarios.Where(s => !File.Exists(GoldenFiles.GoldenPathFor(s))).Should().BeEmpty("record goldens with tools/Ewan.GoldenRecorder");

        foreach (var pending in GoldenCatalog.Pending)
        {
            TestContext.Current.SendDiagnosticMessage($"pending (owner {GoldenCatalog.StoryOf(pending)}): {Path.GetFileName(pending)}");
        }

        GoldenCatalog.Active.Should().NotBeEmpty();
    }
}
