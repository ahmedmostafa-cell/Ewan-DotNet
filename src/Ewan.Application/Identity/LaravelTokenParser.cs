namespace Ewan.Application.Identity;

/// <summary>
/// tymon's parser chain (design D10): <c>Authorization</c> header, then <c>?token=</c>, then input <c>token</c>; the
/// first PHP-truthy result wins. The header rule is tymon's: text after the LAST case-insensitive <c>bearer</c>, cut at
/// the first comma, trimmed. Verified against Laravel (tools/compat/identity-parity-probe.php).
/// </summary>
public static class LaravelTokenParser
{
    private const string Prefix = "bearer";

    /// <param name="authorization">The Authorization header (null when absent).</param>
    /// <param name="query">The query-string value of <c>token</c> (Laravel <c>$request-&gt;query('token')</c>).</param>
    /// <param name="input">The input value of <c>token</c> (Laravel <c>$request-&gt;input('token')</c>, transformed).</param>
    public static string? Parse(string? authorization, object? query, object? input)
    {
        foreach (var candidate in new[] { FromHeader(authorization), query, input })
        {
            switch (candidate)
            {
                case null or "" or "0":
                    continue;
                case string token:
                    return token;
                default:
                    // An array token reaches lcobucci as a non-string: Laravel fails with a TypeError (500).
                    throw new InvalidOperationException("token must be a string");
            }
        }

        return null;
    }

    private static string? FromHeader(string? header)
    {
        if (header is null)
        {
            return null;
        }

        var position = header.LastIndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
        if (position < 0)
        {
            return null;
        }

        var rest = header[(position + Prefix.Length)..];
        var comma = rest.IndexOf(',', StringComparison.Ordinal);
        return (comma >= 0 ? rest[..comma] : rest).Trim(' ', '\t', '\n', '\r', '\0', '\v');
    }
}
