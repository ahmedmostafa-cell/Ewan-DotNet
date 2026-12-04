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

    public static IEnumerable<string> Active => AllScenarios.Where(s => ActiveStories.Contains(StoryOf(s)));

    public static IEnumerable<string> Pending => AllScenarios.Where(s => !ActiveStories.Contains(StoryOf(s)));
}
