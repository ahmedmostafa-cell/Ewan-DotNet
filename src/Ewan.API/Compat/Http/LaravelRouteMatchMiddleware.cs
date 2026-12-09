using Ewan.API.Compat.Errors;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Ewan.API.Compat.Http;

/// <summary>
/// Laravel's router outcomes after ASP.NET routing (design D9, rule R03): no route → 404 JSON; literal segments are
/// matched case-sensitively as Symfony's compiled routes are; a known path with the wrong verb → 403 (Ewan's handler),
/// except a plain <c>OPTIONS</c>, which Laravel answers 200 with an <c>Allow</c> list.
/// </summary>
public sealed class LaravelRouteMatchMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endpoint = context.GetEndpoint();
        if (endpoint is null || (endpoint is RouteEndpoint route && !LiteralsMatch(route.RoutePattern, context.Request.Path)))
        {
            await LaravelErrors.ForStatus(StatusCodes.Status404NotFound, LaravelErrors.Locale(context)).ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
        var response = context.Response;
        if (response.StatusCode != StatusCodes.Status405MethodNotAllowed || response.HasStarted)
        {
            return;
        }

        if (HttpMethods.IsOptions(context.Request.Method))
        {
            response.StatusCode = StatusCodes.Status200OK;
            response.Headers.Allow = response.Headers.Allow.ToString().Replace(", ", ",", StringComparison.Ordinal);
            response.ContentType = "text/html; charset=UTF-8";
            return;
        }

        response.Headers.Remove("Allow");
        await LaravelErrors.ForStatus(StatusCodes.Status405MethodNotAllowed, LaravelErrors.Locale(context)).ExecuteAsync(context).ConfigureAwait(false);
    }

    internal static bool LiteralsMatch(RoutePattern pattern, PathString path)
    {
        var segments = (path.Value ?? "").Trim('/').Split('/');
        for (var i = 0; i < pattern.PathSegments.Count && i < segments.Length; i++)
        {
            if (pattern.PathSegments[i].Parts is [RoutePatternLiteralPart literal]
                && !string.Equals(literal.Content, segments[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
