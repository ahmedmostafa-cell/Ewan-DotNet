using Ewan.API.Compat.Errors;
using Ewan.Application.Localization;

namespace Ewan.API.Compat.Http;

/// <summary>Ewan's <c>setLocale</c> middleware (on every API route group): the request's <see cref="RequestLocale"/>.</summary>
public sealed class LaravelLocaleMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, RequestLocale locale)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(locale);
        locale.Value = LaravelErrors.Locale(context);
        return next(context);
    }
}
