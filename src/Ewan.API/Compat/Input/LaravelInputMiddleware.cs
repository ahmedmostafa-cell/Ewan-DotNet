namespace Ewan.API.Compat.Input;

/// <summary>
/// Runs before routing (design D8): builds <see cref="LaravelInput"/> the way Laravel's request + global
/// middleware would, applies the method override so routing sees the effective verb, and stores the input for
/// endpoints (<see cref="HttpContextInputExtensions.LaravelInput"/>).
/// </summary>
public sealed class LaravelInputMiddleware(RequestDelegate next)
{
    public const string OriginalMethodItem = "Ewan.Compat.OriginalMethod";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.Request;
        var query = LaravelInputTransforms.Apply(RequestInputReader.Query(request.QueryString.Value));
        var (rawBody, files) = await RequestInputReader.BodyAndFilesAsync(request, RequestInputReader.ProductionLimits, context.RequestAborted).ConfigureAwait(false);
        var body = LaravelInputTransforms.Apply(rawBody);

        var effective = MethodOverride.Resolve(request.Method, request.Headers["X-HTTP-METHOD-OVERRIDE"].ToString(), body, query);
        if (effective is null)
        {
            // Symfony throws SuspiciousOperationException; Laravel's default handler renders it (recorded, S-008).
            await Errors.LaravelErrors.BadHostname().ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        context.Items[OriginalMethodItem] = request.Method;
        request.Method = effective;
        context.Features.Set(new LaravelInput(Union(body, query), query, files));
        await next(context).ConfigureAwait(false);
    }

    /// <summary>PHP <c>$body + $query</c>: body entries first, then query keys the body lacks.</summary>
    internal static PhpMap Union(PhpMap body, PhpMap query)
    {
        var all = new PhpMap();
        foreach (var (key, value) in body.Entries)
        {
            all.Set(key, value);
        }

        foreach (var (key, value) in query.Entries)
        {
            if (!all.TryGet(key, out _))
            {
                all.Set(key, value);
            }
        }

        return all;
    }
}

public static class HttpContextInputExtensions
{
    /// <summary>The request's Laravel-equivalent input (set by <see cref="LaravelInputMiddleware"/>).</summary>
    public static LaravelInput LaravelInput(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Features.Get<LaravelInput>() ?? throw new InvalidOperationException("LaravelInputMiddleware did not run for this request.");
    }
}
