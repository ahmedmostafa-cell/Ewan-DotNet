using Ewan.API.Compat.Throttle;
using Ewan.Application.Authorization;
using Microsoft.AspNetCore.Routing;

namespace Ewan.API.Compat.Auth;

/// <summary>
/// R-03: every dashboard endpoint is checked against the permission catalog by its route template (Laravel's URI);
/// guests and accounts the dashboard does not serve get Laravel's 401 (Q-05, F305); staff without the permission get Ewan's 403
/// failure body (the Vue admin shows /403).
/// </summary>
public sealed class DashboardAuthorizationFilter(DashboardGate gate, LaravelAuth auth) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        var pattern = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        await gate.CheckAsync(
            http.Request.Method,
            pattern is null ? null : "/" + pattern.TrimStart('/'),
            async ct => checked((ulong)(await auth.RequireUserAsync(ct)).Id),
            http.RequestAborted);
        return await next(context);
    }
}

public static class DashboardRouteExtensions
{
    /// <summary>The group for dashboard endpoints: Laravel's api group plus the permission gate.</summary>
    public static RouteGroupBuilder MapDashboard(this IEndpointRouteBuilder routes) =>
        routes.MapLaravelApi().AddEndpointFilter<DashboardAuthorizationFilter>();
}
