using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;

namespace Ewan.API.Compat.Errors;

/// <summary>
/// The error responses of Ewan's <c>app/Exceptions/Handler.php</c> + Laravel 8 defaults in production (design D9,
/// analysis 06 §3), always as JSON — every consumer sends <c>Accept: application/json</c>; the HTML/redirect variants
/// Laravel gives other requests are not reproduced (D9 "no HTML").
/// </summary>
public static class LaravelErrors
{
    public const string PageNotFoundMessage = "الصفحة غير موجودة";
    public const string ForbiddenMessage = "ليس لديك صلاحيات الدخول";
    public const string ModelNotFoundMessage = "لم يتم العثور علي بيانات";
    public const string UnauthenticatedMessage = "قم بتسجيل الدخول أولا";
    public const string ValidationMessage = "The given data was invalid.";

    /// <summary>An <c>HttpException</c> with <paramref name="status"/>: 404 and 403 keep theirs; any other becomes 403 "page not found".</summary>
    public static PhpJsonResult ForStatus(int status) => status switch
    {
        StatusCodes.Status404NotFound => Fail(PageNotFoundMessage, StatusCodes.Status404NotFound),
        StatusCodes.Status403Forbidden => Fail(ForbiddenMessage, StatusCodes.Status403Forbidden),
        _ => Fail(PageNotFoundMessage, StatusCodes.Status403Forbidden),
    };

    public static PhpJsonResult ModelNotFound() => Fail(ModelNotFoundMessage, StatusCodes.Status404NotFound);

    public static PhpJsonResult Unauthenticated() => Fail(UnauthenticatedMessage, StatusCodes.Status401Unauthorized);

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

    /// <summary>Unhandled exception with <c>APP_DEBUG=false</c>.</summary>
    public static PhpJsonResult ServerError() => new(Php.Obj(("message", "Server Error")), StatusCodes.Status500InternalServerError);

    /// <summary>Invalid <c>_method</c>: Symfony's SuspiciousOperationException, converted by Laravel's default handler (recorded).</summary>
    public static PhpJsonResult BadHostname() => new(Php.Obj(("message", "Bad hostname provided.")), StatusCodes.Status404NotFound);

    private static PhpJsonResult Fail(string message, int status) =>
        new(Php.Obj(("status", "fail"), ("message", message), ("data", null)), status);
}
