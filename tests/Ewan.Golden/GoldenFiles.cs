using System.Text.Json;
using Ewan.Golden.Json;
using Ewan.Golden.Model;

namespace Ewan.Golden;

/// <summary>Reads and writes scenario/golden files (FR-001, FR-002).</summary>
public static class GoldenFiles
{
    public const string ScenarioSuffix = ".scenario.json";
    public const string GoldenSuffix = ".golden.json";

    public static Scenario ReadScenario(string path) =>
        JsonSerializer.Deserialize<Scenario>(File.ReadAllText(path), CanonicalJson.Options)
        ?? throw new InvalidOperationException("empty scenario: " + path);

    public static Model.Golden ReadGolden(string path) =>
        JsonSerializer.Deserialize<Model.Golden>(File.ReadAllText(path), CanonicalJson.Options)
        ?? throw new InvalidOperationException("empty golden: " + path);

    public static void WriteGolden(string path, Model.Golden golden) =>
        File.WriteAllText(path, JsonSerializer.Serialize(golden, CanonicalJson.Options).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");

    public static string GoldenPathFor(string scenarioPath)
    {
        ArgumentNullException.ThrowIfNull(scenarioPath);
        return scenarioPath[..^ScenarioSuffix.Length] + GoldenSuffix;
    }
}
