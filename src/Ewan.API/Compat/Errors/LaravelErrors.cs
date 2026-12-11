using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.Application.Localization;
using Ewan.Application.Validation;

namespace Ewan.API.Compat.Errors;

/// <summary>
/// The error responses of Ewan's <c>app/Exceptions/Handler.php</c> + Laravel 8 defaults in production (design D9,
/// analysis 06 §3), always as JSON — every consumer sends <c>Accept: application/json</c>; the HTML/redirect variants
/// Laravel gives other requests are not reproduced (D9 "no HTML"). Q-03 (QC F503): the handler's four messages were
/// Arabic literals in every language; they are translated (<c>api.errors.*</c>, the Arabic text unchanged) in the
/// request's <see cref="Locale"/>.
/// </summary>
public static class LaravelErrors
{
    public const string ValidationMessage = "The given data was invalid.";

    /// <summary>An <c>HttpException</c> with <paramref name="status"/>: 404 and 403 keep theirs; any other becomes 403 "page not found".</summary>
    public static PhpJsonResult ForStatus(int status, string locale) => status switch
    {
        StatusCodes.Status404NotFound => Fail("api.errors.page_not_found", locale, StatusCodes.Status404NotFound),
        StatusCodes.Status403Forbidden => Fail("api.errors.forbidden", locale, StatusCodes.Status403Forbidden),
        _ => Fail("api.errors.page_not_found", locale, StatusCodes.Status403Forbidden),
    };

    public static PhpJsonResult ModelNotFound(string locale) => Fail("api.errors.model_not_found", locale, StatusCodes.Status404NotFound);

    public static PhpJsonResult Unauthenticated(string locale) => Fail("api.errors.unauthenticated", locale, StatusCodes.Status401Unauthorized);

    /// <summary>
    /// The request's language as Ewan's <c>setLocale</c> middleware reads it (<c>Accept-Language</c>, default Arabic) —
    /// also for errors raised before that middleware or outside the API route groups.
    /// </summary>
    public static string Locale(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // PHP-FPM receives repeated header lines merged by nginx with ", ".
        return RequestLocale.FromAcceptLanguage(string.Join(", ", context.Request.Headers.AcceptLanguage.ToArray()));
    }

    /// <summary>Laravel's default <c>ValidationException</c> JSON: English literal message, ordered per-field lists.</summary>
    public static PhpJsonResult Validation(IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var bag = new PhpMap();
        foreach (var (field, messages) in errors)
        {
            bag.Set(field, Php.List(messages));
        }

        return new PhpJsonResult(Php.Obj(("message", ValidationMessage), ("errors", bag)), StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>
    /// E-01 (E2E-02): an upload the image pipeline cannot read — a 422 on its field (default <c>image</c>) with Laravel's
    /// localized <c>validation.image</c> text.
    /// </summary>
    public static PhpJsonResult UnreadableImage(string? field, string locale)
    {
        var attribute = field ?? "image";
        var messages = new LaravelValidationMessages(new ValidationScope(locale, _ => null, new Dictionary<string, string>()));
        return Validation([new(attribute, [messages.Format(attribute, "Image", [])])]);
    }

    /// <summary>Unhandled exception with <c>APP_DEBUG=false</c>.</summary>
    public static PhpJsonResult ServerError() => new(Php.Obj(("message", "Server Error")), StatusCodes.Status500InternalServerError);

    /// <summary>Invalid <c>_method</c>: Symfony's SuspiciousOperationException, converted by Laravel's default handler (recorded).</summary>
    public static PhpJsonResult BadHostname() => new(Php.Obj(("message", "Bad hostname provided.")), StatusCodes.Status404NotFound);

    private static PhpJsonResult Fail(string key, string locale, int status) =>
        new(Php.Obj(("status", "fail"), ("message", LaravelTranslator.Default.Get(key, locale)), ("data", null)), status);
}
