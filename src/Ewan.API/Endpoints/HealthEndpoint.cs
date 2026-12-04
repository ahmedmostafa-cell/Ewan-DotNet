namespace Ewan.API.Endpoints;

/// <summary>
/// <c>GET /health</c> — reproduces Laravel production's nginx response byte-for-byte:
/// <c>return 200 "ok"; add_header Content-Type text/plain;</c> (Ewan-Laravel origin/release docker/nginx.conf.template).
/// </summary>
public static class HealthEndpoint
{
    public const string Path = "/health";

    public static IEndpointRouteBuilder MapHealth(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet(Path, WriteAsync);
        return endpoints;
    }

    internal static Task WriteAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/plain";
        return context.Response.WriteAsync("ok", context.RequestAborted);
    }
}
