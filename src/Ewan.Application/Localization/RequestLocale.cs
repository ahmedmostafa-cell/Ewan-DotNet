namespace Ewan.Application.Localization;

/// <summary>
/// The request's application locale, as Ewan's <c>setLocale</c> middleware sets it on every API route group
/// (design D12): the raw <c>Accept-Language</c> header when PHP-truthy, else <c>ar</c>. Scoped per request.
/// </summary>
public sealed class RequestLocale
{
    public string Value { get; set; } = LaravelTranslator.DefaultLocale;

    /// <summary>
    /// <c>$request-&gt;header('Accept-Language') ? $header : 'ar'</c> — empty and <c>"0"</c> are falsy in PHP. Laravel
    /// 500s on a value containing <c>/</c> or <c>\</c>; .NET keeps it (an unknown locale renders English) — D12 safe fix.
    /// </summary>
    public static string FromAcceptLanguage(string? header) =>
        string.IsNullOrEmpty(header) || header == "0" ? LaravelTranslator.DefaultLocale : header;
}
