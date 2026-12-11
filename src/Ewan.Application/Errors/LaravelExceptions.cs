namespace Ewan.Application.Errors;

/// <summary><c>findOrFail</c> / <c>firstOrFail</c> / implicit binding miss — rendered 404 "لم يتم العثور علي بيانات" (design D9).</summary>
public sealed class ModelNotFoundException(string message = "No query results for model.") : Exception(message);

/// <summary><c>auth:api</c> failure — rendered 401 "قم بتسجيل الدخول أولا" (design D9).</summary>
public sealed class UnauthenticatedException(string message = "Unauthenticated.") : Exception(message);

/// <summary><c>abort($status)</c> — rendered by Ewan's handler: 404 and 403 bodies, any other status becomes 403 (design D9).</summary>
public sealed class HttpStatusException(int statusCode) : Exception($"HTTP {statusCode}")
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// E-01 (E2E-02): an uploaded image the image pipeline cannot decode or re-encode (Laravel's <c>Image::make</c> threw and
/// answered 500). Rendered as a 422 validation failure on <see cref="Field"/> with the <c>validation.image</c> message.
/// </summary>
public sealed class UnreadableImageException(string? field, Exception innerException)
    : Exception("Image source not readable.", innerException)
{
    /// <summary>The upload's form field as a Laravel dotted path (<c>image</c>, <c>images.0</c>); null when unknown.</summary>
    public string? Field { get; } = field;
}

/// <summary>
/// A FormRequest / <c>$request-&gt;validate()</c> failure — rendered 422
/// <c>{"message":"The given data was invalid.","errors":{...}}</c>; <see cref="Errors"/> keeps Laravel's order.
/// </summary>
public sealed class LaravelValidationException(IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> errors)
    : Exception("The given data was invalid.")
{
    public IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> Errors { get; } = errors ?? throw new ArgumentNullException(nameof(errors));
}
