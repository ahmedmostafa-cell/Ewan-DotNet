using Microsoft.AspNetCore.Http.Features;

namespace Ewan.API.Compat.Input;

/// <summary>
/// Production nginx (<c>client_max_body_size 25M</c> in Laravel's image) rejects larger bodies before PHP runs with
/// this exact 413 page (golden <c>S-006/request-limits/body-over-limit</c>). Declared once; the Kestrel limit is the
/// backstop for bodies sent without Content-Length.
/// </summary>
public static class RequestSizeLimit
{
    public const long MaxBodyBytes = 25L * 1024 * 1024;

    public const string NginxPage =
        "<html>\r\n<head><title>413 Request Entity Too Large</title></head>\r\n<body>\r\n" +
        "<center><h1>413 Request Entity Too Large</h1></center>\r\n<hr><center>nginx/1.30.8</center>\r\n</body>\r\n</html>\r\n";

    public static Task WriteTooLargeAsync(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        response.ContentType = "text/html";
        return response.WriteAsync(NginxPage);
    }
}

/// <summary>First in the pipeline: the nginx limit, by declared length or while reading (design D8).</summary>
public sealed class RequestSizeLimitMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.ContentLength > RequestSizeLimit.MaxBodyBytes)
        {
            await RequestSizeLimit.WriteTooLargeAsync(context.Response).ConfigureAwait(false);
            return;
        }

        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = RequestSizeLimit.MaxBodyBytes;
        }

        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge && !context.Response.HasStarted)
        {
            await RequestSizeLimit.WriteTooLargeAsync(context.Response).ConfigureAwait(false);
        }
    }
}
