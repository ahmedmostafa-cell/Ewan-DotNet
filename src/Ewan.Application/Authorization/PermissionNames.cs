using System.Text.RegularExpressions;

namespace Ewan.Application.Authorization;

/// <summary>
/// Q-05 (QC F307): the name a permission is saved under must be a key the gate checks (<c>{resource}.{action}</c>, the
/// catalog). The admin's permission form still offers Laravel-era route names (<c>slider/.GET</c>, <c>client/*/.PUT</c>,
/// <c>cashout-requests/*/accept/.POST</c>); they are translated to the key they meant. Anything else resolves to nothing.
/// </summary>
public static partial class PermissionNames
{
    private static readonly Dictionary<string, string> ResourceAliases = new(StringComparer.Ordinal)
    {
        ["cashout_requests"] = "withdrawals",
        ["cashout-requests"] = "withdrawals",
    };

    /// <summary>The catalog key <paramref name="name"/> stands for, or null when it names no dashboard permission.</summary>
    public static string? Resolve(string? name, DashboardPermissionCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var keys = catalog.Keys;
        if (name is null || keys.Contains(name))
        {
            return name;
        }

        var legacy = LegacyName().Match(name);
        if (!legacy.Success)
        {
            return null;
        }

        var resource = ResourceAliases.GetValueOrDefault(legacy.Groups["resource"].Value, legacy.Groups["resource"].Value);
        var member = legacy.Groups["member"].Success;
        string[] actions = (legacy.Groups["method"].Value, member) switch
        {
            ("GET", false) => ["index"],
            ("POST", false) => ["store"],
            ("GET", true) => ["show"],
            ("DELETE", true) => ["destroy"],

            // PUT/PATCH on a member, or a POST member action (accept, settings save): an update, or the store a resource without
            // updates uses for it (settings).
            _ => ["update", "store"],
        };
        return actions.Select(a => resource + "." + a).FirstOrDefault(keys.Contains);
    }

    [GeneratedRegex(@"^(?<resource>[a-z_-]+)/(?<member>\*/(?:[a-z_-]+/)?)?\.(?<method>GET|POST|PUT|PATCH|DELETE)$", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyName();
}
