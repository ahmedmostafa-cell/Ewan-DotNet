using System.Globalization;
using System.Net;
using Ewan.API.Compat.Auth;
using Ewan.Application.Errors;
using Ewan.Application.Identity;
using Ewan.Application.RateLimiting;

namespace Ewan.API.Compat.Throttle;

/// <summary>
/// Ewan's <c>throttle:api</c> on every API route (design D26). Identity at throttle time: on an <c>auth:api</c> route
/// the authenticated user's id (Authenticate runs first — a 401 never counts); elsewhere the client IP, even with a
/// valid bearer token (the default guard resolves no user there). Over the limit Laravel throws 429, which Ewan's
/// handler renders as 403. <c>X-RateLimit-Limit/Remaining</c> are added to whatever response the route produces.
/// E-01: per-user counting uses <see cref="RateLimitOptions.AuthenticatedPerMinute"/>, per-IP counting Laravel's 60.
/// </summary>
public sealed class LaravelThrottleFilter(LaravelAuth auth, LaravelRateLimiter limiter, LaravelIdentityOptions options, RateLimitOptions limits) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        var perUser = http.GetEndpoint()?.Metadata.GetMetadata<LaravelAuthMetadata>() is not null;
        var by = perUser
            ? (await auth.RequireUserAsync(http.RequestAborted).ConfigureAwait(false)).Id.ToString(CultureInfo.InvariantCulture)
            : ClientIp(http, options.TrustedProxies);
        var maxAttempts = perUser ? limits.AuthenticatedPerMinute : LaravelRateLimiter.MaxAttempts;

        if (!await limiter.AttemptAsync(by, maxAttempts, http.RequestAborted).ConfigureAwait(false))
        {
            throw new HttpStatusException(StatusCodes.Status429TooManyRequests);
        }

        // Laravel adds the headers after the controller, also to rendered error responses; OnStarting runs after
        // LaravelExceptionMiddleware cleared and rewrote the response.
        http.Response.OnStarting(async () =>
        {
            var remaining = await limiter.RemainingAsync(by, maxAttempts, CancellationToken.None).ConfigureAwait(false);
            http.Response.Headers["X-RateLimit-Limit"] = maxAttempts.ToString(CultureInfo.InvariantCulture);
            http.Response.Headers["X-RateLimit-Remaining"] = remaining.ToString(CultureInfo.InvariantCulture);
        });
        return await next(context).ConfigureAwait(false);
    }

    /// <summary><c>$request-&gt;ip()</c>: the connection address (IPv4-mapped shown as IPv4) through Laravel's proxy rules.</summary>
    internal static string? ClientIp(HttpContext http, string? trustedProxies)
    {
        var remote = http.Connection.RemoteIpAddress;
        var address = remote is null ? null : (remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote).ToString();
        return LaravelClientIp.Resolve(address, http.Request.Headers["X-Forwarded-For"].FirstOrDefault(), trustedProxies);
    }
}

public static class LaravelApiRouteExtensions
{
    /// <summary>The Laravel <c>api</c> middleware group (<c>throttle:api</c>) for the routes mapped on the returned group.</summary>
    public static RouteGroupBuilder MapLaravelApi(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        return routes.MapGroup(string.Empty).AddEndpointFilter<LaravelThrottleFilter>();
    }
}
