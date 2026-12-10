using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ewan.Application.Authorization;

/// <summary>Who may call a dashboard route (R-03 FR-001).</summary>
public enum DashboardAccess
{
    /// <summary>No token needed (login).</summary>
    Anonymous,

    /// <summary>Any valid token, whatever the account or its standing (logout: Q-05, QC F305).</summary>
    Authenticated,

    /// <summary>Any active staff member (session, profile, notifications, own permissions, side bar, statistics).</summary>
    Staff,

    /// <summary>Staff whose role grants <see cref="DashboardRoute.Key"/>.</summary>
    Permission,
}

public sealed record DashboardRoute(string Method, string Uri, DashboardAccess Access, string? Key);

/// <summary>
/// The dashboard permission catalog: one entry per Laravel dashboard route (method + URI template), generated from the
/// route manifest by <c>docs/dotnet-migration/tools/permission_catalog.py</c> and embedded in this assembly.
/// </summary>
public sealed class DashboardPermissionCatalog
{
    private const string ResourceName = "Ewan.Application.Authorization.dashboard-permissions.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private readonly Dictionary<string, DashboardRoute> _byRoute;

    private DashboardPermissionCatalog(IReadOnlyList<DashboardRoute> routes)
    {
        Routes = routes;
        Keys = routes.Where(r => r.Key is not null).Select(r => r.Key!).ToHashSet(StringComparer.Ordinal);
        _byRoute = routes.ToDictionary(r => Lookup(r.Method, r.Uri), StringComparer.Ordinal);
    }

    public static DashboardPermissionCatalog Default { get; } = Load();

    public IReadOnlyList<DashboardRoute> Routes { get; }

    /// <summary>Every permission key a route checks.</summary>
    public IReadOnlySet<string> Keys { get; }

    /// <summary>The entry for a request method (HEAD is served by GET) and a route template; null when not a catalogued route.</summary>
    public DashboardRoute? Find(string method, string uri)
    {
        ArgumentNullException.ThrowIfNull(method);
        return _byRoute.GetValueOrDefault(Lookup(method == "HEAD" ? "GET" : method, uri));
    }

    internal static DashboardPermissionCatalog Parse(string json)
    {
        var routes = JsonSerializer.Deserialize<List<DashboardRoute>>(json, Json) ?? throw new InvalidOperationException("The dashboard permission catalog is empty.");
        var invalid = routes.FirstOrDefault(r => (r.Access == DashboardAccess.Permission) != (r.Key is not null));
        return invalid is null
            ? new DashboardPermissionCatalog(routes)
            : throw new InvalidOperationException($"Catalog entry {invalid.Method} {invalid.Uri}: a key is required exactly for permission routes.");
    }

    private static DashboardPermissionCatalog Load()
    {
        using var stream = typeof(DashboardPermissionCatalog).Assembly.GetManifestResourceStream(ResourceName)!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private static string Lookup(string method, string uri) => method + " " + uri;
}
