using Ewan.Golden;
using Ewan.Golden.Model;
using Ewan.GoldenRecorder;

// Usage: dotnet run --project tools/Ewan.GoldenRecorder -- --laravel <path> [--ref origin/release] [--story S-016] [--scenario <file>] [--identity-protocol | --rate-limit-protocol | --storage-protocol | --primitives-protocol]
var options = Args.Parse(args);
var repo = RepoRoot.Find();
var schema = await File.ReadAllTextAsync(Path.Combine(repo, "db", "schema", "ewan-schema.provisional.sql")).ConfigureAwait(false);
var goldens = Path.Combine(repo, "tests", "Ewan.ContractTests", "Goldens");
var seeds = Path.Combine(repo, "tests", "Ewan.ContractTests", "Seeds");

var scenarios = options.Scenario is not null
    ? [Path.GetFullPath(options.Scenario)]
    : Directory.GetFiles(options.Story is null ? goldens : Path.Combine(goldens, options.Story), "*" + GoldenFiles.ScenarioSuffix, SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).ToArray();
Console.WriteLine($"{scenarios.Length} scenario(s)");

await using var laravel = await LaravelTarget.StartAsync(options.Laravel, options.Ref, schema, CancellationToken.None).ConfigureAwait(false);
if (args.Contains("--primitives-protocol"))
{
    // Design S-014: SQL + effects of the shared write paths.
    return await PrimitivesProtocol.RunAsync(laravel, repo, SeedLoader.Read(seeds, "full"), CancellationToken.None).ConfigureAwait(false);
}

if (args.Contains("--storage-protocol"))
{
    // Design D13/D25 cross-runtime storage test (S-011).
    return await StorageProtocol.RunAsync(laravel, repo, CancellationToken.None).ConfigureAwait(false);
}

if (args.Contains("--rate-limit-protocol"))
{
    // Design D26 alternating-runtime test (S-010); see laravel-compat/README.md.
    return await RateLimitProtocol.RunAsync(laravel, repo, SeedLoader.Read(seeds, "full"), CancellationToken.None).ConfigureAwait(false);
}

if (options.IdentityProtocol)
{
    // Design D11 container-replacement test (S-009); see laravel-compat/README.md.
    return await IdentityProtocol.RunAsync(laravel, repo, SeedLoader.Read(seeds, "full"), CancellationToken.None).ConfigureAwait(false);
}

foreach (var path in scenarios)
{
    var scenario = GoldenFiles.ReadScenario(path);
    var seed = SeedLoader.Read(seeds, scenario.Seed);
    var steps = await ScenarioRunner.RunAsync(scenario, seed, laravel).ConfigureAwait(false);
    var golden = new Golden(
        new GoldenMetadata("laravel", laravel.LaravelRef, laravel.MySqlVersion, DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), scenario.Seed),
        steps);
    GoldenFiles.WriteGolden(GoldenFiles.GoldenPathFor(path), golden);
    Console.WriteLine($"recorded {Path.GetRelativePath(repo, path)}: {string.Join(", ", steps.Select(s => s.Status))}");
}

return 0;

internal sealed record Args(string Laravel, string Ref, string? Story, string? Scenario, bool IdentityProtocol)
{
    public static Args Parse(string[] args)
    {
        string? Value(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();
        return new Args(
            Value("--laravel") ?? throw new ArgumentException("--laravel <path to Ewan-Laravel checkout> is required"),
            Value("--ref") ?? "origin/release",
            Value("--story"),
            Value("--scenario"),
            args.Contains("--identity-protocol"));
    }
}

internal static class RepoRoot
{
    public static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Ewan.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Ewan.sln not found");
    }
}
