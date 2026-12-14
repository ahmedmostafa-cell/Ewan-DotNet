using System.Text.Json;
using System.Text.RegularExpressions;
using Ewan.ContractTests.Replay;
using Ewan.Golden;

namespace Ewan.ContractTests.Traceability;

/// <summary>Reads the traceability matrix, the route manifest and the approved additions (S-005, design D23).</summary>
internal static partial class TraceabilityMatrix
{
    public sealed record Row(string Id, string Kind, string Owner, string Source, string Description, List<string> Evidence);

    private sealed record MatrixFile(List<Row> Rows);

    public sealed record LaravelRoute(string Owner, IReadOnlyList<string> Methods, string Path, string Action);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<Row> Rows { get; } =
        JsonSerializer.Deserialize<MatrixFile>(File.ReadAllText(Paths.Repo("docs", "traceability", "matrix.json")), Json)!.Rows;

    public static IReadOnlyList<LaravelRoute> Manifest { get; } = File.ReadAllLines(Paths.Repo("docs", "dotnet-migration", "route-story-manifest.md"))
        .Select(l => ManifestRow().Match(l))
        .Where(m => m.Success)
        .Select(m => new LaravelRoute(m.Groups[1].Value, m.Groups[2].Value.Split('|'), m.Groups[3].Value, m.Groups[4].Value))
        .ToList();

    public static IReadOnlyList<(string Method, string Path, string Owner)> ApprovedAdditions { get; } =
        File.ReadAllLines(Paths.Repo("docs", "architecture", "approved-route-additions.md"))
            .Select(l => AdditionRow().Match(l))
            .Where(m => m.Success)
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value))
            .ToList();

    /// <summary>Stories delivered so far (also the stories whose goldens replay).</summary>
    public static IReadOnlySet<string> Delivered => GoldenCatalog.ActiveStories;

    /// <summary><c>/api/x/{id}</c> and <c>api/x/{country}</c> compare equal; optional parameters keep their marker.</summary>
    public static string NormalisePath(string path) =>
        Parameter().Replace("/" + path.Trim('/'), m => m.Groups[1].Value.EndsWith('?') ? "{?}" : "{}");

    /// <summary>Resolves one evidence entry: <c>golden:S-016/client-countries/list-ar</c> or <c>test:Class.Method</c>.</summary>
    public static bool Resolves(string evidence)
    {
        if (evidence.StartsWith("golden:", StringComparison.Ordinal))
        {
            var scenario = Paths.Contract("Goldens", evidence["golden:".Length..] + GoldenFiles.ScenarioSuffix);
            return File.Exists(scenario) && File.Exists(GoldenFiles.GoldenPathFor(scenario));
        }

        if (evidence.StartsWith("test:", StringComparison.Ordinal))
        {
            var name = evidence["test:".Length..];
            var dot = name.LastIndexOf('.');
            if (dot <= 0)
            {
                return false;
            }

            var (type, method) = (name[..dot], name[(dot + 1)..]);
            // A partial test class may keep part of its tests in `Type.Topic.cs`.
            return Directory.GetFiles(Paths.Repo("tests"), type + ".cs", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Paths.Repo("tests"), type + ".*.cs", SearchOption.AllDirectories))
                .Any(f => File.ReadAllText(f).Contains(" " + method + "(", StringComparison.Ordinal));
        }

        return false;
    }

    [GeneratedRegex(@"^\| (S-\d{3}) \| ([A-Z|]+) \| `([^`]+)` \| `([^`]+)` \|$")]
    private static partial Regex ManifestRow();

    [GeneratedRegex(@"^\| ([A-Z]+) \| `([^`]+)` \| (S-\d{3}|[FG]-\d{2}) \|")]
    private static partial Regex AdditionRow();

    [GeneratedRegex(@"\{([^}]+)\}")]
    private static partial Regex Parameter();
}
