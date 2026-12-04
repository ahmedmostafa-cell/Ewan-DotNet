namespace Ewan.Golden.Comparison;

/// <summary>Response headers consumers depend on (plan clarification). Others are informational and not compared.</summary>
public static class ContractHeaders
{
    public static readonly IReadOnlySet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Content-Type", "X-RateLimit-Limit", "X-RateLimit-Remaining", "Retry-After", "Location",
    };

    public static SortedDictionary<string, string> Select(IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var selected = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in headers)
        {
            if (Names.Contains(name))
            {
                selected[name] = string.Join(", ", values);
            }
        }

        return selected;
    }
}
