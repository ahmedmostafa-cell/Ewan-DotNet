using System.Globalization;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Auth;

/// <summary>
/// The auth FormRequests' <c>getValidatorInstance()</c> input rewrites (normalised phones, the phone code computed from
/// <c>country_id</c>), applied before the rules run as Laravel does.
/// </summary>
public static class ClientAuthInput
{
    private static readonly Dictionary<char, char> ArabicDigits = "۰۱۲۳۴۵۶۷۸۹".Select((c, i) => (c, i)).Concat("٠١٢٣٤٥٦٧٨٩".Select((c, i) => (c, i)))
        .ToDictionary(p => p.c, p => (char)('0' + p.i));

    /// <summary><c>filter_mobile_number</c>: Arabic/Persian digits → ASCII, then one leading 0 dropped.</summary>
    public static string FilterMobile(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var converted = new string(phone.Select(c => ArabicDigits.GetValueOrDefault(c, c)).ToArray());
        return converted.StartsWith('0') ? converted[1..] : converted;
    }

    /// <summary><c>isset($data[$key]) &amp;&amp; $data[$key]</c> → <see cref="FilterMobile"/> (PHP truthiness: "0" is skipped).</summary>
    public static void NormalisePhone(Dictionary<string, object?> overlay, IValidationData input, string key)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(input);
        if (input.Value(key) is { } value && PhpInput.Truthy(value))
        {
            overlay[key] = FilterMobile(PhpInput.Text(value));
        }
    }

    /// <summary><c>Country::find($data['country_id'])-&gt;phone_code</c>, else null (also when country_id is absent).</summary>
    public static async Task<string?> PhoneCodeAsync(IAppDb db, IValidationData input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(input);
        return CountryId(input.Value("country_id")) is { } id
            ? await db.Countries.Where(c => c.Id == id).Select(c => c.PhoneCode).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>A key as an integer id (MySQL compares <c>'1'</c> = 1); null when it cannot match a row.</summary>
    public static long? CountryId(object? value) =>
        value is not null && long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>
    /// MySQL <c>varchar = ?</c> as PDO binds the input: a string compares as a string; a JSON number compares numerically
    /// (the column is cast), so <c>1111</c> matches <c>'1111'</c>.
    /// </summary>
    public static bool SqlEquals(string? stored, object? given) => stored is not null && given switch
    {
        null => false,
        string text => string.Equals(stored, text, StringComparison.OrdinalIgnoreCase),
        _ => LaravelValidator.IsNumeric(stored) && LaravelValidator.IsNumeric(given)
             && double.Parse(stored.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) == double.Parse(PhpInput.Text(given), NumberStyles.Float, CultureInfo.InvariantCulture),
    };

    /// <summary>PHP 8 <c>$stored == $request-&gt;code</c> (the code is required, so a string): never equal to a null column;
    /// numerically when both are numeric, else byte-equal.</summary>
    public static bool LooseEquals(string? stored, string given)
    {
        ArgumentNullException.ThrowIfNull(given);
        if (stored is null)
        {
            return false;
        }

        return LaravelValidator.IsNumeric(stored) && LaravelValidator.IsNumeric(given)
            ? double.Parse(stored.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) == double.Parse(given.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture)
            : stored == given;
    }
}

/// <summary>Request data with the FormRequest's <c>replace()</c>d top-level keys laid over it.</summary>
public sealed class OverlayValidationData(IValidationData inner, IReadOnlyDictionary<string, object?> overlay) : IValidationData
{
    public bool Has(string path) => overlay.ContainsKey(path) || inner.Has(path);

    public object? Value(string path) => overlay.TryGetValue(path, out var value) ? value : inner.Value(path);

    public IReadOnlyList<string> Expand(string pattern) => inner.Expand(pattern);
}
