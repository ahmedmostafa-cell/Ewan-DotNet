using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Golden.Json;
using Ewan.Golden.Model;

namespace Ewan.Golden.Comparison;

/// <summary>
/// Compares a recorded golden with a replayed result, both already normalised (spec S-003 US2; rev 4: the response
/// contract — status, contract headers, body, push/SMS calls). A difference is accepted only if a registered delta
/// matches it exactly; every accepted delta is reported as used.
/// </summary>
public static class GoldenComparer
{
    public const string Exact = "exact";
    public const string Shape = "shape";

    public sealed record Difference(int Step, string Path, string Laravel, string DotNet);

    public sealed record Outcome(IReadOnlyList<Difference> Unexplained, IReadOnlyList<Delta> UsedDeltas)
    {
        public bool Passed => Unexplained.Count == 0;
    }

    public static Outcome Compare(Scenario scenario, IReadOnlyList<StepResult> golden, IReadOnlyList<StepResult> actual, IReadOnlyList<Delta> deltas)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(golden);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(deltas);
        var mode = scenario.Compare ?? Exact;
        if (mode is not (Exact or Shape))
        {
            throw new InvalidOperationException($"scenario {scenario.Name}: unknown compare mode '{mode}'");
        }

        var exactPaths = new HashSet<string>(scenario.ExactPaths ?? [], StringComparer.Ordinal);
        var differences = new List<Difference>();

        if (golden.Count != actual.Count)
        {
            differences.Add(new Difference(-1, "steps", Text(golden.Count), Text(actual.Count)));
        }

        for (var i = 0; i < Math.Min(golden.Count, actual.Count); i++)
        {
            var g = golden[i];
            var a = actual[i];
            Check(differences, i, "status", Text(g.Status), Text(a.Status));
            foreach (var name in g.Headers.Keys.Union(a.Headers.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
            {
                Check(differences, i, "header:" + name.ToLowerInvariant(), g.Headers.GetValueOrDefault(name) ?? "<absent>", a.Headers.GetValueOrDefault(name) ?? "<absent>");
            }

            if (mode == Shape && g.Body is not null && a.Body is not null)
            {
                ShapeDiff(differences, i, g.Body, a.Body, exactPaths, "", effects: false);
                ShapeDiff(differences, i, Node(g.SideEffects), Node(a.SideEffects), exactPaths, "sideEffects", effects: true);
            }
            else
            {
                Check(differences, i, "body", g.Body is null ? g.TextBody ?? "<empty>" : CanonicalJson.Write(g.Body), a.Body is null ? a.TextBody ?? "<empty>" : CanonicalJson.Write(a.Body));
                Check(differences, i, "sideEffects", JsonSerializer.Serialize(g.SideEffects, CanonicalJson.Options), JsonSerializer.Serialize(a.SideEffects, CanonicalJson.Options));
            }
        }

        var applicable = deltas.Where(d => d.Scenario == scenario.Name).ToList();
        var used = new List<Delta>();
        var unexplained = new List<Difference>();
        foreach (var difference in differences.Distinct())
        {
            var delta = applicable.FirstOrDefault(d => d.Step == difference.Step && d.Path == difference.Path
                                                       && d.Laravel == difference.Laravel && d.DotNet == difference.DotNet);
            if (delta is null)
            {
                unexplained.Add(difference);
            }
            else
            {
                used.Add(delta);
            }
        }

        return new Outcome(unexplained, used);
    }

    /// <summary>
    /// Shape mode: same keys and value kinds; <c>null</c> on either side matches any kind (nullable data); an empty array
    /// matches an object (PHP's empty map); array elements
    /// are compared with the first recorded element and an empty array on either side matches (row counts are data) — unless
    /// the recorded elements differ in keys: then the array is a fixed list compared entry by entry, with the same length;
    /// a path listed in <paramref name="exactPaths"/> (dotted, <c>[*]</c> for elements; side effects under
    /// <c>sideEffects[*]</c>) must match exactly.
    /// </summary>
    private static void ShapeDiff(List<Difference> differences, int step, JsonNode? golden, JsonNode? actual, HashSet<string> exactPaths, string path, bool effects)
    {
        var where = Where(path, effects);
        if (exactPaths.Contains(path))
        {
            Check(differences, step, where, CanonicalJson.Write(golden), CanonicalJson.Write(actual));
            return;
        }

        if (golden is null || actual is null)
        {
            return;
        }

        var (gKind, aKind) = (Kind(golden), Kind(actual));
        if (EmptyPhpArray(golden, actual) || EmptyPhpArray(actual, golden))
        {
            return; // PHP encodes an empty array as [] even when it is a key → value map
        }

        if (gKind != aKind)
        {
            differences.Add(new Difference(step, where, gKind, aKind));
            return;
        }

        if (golden is JsonObject gObject)
        {
            var aObject = (JsonObject)actual;
            foreach (var key in gObject.Select(p => p.Key).Union(aObject.Select(p => p.Key), StringComparer.Ordinal))
            {
                var child = path.Length == 0 ? key : path + "." + key;
                if (!gObject.ContainsKey(key) || !aObject.ContainsKey(key))
                {
                    differences.Add(new Difference(step, Where(child, effects), gObject.ContainsKey(key) ? "present" : "<absent>", aObject.ContainsKey(key) ? "present" : "<absent>"));
                    continue;
                }

                ShapeDiff(differences, step, gObject[key], aObject[key], exactPaths, child, effects);
            }
        }
        else if (golden is JsonArray gArray && gArray.Count > 0)
        {
            // A fixed list of differently shaped entries (Laravel's provider home sections) is compared entry by entry.
            var aArray = (JsonArray)actual;
            var positional = gArray.Any(e => !SameKeys(e, gArray[0]));
            if (positional && aArray.Count != gArray.Count)
            {
                differences.Add(new Difference(step, where, $"{gArray.Count} entries", $"{aArray.Count} entries"));
                return;
            }

            for (var i = 0; i < aArray.Count; i++)
            {
                ShapeDiff(differences, step, positional ? gArray[i] : gArray[0], aArray[i], exactPaths, path + "[*]", effects);
            }
        }
    }

    private static bool SameKeys(JsonNode? one, JsonNode? other) =>
        one is not JsonObject a || other is not JsonObject b
        || a.Select(p => p.Key).Order(StringComparer.Ordinal).SequenceEqual(b.Select(p => p.Key).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    private static bool EmptyPhpArray(JsonNode one, JsonNode other) => one is JsonArray { Count: 0 } && other is JsonObject;

    private static string Where(string path, bool effects) => effects ? path : path.Length == 0 ? "body" : "body:" + path;

    private static string Kind(JsonNode node) => node.GetValueKind() switch
    {
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        _ => "boolean",
    };

    private static JsonNode Node(IReadOnlyList<SideEffect> effects) => JsonSerializer.SerializeToNode(effects, CanonicalJson.Options)!;

    private static string Text(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void Check(List<Difference> differences, int step, string path, string laravel, string dotnet)
    {
        if (!string.Equals(laravel, dotnet, StringComparison.Ordinal))
        {
            differences.Add(new Difference(step, path, laravel, dotnet));
        }
    }
}
