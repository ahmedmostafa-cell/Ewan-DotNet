using Ewan.Application.Errors;

namespace Ewan.API.Compat.Errors;

/// <summary>
/// <c>Handler::render</c> (design D9): maps the Application's Laravel-equivalent exceptions to their responses; any
/// other exception is logged and becomes <c>500 {"message":"Server Error"}</c>. Responses endpoints return
/// themselves — whatever their status — pass through untouched.
/// </summary>
public sealed partial class LaravelExceptionMiddleware(RequestDelegate next, ILogger<LaravelExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            var result = exception switch
            {
                LaravelValidationException validation => LaravelErrors.Validation(validation.Errors),
                ModelNotFoundException => LaravelErrors.ModelNotFound(LaravelErrors.Locale(context)),
                UnauthenticatedException => LaravelErrors.Unauthenticated(LaravelErrors.Locale(context)),
                HttpStatusException http => LaravelErrors.ForStatus(http.StatusCode, LaravelErrors.Locale(context)),
                _ => null,
            };
            if (result is null)
            {
                LogUnhandled(logger, exception, context.Request.Method, context.Request.Path);
                result = LaravelErrors.ServerError();
            }

            context.Response.Clear();
            await result.ExecuteAsync(context).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Method} {Path}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path);
}
