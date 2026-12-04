namespace Ewan.Golden;

/// <summary>
/// Resolves a scenario's seed name to SQL (spec S-004): <c>full</c> → <c>Seeds/full.sql</c>; <c>full+sms-on</c> →
/// <c>full.sql</c> followed by <c>Seeds/overlays/sms-on.sql</c>. Overlays switch setting branches on top of a base seed.
/// </summary>
public static class SeedLoader
{
    public static string Read(string seedsDirectory, string seedName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seedsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(seedName);
        var parts = seedName.Split('+', StringSplitOptions.TrimEntries);
        var files = new[] { Path.Combine(seedsDirectory, parts[0] + ".sql") }
            .Concat(parts.Skip(1).Select(overlay => Path.Combine(seedsDirectory, "overlays", overlay + ".sql")));
        return string.Join("\n", files.Select(file => File.Exists(file)
            ? File.ReadAllText(file)
            : throw new FileNotFoundException($"seed '{seedName}': missing {file}", file)));
    }
}
