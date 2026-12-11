using Ewan.Application.Errors;

namespace Ewan.API.Compat.Errors;

/// <summary>
/// <c>Handler::render</c> (design D9): maps the Application's Laravel-equivalent exceptions to their responses; any
/// other exception is logged and becomes <c>500 {"message":"Server Error"}</c>. Responses endpoints return
/// themselves — whatever their status — pass through untouched. E-01 (E2E-03): a cancellation caused by the client
/// leaving ends quietly (499, Debug log) instead of a logged 500.
/// </summary>
public sealed partial class LaravelExceptionMiddleware(RequestDelegate next, ILogger<LaravelExceptionMiddleware> logger)
{
    /// <summary>nginx's "client closed request": nobody reads it, but access logs and metrics see a non-error status.</summary>
    public const int StatusClientClosedRequest = 499;

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            LogAborted(logger, context.Request.Method, context.Request.Path);
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusClientClosedRequest;
            }
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            var result = exception switch
            {
                LaravelValidationException validation => LaravelErrors.Validation(validation.Errors),
                ModelNotFoundException => LaravelErrors.ModelNotFound(LaravelErrors.Locale(context)),
                UnauthenticatedException => LaravelErrors.Unauthenticated(LaravelErrors.Locale(context)),
                HttpStatusException http => LaravelErrors.ForStatus(http.StatusCode, LaravelErrors.Locale(context)),
                UnreadableImageException image => LaravelErrors.UnreadableImage(image.Field, LaravelErrors.Locale(context)),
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

    [LoggerMessage(Level = LogLevel.Debug, Message = "Request aborted by the client: {Method} {Path}")]
    private static partial void LogAborted(ILogger logger, string method, PathString path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Method} {Path}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path);
}
