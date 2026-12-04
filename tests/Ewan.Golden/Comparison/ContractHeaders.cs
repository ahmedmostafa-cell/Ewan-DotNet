namespace Ewan.Golden.Comparison;

/// <summary>Response headers consumers depend on (plan clarification). Others are informational and not compared.</summary>
public static class ContractHeaders
{
    public static readonly IReadOnlySet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Content-Type", "X-RateLimit-Limit", "X-RateLimit-Remaining", "Retry-After", "Location",
        "Access-Control-Allow-Origin", "Access-Control-Allow-Methods", "Access-Control-Allow-Headers",
        "Access-Control-Allow-Credentials", "Access-Control-Expose-Headers", "Access-Control-Max-Age", "Vary",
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
