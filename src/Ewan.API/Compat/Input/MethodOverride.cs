namespace Ewan.API.Compat.Input;

/// <summary>
/// Symfony 5 <c>Request::getMethod()</c> with parameter override enabled (Laravel): only a real POST is overridden;
/// the <c>X-HTTP-METHOD-OVERRIDE</c> header wins, then <c>_method</c> from the body (form or JSON, untransformed),
/// then from the query. Unknown upper-case verbs are accepted; anything else is invalid.
/// </summary>
public static class MethodOverride
{
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "GET", "HEAD", "POST", "PUT", "DELETE", "CONNECT", "OPTIONS", "PATCH", "PURGE", "TRACE",
    };

    /// <summary>
    /// Returns the effective method, or null when the override value is invalid (Symfony throws). Body and query
    /// values are Laravel's transformed input; a present-but-null body value does not fall back to the query.
    /// </summary>
    public static string? Resolve(string realMethod, string? header, PhpMap body, PhpMap query)
    {
        ArgumentException.ThrowIfNullOrEmpty(realMethod);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(query);
        var method = realMethod.ToUpperInvariant();
        if (method != "POST")
        {
            return method;
        }

        object? candidate = header;
        if (string.IsNullOrEmpty(header))
        {
            candidate = body.TryGet("_method", out var fromBody) ? fromBody
                : query.TryGet("_method", out var fromQuery) ? fromQuery
                : "POST";
        }

        if (candidate is not string text)
        {
            return method;
        }

        var upper = text.ToUpperInvariant();
        return Known.Contains(upper) || (upper.Length > 0 && upper.All(c => c is >= 'A' and <= 'Z')) ? upper : null;
    }
}
