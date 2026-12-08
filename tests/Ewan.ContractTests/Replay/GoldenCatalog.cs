using Ewan.Golden;

namespace Ewan.ContractTests.Replay;

/// <summary>Which goldens are replayed now (stories listed in active-stories.txt) and which are pending (spec S-003 US3).</summary>
internal static class GoldenCatalog
{
    public static IReadOnlySet<string> ActiveStories { get; } = File.ReadAllLines(Paths.Contract("active-stories.txt"))
        .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlyList<string> AllScenarios { get; } = Directory
        .GetFiles(Paths.Contract("Goldens"), "*" + GoldenFiles.ScenarioSuffix, SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).ToList();

    public static string StoryOf(string scenarioPath) =>
        Path.GetRelativePath(Paths.Contract("Goldens"), scenarioPath).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];

    /// <summary>
    /// Scenarios replayed for active stories. A <c>"reference": true</c> scenario is a Laravel recording other tests read
    /// (S-012's FCM capture on Laravel's own seed) and is not replayed.
    /// </summary>
    public static IEnumerable<string> Active => AllScenarios.Where(s => ActiveStories.Contains(StoryOf(s)) && !IsReference(s));

    public static bool IsReference(string scenarioPath) =>
        System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(scenarioPath))?["reference"]?.GetValue<bool>() == true;

    public static IEnumerable<string> Pending => AllScenarios.Where(s => !ActiveStories.Contains(StoryOf(s)));
}
