using System.Globalization;
using Ewan.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Auth;

/// <summary>
/// Q-01 (rev 4 §2; QC F104, F200, F212): the phone-length rules of the routes Laravel held to 10–23 digits, which refused
/// every 9-digit Saudi number. Where the route knows the country it uses the rule its sign-up uses for the same phone;
/// otherwise the 8–23 bound the rest of the API uses.
/// </summary>
public static class PhoneDigits
{
    /// <summary>The bound the client auth routes use when no country applies.</summary>
    public const string AnyCountry = "digits_between:8,23";

    /// <summary>
    /// Client sign-up's rule object for an account phone, <c>phone_number_by_country:&lt;code&gt;</c>. A code that is not
    /// all digits names no country and takes the rule's default branch (it is never spliced into the rule string).
    /// </summary>
    public static string ByCountry(string? phoneCode) =>
        "phone_number_by_country:" + (phoneCode is not null && phoneCode.All(char.IsAsciiDigit) ? phoneCode : "");

    /// <summary>
    /// Provider sign-up's <c>digits:&lt;phone_number_limit&gt;</c> for the country with this phone code;
    /// <see cref="AnyCountry"/> when no country has the code or the country has no limit.
    /// </summary>
    public static async Task<string> ByCountryLimitAsync(IAppDb db, string? phoneCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var limit = await db.Countries.Where(c => c.PhoneCode == phoneCode).OrderBy(c => c.Id).Select(c => c.PhoneNumberLimit)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return limit > 0 ? "digits:" + limit.Value.ToString(CultureInfo.InvariantCulture) : AnyCountry;
    }
}
