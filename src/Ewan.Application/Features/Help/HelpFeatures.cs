using System.Globalization;
using System.Text;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Content;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Help;

/// <summary>Client/provider about|terms|policy: <c>orderBy('ordering')-&gt;get()</c> of one content kind.</summary>
public sealed record OrderedContent(ContentKind Kind) : IRequest<IReadOnlyList<ContentView>>;

/// <summary>Client/provider <c>getContact</c>: the contact settings as <c>(string) setting($key)</c>.</summary>
public sealed record ContactInfo(string RequestRoot) : IRequest<IReadOnlyDictionary<string, string>>;

/// <summary>Client <c>getReturnPolicy</c>: <c>return_policy_ar|en</c> by request locale, else "".</summary>
public sealed record ReturnPolicy(string Locale) : IRequest<string>;

/// <summary>
/// Client/provider <c>contact</c>: ContactRequest (client requires name and phone), <c>user_id</c> from the token when
/// authenticated, phone normalised (<c>filter_mobile_number</c>) before validation, then <c>Contact::create</c>.
/// </summary>
public sealed record SendContact(bool ClientApp, IValidationData Input, ulong? UserId, string Locale) : IRequest;

public sealed class HelpHandlers(IAppDb db, ISettings settings) :
    IRequestHandler<OrderedContent, IReadOnlyList<ContentView>>,
    IRequestHandler<ContactInfo, IReadOnlyDictionary<string, string>>,
    IRequestHandler<ReturnPolicy, string>,
    IRequestHandler<SendContact>
{
    /// <summary>The <c>getContact</c> keys in response order (social keys are nested by the endpoint).</summary>
    public static readonly string[] ContactKeys =
    [
        "lat", "lng", "description_location", "phone", "email", "whatsapp", "ios_link", "android_link",
        "facebook", "twitter", "instagram", "youtube", "pinterest", "snapchat", "tik_tok",
    ];

    public static IReadOnlyList<KeyValuePair<string, string>> ContactRules(bool clientApp)
    {
        var required = clientApp ? "required" : "nullable";
        return
        [
            new("full_name", $"{required}|string|between:2,250"),
            new("phone_code", "nullable|exists:countries,phone_code"),
            // Q-01: Laravel's 10–23 refused 9-digit Saudi numbers (QC F104). A contact phone is not an account phone and no
            // app sends phone_code with it, so the bound is the 8–23 the rest of the API uses.
            new("phone", $"{required}|numeric|{PhoneDigits.AnyCountry}"),
            new("email", "nullable|email"),
            new("title", "nullable|string|between:2,250"),
            new("content", "required|string|between:2,10000"),
            new("user_id", "nullable|exists:users,id"),
        ];
    }

    public async ValueTask<IReadOnlyList<ContentView>> Handle(OrderedContent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var blocks = await db.ContentBlocks.AsNoTracking().Include(b => b.Translations).Where(b => b.Type == request.Kind.Type)
            .OrderBy(b => b.Ordering).ThenBy(b => b.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return blocks.Select(x => ContentView.From(x)).ToList();
    }

    public async ValueTask<IReadOnlyDictionary<string, string>> Handle(ContactInfo request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in ContactKeys)
        {
            values[key] = PhpInput.Text(await settings.GetAsync(key, request.RequestRoot, cancellationToken).ConfigureAwait(false));
        }

        return values;
    }

    public async ValueTask<string> Handle(ReturnPolicy request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var value = await settings.GetAsync(request.Locale == "ar" ? "return_policy_ar" : "return_policy_en", "", cancellationToken).ConfigureAwait(false);
        return PhpInput.Text(value);
    }

    public async ValueTask<Unit> Handle(SendContact request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overrides = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (request.UserId is { } userId)
        {
            overrides["user_id"] = (long)userId;
        }

        if (request.Input.Value("phone") is { } phone && PhpInput.Truthy(phone))
        {
            overrides["phone"] = FilterMobileNumber(PhpInput.Text(phone));
        }

        var input = new ValidationOverrides(request.Input, overrides);
        await LaravelValidator.ValidateAsync(input, ContactRules(request.ClientApp), request.Locale, cancellationToken,
            exists: async (attribute, value, parameters, ct) => attribute == "phone_code"
                ? await db.Countries.AnyAsync(c => c.PhoneCode == PhpInput.Text(value), ct).ConfigureAwait(false)
                : long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id)
                  && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == id, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        db.Contacts.Add(new Contact
        {
            FullName = Optional(input, "full_name"),
            PhoneCode = Optional(input, "phone_code"),
            Phone = Optional(input, "phone"),
            Email = Optional(input, "email"),
            Title = Optional(input, "title"),
            Message = PhpInput.Text(input.Value("content")),
            UserId = input.Value("user_id") is { } user ? long.Parse(PhpInput.Text(user).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : null,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary><c>filter_mobile_number</c>: Arabic-Indic and Persian digits to ASCII, then one leading <c>0</c> dropped.</summary>
    public static string FilterMobileNumber(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var ascii = new StringBuilder(phone.Length);
        foreach (var c in phone)
        {
            ascii.Append(c switch
            {
                >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
                >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
                _ => c,
            });
        }

        var text = ascii.ToString();
        return text.StartsWith('0') ? text[1..] : text;
    }

    private static string? Optional(ValidationOverrides input, string key) => input.Value(key) is { } value ? PhpInput.Text(value) : null;

}

/// <summary>Request data with some keys replaced (<c>$this-&gt;getInputSource()-&gt;replace($data)</c> in a FormRequest).</summary>
public sealed class ValidationOverrides(IValidationData inner, IReadOnlyDictionary<string, object?> overrides) : IValidationData
{
    public bool Has(string path) => overrides.ContainsKey(path) || inner.Has(path);

    public object? Value(string path) => overrides.TryGetValue(path, out var value) ? value : inner.Value(path);

    public IReadOnlyList<string> Expand(string pattern) => inner.Expand(pattern);
}
