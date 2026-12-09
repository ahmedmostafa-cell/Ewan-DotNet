using Ewan.API.Compat.Errors;

namespace Ewan.API.Endpoints.Web;

/// <summary>
/// S-054: Laravel's <c>routes/web.php</c>. <c>GET /test</c> is kept as Laravel answers it. The rest belonged to the retired
/// Blade admin and no app calls them: in Laravel they redirect into missing views (500), every POST fails its CSRF check
/// (419) and <c>broadcasting/auth</c> answers an empty 200 for a <c>null</c> driver. They are retired with Laravel's own
/// "page not found" answer (decision 2).
/// </summary>
public static class WebEndpoints
{
    /// <summary>Laravel's web routes other than <c>/test</c>, with Laravel's verbs (HEAD is served with GET).</summary>
    internal static readonly (string Method, string Path)[] Retired =
    [
        ("GET", "/"),
        ("GET", "/dashboard/login"),
        ("POST", "/dashboard/login"),
        ("GET", "/activate/{confirmationCode}"),
        ("POST", "/setPassword"),
        ("GET", "/password/reset"),
        ("POST", "/password/email"),
        ("GET", "/password/reset/{token}"),
        ("POST", "/password/reset"),
        ("POST", "/logout"),
        ("GET", "/broadcasting/auth"),
        ("POST", "/broadcasting/auth"),
    ];

    public static IEndpointRouteBuilder MapWebRoutes(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);

        // Laravel: Route::get('test', fn () => 'true') — a plain HTML response.
        routes.MapGet("/test", WriteTrueAsync);
        foreach (var (method, path) in Retired)
        {
            routes.MapMethods(path, [method], (HttpContext http) => LaravelErrors.ForStatus(StatusCodes.Status404NotFound, LaravelErrors.Locale(http)));
        }

        return routes;
    }

    /// <summary>Written directly: <c>Results.Content</c> would lower-case Laravel's <c>charset=UTF-8</c>.</summary>
    private static Task WriteTrueAsync(HttpContext context)
    {
        context.Response.ContentType = "text/html; charset=UTF-8";
        return context.Response.WriteAsync("true", context.RequestAborted);
    }
}
