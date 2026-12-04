namespace Ewan.API.Compat.Http;

/// <summary>
/// fruitcake/laravel-cors 2.2 + asm89/stack-cors 2.3 with Ewan's <c>config/cors.php</c> (paths <c>api/*</c>, every
/// origin/method/header, max-age 0, no credentials) — design rule R04, headers recorded from Laravel.
/// </summary>
public static class LaravelCors
{
    public const string AllowOrigin = "Access-Control-Allow-Origin";
    public const string RequestMethod = "Access-Control-Request-Method";
    public const string RequestHeaders = "Access-Control-Request-Headers";

    /// <summary><c>$request-&gt;is('api/*')</c>: the decoded path, trimmed of slashes, starts with <c>api/</c> (case-sensitive).</summary>
    public static bool Applies(PathString path) => (path.Value ?? "").Trim('/').StartsWith("api/", StringComparison.Ordinal);

    /// <summary>Asm89 <c>varyHeader</c>: appends <paramref name="header"/> to <c>Vary</c> unless already listed.</summary>
    public static void Vary(HttpResponse response, string header)
    {
        ArgumentNullException.ThrowIfNull(response);
        var existing = response.Headers.Vary.ToString();
        var listed = existing.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!listed.Contains(header, StringComparer.Ordinal))
        {
            response.Headers.Vary = existing.Length == 0 ? header : existing + ", " + header;
        }
    }
}

/// <summary>
/// Outer half (runs before input parsing, so error responses get it too): every <c>api/*</c> response carries
/// <c>Access-Control-Allow-Origin: *</c>; an effective <c>OPTIONS</c> request also varies on the request method.
/// </summary>
public sealed class LaravelCorsMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (LaravelCors.Applies(context.Request.Path))
        {
            context.Response.OnStarting(() =>
            {
                if (!context.Response.Headers.ContainsKey(LaravelCors.AllowOrigin))
                {
                    context.Response.Headers[LaravelCors.AllowOrigin] = "*";
                }

                if (HttpMethods.IsOptions(context.Request.Method))
                {
                    LaravelCors.Vary(context.Response, LaravelCors.RequestMethod);
                }

                return Task.CompletedTask;
            });
        }

        return next(context);
    }
}

/// <summary>Inner half (after the method override): a preflight is answered 204 before routing, as fruitcake does.</summary>
public sealed class LaravelPreflightMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.Request;
        if (!LaravelCors.Applies(request.Path) || !HttpMethods.IsOptions(request.Method)
            || !request.Headers.TryGetValue(LaravelCors.RequestMethod, out var requestedMethod))
        {
            return next(context);
        }

        var response = context.Response;
        response.StatusCode = StatusCodes.Status204NoContent;
        response.Headers[LaravelCors.AllowOrigin] = "*";
        response.Headers.AccessControlAllowMethods = requestedMethod.ToString().ToUpperInvariant();
        LaravelCors.Vary(response, LaravelCors.RequestMethod);
        response.Headers.AccessControlAllowHeaders = request.Headers[LaravelCors.RequestHeaders].ToString();
        LaravelCors.Vary(response, LaravelCors.RequestHeaders);
        response.Headers.AccessControlMaxAge = "0";
        response.ContentType = "text/html; charset=UTF-8"; // PHP's default_mimetype on the empty Symfony response
        return Task.CompletedTask;
    }
}
