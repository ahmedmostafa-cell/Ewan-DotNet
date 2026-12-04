using Ewan.Application.Localization;

namespace Ewan.API.Compat.Http;

/// <summary>Ewan's <c>setLocale</c> middleware (on every API route group): the request's <see cref="RequestLocale"/>.</summary>
public sealed class LaravelLocaleMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, RequestLocale locale)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(locale);
        // PHP-FPM receives repeated header lines merged by nginx with ", ".
        locale.Value = RequestLocale.FromAcceptLanguage(string.Join(", ", context.Request.Headers.AcceptLanguage.ToArray()));
        return next(context);
    }
}
