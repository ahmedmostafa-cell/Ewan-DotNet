using System.Diagnostics.CodeAnalysis;
using Ewan.Application.Errors;

namespace Ewan.Application.Authorization;

/// <summary>What the gate needs to know about the caller (from the new schema).</summary>
public sealed record StaffFacts(string AccountType, bool IsActive, bool IsBanned, string? RoleSlug, IReadOnlySet<string> Keys);

public interface IStaffDirectory
{
    /// <summary>The caller's staff facts, or null when the id is unknown.</summary>
    Task<StaffFacts?> FindAsync(ulong userId, CancellationToken cancellationToken);
}

/// <summary>
/// R-03 FR-002 — Laravel's permission rules (web <c>AdminMiddleware</c> + <c>User::hasPermissions</c>), applied to the API:
/// keys are <c>{resource}.{action}</c>; superadmin bypasses; <c>index</c> is also allowed by <c>update</c> or
/// <c>destroy</c>, and <c>show</c> by <c>index</c>. Only active, unbanned staff reach the dashboard; logout takes any valid
/// token (Q-05, QC F305).
/// </summary>
public static class PermissionRules
{
    public const string SuperAdmin = "superadmin";
    public const string StaffAccount = "staff";

    public static bool Allows(StaffFacts? caller, DashboardRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.Access is DashboardAccess.Anonymous or DashboardAccess.Authenticated)
        {
            return true;
        }

        if (!IsActiveStaff(caller))
        {
            return false;
        }

        return route.Access == DashboardAccess.Staff || caller.RoleSlug == SuperAdmin || Grants(caller.Keys, route.Key!);
    }

    /// <summary>An active, unbanned staff account: the only callers the dashboard serves beyond logout.</summary>
    public static bool IsActiveStaff([NotNullWhen(true)] StaffFacts? caller) => caller is { AccountType: StaffAccount, IsActive: true, IsBanned: false };

    public static bool Grants(IReadOnlySet<string> keys, string required)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(required);
        if (keys.Contains(required))
        {
            return true;
        }

        var dot = required.LastIndexOf('.');
        if (dot < 0)
        {
            return false;
        }

        var resource = required[..dot];
        return required[(dot + 1)..] switch
        {
            "index" => keys.Contains(resource + ".update") || keys.Contains(resource + ".destroy"),
            "show" => keys.Contains(resource + ".index"),
            _ => false,
        };
    }
}

/// <summary>Checks one dashboard request: unmapped routes are refused (fail closed); the user is resolved only when needed.</summary>
public sealed class DashboardGate(DashboardPermissionCatalog catalog, IStaffDirectory staff)
{
    /// <param name="requireUserId">Authenticates the caller (throws 401 for a guest) and returns its id.</param>
    public async Task CheckAsync(string method, string? routePattern, Func<CancellationToken, Task<ulong>> requireUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requireUserId);
        var route = routePattern is null ? null : catalog.Find(method, routePattern);
        if (route is null)
        {
            throw new HttpStatusException(403);
        }

        if (route.Access == DashboardAccess.Anonymous)
        {
            return;
        }

        var userId = await requireUserId(cancellationToken);
        if (route.Access == DashboardAccess.Authenticated)
        {
            return;
        }

        // Q-05 (QC F305): an account the dashboard does not serve (client, provider, deactivated or banned staff) is told it is
        // signed out (401), which every app turns into a sign-out; staff without the permission keep the 403 page.
        var caller = await staff.FindAsync(userId, cancellationToken);
        if (!PermissionRules.IsActiveStaff(caller))
        {
            throw new UnauthenticatedException();
        }

        if (!PermissionRules.Allows(caller, route))
        {
            throw new HttpStatusException(403);
        }
    }
}
