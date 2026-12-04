using System.Text;

namespace Ewan.API.Compat.Output;

/// <summary>Laravel <c>response()-&gt;json($data, $status)</c>: <c>Content-Type: application/json</c>, PHP-encoded body (none for HEAD).</summary>
public sealed class PhpJsonResult(object? body, int statusCode = StatusCodes.Status200OK) : IResult
{
    public object? Body { get; } = body;

    public int StatusCode { get; } = statusCode;

    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        httpContext.Response.StatusCode = StatusCode;
        httpContext.Response.ContentType = "application/json";
        // Symfony's Response::prepare() sends no body for HEAD.
        return HttpMethods.IsHead(httpContext.Request.Method)
            ? Task.CompletedTask
            : httpContext.Response.WriteAsync(PhpJson.Serialize(Body), Encoding.UTF8);
    }
}
