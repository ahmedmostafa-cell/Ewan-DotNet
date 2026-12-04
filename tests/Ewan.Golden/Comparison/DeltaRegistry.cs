using System.Text.Json;
using Ewan.Golden.Json;

namespace Ewan.Golden.Comparison;

/// <summary>Loads <c>deltas/*.json</c> and rejects any delta never used by a replay (no stale deltas, design D16).</summary>
public static class DeltaRegistry
{
    public static IReadOnlyList<Delta> Load(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory.GetFiles(directory, "*.json")
            .Order(StringComparer.Ordinal)
            .SelectMany(file => JsonSerializer.Deserialize<List<Delta>>(File.ReadAllText(file), CanonicalJson.Options) ?? [])
            .ToList();
    }

    public static IReadOnlyList<Delta> Unused(IEnumerable<Delta> registered, IEnumerable<Delta> used)
    {
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(used);
        var usedSet = used.ToHashSet();
        return registered.Where(d => !usedSet.Contains(d)).ToList();
    }
}
