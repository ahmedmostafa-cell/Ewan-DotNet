using System.Text.Json;
using Ewan.Golden.Json;
using Ewan.Golden.Model;

namespace Ewan.Golden.Comparison;

/// <summary>
/// Compares a recorded golden with a replayed result, both already normalised (spec S-003 US2). A difference is
/// accepted only if a registered delta matches it exactly; every accepted delta is reported as used.
/// </summary>
public static class GoldenComparer
{
    public sealed record Difference(int Step, string Path, string Laravel, string DotNet);

    public sealed record Outcome(IReadOnlyList<Difference> Unexplained, IReadOnlyList<Delta> UsedDeltas)
    {
        public bool Passed => Unexplained.Count == 0;
    }

    public static Outcome Compare(string scenario, IReadOnlyList<StepResult> golden, IReadOnlyList<StepResult> actual, IReadOnlyList<Delta> deltas)
    {
        ArgumentNullException.ThrowIfNull(golden);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(deltas);
        var differences = new List<Difference>();

        if (golden.Count != actual.Count)
        {
            differences.Add(new Difference(-1, "steps", golden.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), actual.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        for (var i = 0; i < Math.Min(golden.Count, actual.Count); i++)
        {
            var g = golden[i];
            var a = actual[i];
            Check(differences, i, "status", g.Status.ToString(System.Globalization.CultureInfo.InvariantCulture), a.Status.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var name in g.Headers.Keys.Union(a.Headers.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
            {
                Check(differences, i, "header:" + name.ToLowerInvariant(), g.Headers.GetValueOrDefault(name) ?? "<absent>", a.Headers.GetValueOrDefault(name) ?? "<absent>");
            }

            Check(differences, i, "body", g.Body is null ? g.TextBody ?? "<empty>" : CanonicalJson.Write(g.Body), a.Body is null ? a.TextBody ?? "<empty>" : CanonicalJson.Write(a.Body));
            Check(differences, i, "db", Serialize(g.Db), Serialize(a.Db));
            Check(differences, i, "redis", Serialize(g.Redis), Serialize(a.Redis));
            Check(differences, i, "sideEffects", Serialize(g.SideEffects), Serialize(a.SideEffects));
        }

        var applicable = deltas.Where(d => d.Scenario == scenario).ToList();
        var used = new List<Delta>();
        var unexplained = new List<Difference>();
        foreach (var difference in differences)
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

    private static void Check(List<Difference> differences, int step, string path, string laravel, string dotnet)
    {
        if (!string.Equals(laravel, dotnet, StringComparison.Ordinal))
        {
            differences.Add(new Difference(step, path, laravel, dotnet));
        }
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, CanonicalJson.Options);
}
