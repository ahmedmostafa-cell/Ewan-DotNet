using System.Globalization;
using System.Security.Cryptography;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Auth;

/// <summary><c>first_step_for_register</c>: the code (a JSON number in <c>dev_message</c>).</summary>
public sealed record RegisterProvider(IValidationData Input, string Locale) : IRequest<long>;

/// <summary><c>edit_number</c>: <c>dev_message</c> is the stored code (string or null).</summary>
public sealed record EditProviderNumber(IValidationData Input, string Locale) : IRequest<string?>;

/// <summary><c>verify</c>: the verified account (the endpoint mints the token).</summary>
public sealed record VerifyProvider(IValidationData Input, string Locale) : IRequest<User>;

/// <summary><c>resend_code</c>: <c>dev_message</c> is the stored code after the update.</summary>
public sealed record ResendProviderCode(IValidationData Input, string Locale) : IRequest<string?>;

/// <summary><c>second_step_for_register</c> (auth): the account, now with its store.</summary>
public sealed record CompleteProviderRegistration(long UserId, IValidationData Input, string Locale) : IRequest<User>;

/// <summary><c>login</c>.</summary>
public sealed record LoginProvider(IValidationData Input, string Locale) : IRequest<ProviderLoginOutcome>;

/// <summary><c>forgot_password</c>: the stored reset code (<c>data.code</c>, a string).</summary>
public sealed record ForgotProviderPassword(IValidationData Input, string Locale) : IRequest<string>;

/// <summary><c>check_code</c>.</summary>
public sealed record CheckProviderCode(IValidationData Input, string Locale) : IRequest<(string MessageKey, bool IsActive)>;

/// <summary><c>reset_password</c>: false = 422 <c>please_try_new_password</c>.</summary>
public sealed record ResetProviderPassword(IValidationData Input, string Locale) : IRequest<bool>;

/// <summary><c>logout</c> (auth).</summary>
public sealed record LogoutProvider(long UserId, IValidationData Input, string Locale) : IRequest;

/// <summary>The provider login branches, in Laravel's order.</summary>
public enum ProviderLoginResult
{
    /// <summary>402 <c>api.auth.failed</c>.</summary>
    Failed,

    /// <summary>403 with a new code (<c>is_verify: false</c>, <c>dev_message</c>).</summary>
    NotVerified,

    /// <summary>403 <c>complete_your_register</c> with a usable token and the step.</summary>
    Incomplete,

    /// <summary>403 <c>account_is_not_activated</c> or <c>account_banned_by_admin</c> (<see cref="ProviderLoginOutcome.Refusal"/>).</summary>
    Refused,

    /// <summary>HTTP 200 with <c>status: fail</c>: a dashboard account.</summary>
    Staff,

    /// <summary>HTTP 200 with <c>status: fail</c>: a client account (Q-02, QC F201).</summary>
    NotProvider,

    /// <summary>200 UserResource.</summary>
    Success,
}

public sealed record ProviderLoginOutcome(ProviderLoginResult Result, User? User = null, long? Code = null, int Step = 0, AccountRefusal? Refusal = null);

/// <summary>origin/release <c>Api/Provider/Auth/AuthController</c> and its FormRequests (S-028).</summary>
public sealed class ProviderAuthHandlers(IAppDb db, ISmsSender sms, ISettings settings, LaravelUploads uploads, TimeProvider clock, OtpCodes otp) :
    IRequestHandler<RegisterProvider, long>,
    IRequestHandler<EditProviderNumber, string?>,
    IRequestHandler<VerifyProvider, User>,
    IRequestHandler<ResendProviderCode, string?>,
    IRequestHandler<CompleteProviderRegistration, User>,
    IRequestHandler<LoginProvider, ProviderLoginOutcome>,
    IRequestHandler<ForgotProviderPassword, string>,
    IRequestHandler<CheckProviderCode, (string MessageKey, bool IsActive)>,
    IRequestHandler<ResetProviderPassword, bool>,
    IRequestHandler<LogoutProvider>
{
    private const string Devices = "in:ios,android,huawei";
    private const string StrongPassword = "required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/";

    public async ValueTask<long> Handle(RegisterProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        var limit = await PhoneLimitAsync(phoneCode, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
        [
            new("full_name", "required|string|between:3,250"),
            new("password", StrongPassword),
            new("email", @"required|email|regex:/^\S+@\S+\.\S+$/|unique"),
            new("phone_code", "nullable|string"),
            new("phone", $"required|numeric|digits:{limit}|unique"),
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("country_id", "nullable|exists:countries,id"),
            new("profile_date", "nullable"),
        ], request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) => attribute == "email"
                ? !await db.Users.AnyAsync(u => u.Email == PhpInput.Text(value), ct).ConfigureAwait(false)
                : !await db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, ct).ConfigureAwait(false),
            exists: (_, value, _, ct) => CountryExistsAsync(value, ct)).ConfigureAwait(false);

        var code = otp.Next();
        var user = new User
        {
            AccountType = AccountTypes.Provider,
            FullName = PhpInput.Text(input.Value("full_name")),
            Email = PhpInput.Text(input.Value("email")),
            PhoneCode = phoneCode!, // PhoneLimitAsync found a country with this code
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(PhpInput.Text(input.Value("password"))),
            VerifiedCode = code.ToString(CultureInfo.InvariantCulture),
            IsActive = false,
            CountryId = ClientAuthInput.CountryId(input.Value("country_id")),
        };
        if (input.Value("avatar") is UploadedFileContent avatar)
        {
            user.AvatarFile = uploads.UploadImage(avatar, "user");
        }

        // Step 1 creates no store: an account without a providers row is at register step 1 (S-028 decision 1). The one
        // write is this row, whose uniqueness the rules already checked: Laravel's 422 catch has no trigger left (A6).
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return code;
    }

    public async ValueTask<string?> Handle(EditProviderNumber request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        ClientAuthInput.NormalisePhone(overlay, request.Input, "old_phone");
        var phoneCode = await ClientAuthInput.PhoneCodeAsync(db, request.Input, cancellationToken).ConfigureAwait(false);
        overlay["phone_code"] = phoneCode;
        var input = new OverlayValidationData(request.Input, overlay);
        var phone = PhpInput.Text(input.Value("phone"));
        var oldPhone = PhpInput.Text(input.Value("old_phone"));
        await LaravelValidator.ValidateAsync(input,
        [
            new("old_country_id", "required|exists:countries,id"),
            new("country_id", "required|exists:countries,id"),
            new("old_phone", "required|numeric|exists:users,phone"),
            new("phone", "required|numeric|unique"),
            new("phone_code", "nullable|string"),
        ], request.Locale, cancellationToken,
            // unique:users,phone,NULL,id,phone_code,<code>: a missing code compares with '' (as in S-026).
            unique: async (_, _, _, ct) => !await db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == (phoneCode ?? ""), ct).ConfigureAwait(false),
            exists: async (attribute, value, _, ct) => attribute == "old_phone"
                ? await db.Users.AnyAsync(u => u.Phone == oldPhone, ct).ConfigureAwait(false)
                : await CountryExistsAsync(value, ct).ConfigureAwait(false)).ConfigureAwait(false);

        // Country::findOrFail after exists: countries are hard-deleted on the new schema, so both always find the row.
        var oldCountry = await FindCountryAsync(input.Value("old_country_id"), cancellationToken).ConfigureAwait(false);
        var user = await db.Users.FirstOrDefaultAsync(u => u.PhoneCode == oldCountry.PhoneCode && u.Phone == oldPhone && u.PhoneVerifiedAt == null, cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelNotFoundException();

        // Q-05 (E5): the new number gets a new code, stored and sent (Laravel computed one and kept the old code unsent).
        var country = await FindCountryAsync(input.Value("country_id"), cancellationToken).ConfigureAwait(false);
        user.Phone = phone;
        user.PhoneCode = country.PhoneCode;
        user.CountryId = country.Id;
        user.VerifiedCode = await SendCodeAsync(user.Phone, request.Locale, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return user.VerifiedCode;
    }

    public async ValueTask<User> Handle(VerifyProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        var verified = await OwnerVerifiedAsync(phone, phoneCode, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
        [
            new("country_id", "required|exists:countries,id,deleted_at,NULL"),
            new("phone_code", "nullable|string"),
            new("phone", "required|numeric|exists:users,phone"),
            new("code", "required|exists:users,code"),
            new("device_token", "nullable"),
            new("type", $"nullable|{Devices}"),
        ], request.Locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute switch
            {
                "phone" => db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, ct),
                "code" => CodeExistsAsync(verified, value, ct),
                _ => CountryExistsAsync(value, ct),
            }).ConfigureAwait(false);

        var code = input.Value("code");
        var candidates = await db.Users.Where(u => u.Phone == phone && u.PhoneCode == phoneCode && u.AccountType == AccountTypes.Provider && u.PhoneVerifiedAt == null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var user = candidates.FirstOrDefault(u => ClientAuthInput.SqlEquals(u.VerifiedCode, code)) ?? throw new ModelNotFoundException();
        user.IsActive = true;
        user.VerifiedCode = null;
        user.PhoneVerifiedAt = clock.GetUtcNow().UtcDateTime;
        await ClientDevices.FirstOrCreateAsync(db, user.Id, input, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return user;
    }

    public async ValueTask<string?> Handle(ResendProviderCode request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        await ValidatePhoneRequestAsync(input, phone, request.Locale, cancellationToken).ConfigureAwait(false);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();

        // The email verification type leaves the code untouched. Q-05 (E5): a new code, stored and sent (Laravel stored 1111, sent nothing).
        if (!Equals(await settings.GetAsync("verification_type", "", cancellationToken).ConfigureAwait(false), "email"))
        {
            user.VerifiedCode = await SendCodeAsync(user.Phone, request.Locale, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return user.VerifiedCode;
    }

    public async ValueTask<User> Handle(CompleteProviderRegistration request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Users.Include(u => u.Provider).FirstAsync(u => u.Id == request.UserId, cancellationToken).ConfigureAwait(false);

        // Q-02 (QC F201): a client (or staff) token may not open a store; since Q-05 (Q02-N1) the store-route guard of
        // LaravelAuthFilter refuses it (401) before this handler runs.
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        var limit = await PhoneLimitAsync(phoneCode, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
        [
            new("store_name", "required|string|between:3,250"),
            new("email", @"required|email|max:255|regex:/^\S+@\S+\.\S+$/|unique"),
            new("phone_code", "nullable|string"),
            new("phone", $"required|numeric|digits:{limit}|unique"),
            new("image", "nullable|image|mimes:jpg,jpeg,png"),
            new("category_ids", "required|array"),
            new("category_ids.*", "required|exists:categories,id"),
            new("country_id", "required|exists:countries,id"),
            new("city_id", "required|exists:cities,id"),
            new("district_id", "required|exists:districts,id"),
            new("location_instruction", "nullable|string|min:2|max:225"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location_description", "nullable|string|min:2|max:225"),
            new("is_open", "nullable|in:0,1"),
        ], request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) => attribute == "email"
                ? !await db.Providers.AnyAsync(p => p.Email == PhpInput.Text(value), ct).ConfigureAwait(false)
                : !await db.Providers.AnyAsync(p => p.Phone == phone && p.PhoneCode == phoneCode, ct).ConfigureAwait(false),
            exists: (attribute, value, _, ct) => ClientAuthInput.CountryId(value) is not { } id
                ? Task.FromResult(false)
                : attribute switch
                {
                    "city_id" => db.Cities.AnyAsync(c => c.Id == id, ct),
                    "district_id" => db.Districts.AnyAsync(d => d.Id == id, ct),
                    "country_id" => db.Countries.AnyAsync(c => c.Id == id, ct),
                    _ => db.Categories.AnyAsync(c => c.Id == id, ct),
                }).ConfigureAwait(false);

        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // $user->provider()->create(...): a second call would add a second store in Laravel; the new schema has one per
        // account, so it is updated in place (S-028 decision 2).
        var provider = user.Provider ??= new Provider { UserId = user.Id };
        provider.StoreName = PhpInput.Text(input.Value("store_name"));
        provider.Email = PhpInput.Text(input.Value("email"));
        provider.PhoneCode = phoneCode;
        provider.Phone = phone;
        provider.CountryId = ClientAuthInput.CountryId(input.Value("country_id"));
        provider.CityId = ClientAuthInput.CountryId(input.Value("city_id"));
        provider.DistrictId = ClientAuthInput.CountryId(input.Value("district_id"));
        provider.LocationInstruction = Text(input.Value("location_instruction"));
        provider.Lat = Coordinate(input.Value("lat"));
        provider.Lng = Coordinate(input.Value("lng"));
        provider.LocationDescription = Text(input.Value("location_description"));
        if (input.Value("is_open") is { } open)
        {
            provider.IsOpen = PhpInput.Text(open) == "1";
        }

        // Q-02 (escalation E6): a store finishing sign-up waits for an admin, who activates it from the dashboard's provider
        // form (is_active). Until then login answers "not activated" and clients do not see it; re-running step 2 later
        // leaves the account as it is.
        if (provider.RegisterCompleteStep != 2)
        {
            user.IsActive = false;
        }

        provider.RegisterCompleteStep = 2;
        if (input.Value("image") is UploadedFileContent image)
        {
            provider.ImageFile = uploads.UploadImage(image, "providers");
        }

        await LinkCategoriesAsync(user.Id, input.Expand("category_ids.*").Select(k => ClientAuthInput.CountryId(input.Value(k))!.Value).ToList(), cancellationToken)
            .ConfigureAwait(false);

        // wallet::create — one wallet per account on the new schema, so it is created only when missing.
        if (!await db.Wallets.AnyAsync(w => w.UserId == user.Id, cancellationToken).ConfigureAwait(false))
        {
            db.Wallets.Add(new Wallet { UserId = user.Id });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return user;
    }

    public async ValueTask<ProviderLoginOutcome> Handle(LoginProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (request.Input.Value("phone") is { } given && PhpInput.Truthy(given) && !LaravelValidator.IsEmailAddress(PhpInput.Text(given)))
        {
            overlay["phone"] = ClientAuthInput.FilterMobile(PhpInput.Text(given));
        }

        overlay["phone_code"] = await ClientAuthInput.PhoneCodeAsync(db, request.Input, cancellationToken).ConfigureAwait(false);
        var input = new OverlayValidationData(request.Input, overlay);
        var identifier = input.Value("phone") is { } sent ? PhpInput.Text(sent) : "";

        // LoginRequest: intval($this->phone) != 0 picks the phone rules.
        var phoneMode = PhpInput.IntVal(identifier) != 0;
        await LaravelValidator.ValidateAsync(input,
        [
            new("country_id", phoneMode ? "required|exists:countries,id,deleted_at,NULL" : "nullable|exists:countries,id,deleted_at,NULL"),
            new("phone_code", "nullable|exists:users,phone_code"),
            new("phone", phoneMode ? "required|numeric|digits_between:5,20|exists:users,phone" : "required|email|exists:users,email"),
            new("password", "required"),
            new("device_token", "required"),
            new("type", $"required|{Devices}"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location_description", "nullable|string|min:2|max:225"),
            new("locale", "nullable|in:ar,en"),
        ], request.Locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute switch
            {
                "phone" when phoneMode => db.Users.AnyAsync(u => u.Phone == identifier, ct),
                "phone" => db.Users.AnyAsync(u => u.Email == identifier, ct),
                "phone_code" => db.Users.AnyAsync(u => u.PhoneCode == PhpInput.Text(value), ct),
                _ => CountryExistsAsync(value, ct),
            },
            messages: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["phone.email"] = LaravelTranslator.Default.Get("api.auth.enter valid email", request.Locale),
                ["phone.exists"] = LaravelTranslator.Default.Get("api.auth.invalid credentials", request.Locale),
            }).ConfigureAwait(false);

        // getCredentials(): an email logs in by email, a number by phone (the rules above leave no other identifier).
        // attempt() takes the first such account of any type; the exists rule guarantees one.
        var user = await (phoneMode ? db.Users.Where(u => u.Phone == identifier) : db.Users.Where(u => u.Email == identifier))
            .Include(u => u.Provider).OrderBy(u => u.Id).FirstAsync(cancellationToken).ConfigureAwait(false);
        if (!LaravelPasswordHasher.Check(PhpInput.Text(input.Value("password")), user.Password))
        {
            return new ProviderLoginOutcome(ProviderLoginResult.Failed);
        }

        // Q-02 (QC F201): only a provider account may go on. Laravel checked staff last and clients never, so an account
        // without a store got "complete your register" with a usable token, and step 2 turned it into a store.
        if (user.AccountType != AccountTypes.Provider)
        {
            return new ProviderLoginOutcome(user.AccountType == AccountTypes.Staff ? ProviderLoginResult.Staff : ProviderLoginResult.NotProvider, user);
        }

        if (!user.IsActive && user.PhoneVerifiedAt is null)
        {
            user.VerifiedCode = await SendCodeAsync(user.Phone, request.Locale, cancellationToken).ConfigureAwait(false);
            var code = long.Parse(user.VerifiedCode, CultureInfo.InvariantCulture);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new ProviderLoginOutcome(ProviderLoginResult.NotVerified, user, code);
        }

        var step = user.Provider?.RegisterCompleteStep ?? 1;
        if (step != 2)
        {
            return new ProviderLoginOutcome(ProviderLoginResult.Incomplete, user, Step: step);
        }

        if (AccountStanding.Of(user) is { } refusal)
        {
            return new ProviderLoginOutcome(ProviderLoginResult.Refused, user, Refusal: refusal);
        }

        // Laravel writes locale = null when none is sent; the account keeps its locale (S-026 decision 1).
        if (input.Value("locale") is string locale)
        {
            user.Locale = locale;
        }

        await ClientDevices.FirstOrCreateAsync(db, user.Id, input, cancellationToken).ConfigureAwait(false);
        user.LastLoginAt = clock.GetUtcNow().UtcDateTime;

        // $user->provider()->update($request->only([...])): the sent keys only (a sent null clears the column).
        var store = user.Provider!;
        if (input.Has("lat"))
        {
            store.Lat = Coordinate(input.Value("lat"));
        }

        if (input.Has("lng"))
        {
            store.Lng = Coordinate(input.Value("lng"));
        }

        if (input.Has("location_description"))
        {
            store.LocationDescription = Text(input.Value("location_description"));
        }

        if (!await db.Wallets.AnyAsync(w => w.UserId == user.Id, cancellationToken).ConfigureAwait(false))
        {
            db.Wallets.Add(new Wallet { UserId = user.Id });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ProviderLoginOutcome(ProviderLoginResult.Success, user);
    }

    public async ValueTask<string> Handle(ForgotProviderPassword request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        await ValidatePhoneRequestAsync(input, phone, request.Locale, cancellationToken).ConfigureAwait(false);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.PhoneCode == phoneCode && u.AccountType == AccountTypes.Provider, cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelNotFoundException();
        // Q-05 (E5): a new reset code, stored and sent (Laravel stored 1111 and sent nothing).
        user.ResetCode = await SendCodeAsync(user.Phone, request.Locale, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return user.ResetCode;
    }

    public async ValueTask<(string MessageKey, bool IsActive)> Handle(CheckProviderCode request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        var verified = await OwnerVerifiedAsync(phone, phoneCode, cancellationToken).ConfigureAwait(false);

        // Q-01: Laravel's 10–23 refused every 9-digit Saudi number, so a Saudi provider could never finish a reset (QC
        // F200); the phone takes sign-up's rule, the country's digit count.
        var phoneDigits = await PhoneDigits.ByCountryLimitAsync(db, phoneCode, cancellationToken).ConfigureAwait(false);
        await ValidateCodeRequestAsync(input, verified, phone, phoneCode, $"required|numeric|{phoneDigits}|exists:users,phone", null, request.Locale, cancellationToken)
            .ConfigureAwait(false);

        // exists:users,phone,phone_code,<code> above guarantees this account.
        var user = await db.Users.FirstAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, cancellationToken).ConfigureAwait(false);
        var code = PhpInput.Text(input.Value("code"));
        if (user.PhoneVerifiedAt is null && ClientAuthInput.LooseEquals(user.VerifiedCode, code))
        {
            return ("api.auth.code_is_true", false);
        }

        return user.PhoneVerifiedAt is not null && ClientAuthInput.LooseEquals(user.ResetCode, code)
            ? ("api.auth.code_is_true", true)
            : ("api.auth.first_verify_account", true);
    }

    public async ValueTask<bool> Handle(ResetProviderPassword request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        var verified = await OwnerVerifiedAsync(phone, phoneCode, cancellationToken).ConfigureAwait(false);
        await ValidateCodeRequestAsync(input, verified, phone, phoneCode, "required|numeric|exists:users,phone", StrongPassword, request.Locale, cancellationToken)
            .ConfigureAwait(false);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.PhoneCode == phoneCode && u.AccountType == AccountTypes.Provider, cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var code = PhpInput.Text(input.Value("code"));
        var password = PhpInput.Text(input.Value("password"));
        var change = false;
        if (user.PhoneVerifiedAt is null && ClientAuthInput.LooseEquals(user.VerifiedCode, code))
        {
            change = true;
            user.VerifiedCode = null;
            user.IsActive = true;
            user.PhoneVerifiedAt = clock.GetUtcNow().UtcDateTime;
        }
        else if (user.PhoneVerifiedAt is not null && ClientAuthInput.LooseEquals(user.ResetCode, code))
        {
            change = true;
            user.ResetCode = null;
        }

        if (LaravelPasswordHasher.Check(password, user.Password))
        {
            return false;
        }

        // A code that matches no branch changes nothing, and Laravel still answers success.
        if (change)
        {
            user.Password = LaravelPasswordHasher.Hash(password);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    public async ValueTask<Unit> Handle(LogoutProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input,
        [
            new("device_token", "nullable|exists:devices,device_token"),
            new("type", "nullable|exists:devices,type"),
        ], request.Locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute == "type"
                ? db.Devices.AnyAsync(d => d.Type == PhpInput.Text(value), ct)
                : db.Devices.AnyAsync(d => d.DeviceToken == PhpInput.Text(value), ct)).ConfigureAwait(false);

        var token = Text(input.Value("device_token"));
        var type = Text(input.Value("type"));
        var device = await db.Devices.FirstOrDefaultAsync(d => d.UserId == request.UserId && token != null && d.DeviceToken == token && type != null && d.Type == type, cancellationToken)
            .ConfigureAwait(false);
        if (device is not null)
        {
            db.Devices.Remove(device);
        }

        var user = await db.Users.FirstAsync(u => u.Id == request.UserId, cancellationToken).ConfigureAwait(false);
        user.LastLoginAt = null;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary>
    /// Step 2's categories on the one-table schema (R-01): the chosen categories replace the previous choice (Laravel's
    /// <c>category_provider</c> sync) while every parent stays linked (Laravel's <c>provider_categories</c> updateOrCreate
    /// never removes one) — a root row is a parent link, any other row a chosen category.
    /// </summary>
    private Task LinkCategoriesAsync(long userId, List<long> chosen, CancellationToken cancellationToken) =>
        LinkCategoriesAsync(db, userId, chosen, cancellationToken);

    /// <summary>Also the dashboard provider store/update (S-036).</summary>
    internal static async Task LinkCategoriesAsync(IAppDb db, long userId, List<long> chosen, CancellationToken cancellationToken)
    {
        var parents = await db.Categories.Where(c => chosen.Contains(c.Id) && c.ParentId != null).Select(c => c.ParentId!.Value).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var existing = await db.ProviderCategories.Where(pc => pc.ProviderUserId == userId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var linked = existing.Select(pc => pc.CategoryId).ToList();
        var roots = await db.Categories.Where(c => linked.Contains(c.Id) && c.ParentId == null).Select(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var keep = chosen.Concat(parents).Concat(roots).ToHashSet();
        db.ProviderCategories.RemoveRange(existing.Where(pc => !keep.Contains(pc.CategoryId)));
        db.ProviderCategories.AddRange(keep.Except(linked).Select(id => new ProviderCategory { ProviderUserId = userId, CategoryId = id }));
    }

    /// <summary>The shared input rewrite: phone normalised, phone_code computed from country_id.</summary>
    private async Task<(OverlayValidationData Input, string Phone, string? PhoneCode)> PhoneRequestAsync(IValidationData raw, CancellationToken cancellationToken)
    {
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, raw, "phone");
        var phoneCode = await ClientAuthInput.PhoneCodeAsync(db, raw, cancellationToken).ConfigureAwait(false);
        overlay["phone_code"] = phoneCode;
        var input = new OverlayValidationData(raw, overlay);
        return (input, PhpInput.Text(input.Value("phone")), phoneCode);
    }

    /// <summary><c>Country::where('phone_code', $this->phone_code)->firstOrFail()-&gt;phone_number_limit</c> (404 before any rule).</summary>
    private async Task<string> PhoneLimitAsync(string? phoneCode, CancellationToken cancellationToken)
    {
        var country = await db.Countries.Where(c => phoneCode != null && c.PhoneCode == phoneCode).OrderBy(c => c.Id).Select(c => new { c.PhoneNumberLimit })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return country.PhoneNumberLimit?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>
    /// VerifyRequest / CheckCodeRequest / ResetPasswordRequest look the account up first (phone + computed code; 404) to
    /// choose the code column.
    /// </summary>
    private async Task<bool> OwnerVerifiedAsync(string phone, string? phoneCode, CancellationToken cancellationToken) =>
        (await db.Users.Where(u => u.Phone == phone && phoneCode != null && u.PhoneCode == phoneCode)
            .Select(u => new { Verified = u.PhoneVerifiedAt != null || u.EmailVerifiedAt != null })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException()).Verified;

    /// <summary>ResendCodeRequest / ForgetPasswordRequest.</summary>
    private Task ValidatePhoneRequestAsync(IValidationData input, string phone, string locale, CancellationToken cancellationToken) =>
        LaravelValidator.ValidateAsync(input,
        [
            new("phone_code", "nullable|string|exists:users,phone_code"),
            new("phone", "required|numeric|exists:users,phone"),
            new("country_id", "required|required_with:city_id|exists:countries,id"),
        ], locale, cancellationToken, exists: (attribute, value, _, ct) => attribute switch
        {
            "phone" => db.Users.AnyAsync(u => u.Phone == phone, ct),
            "phone_code" => db.Users.AnyAsync(u => u.PhoneCode == PhpInput.Text(value), ct),
            _ => CountryExistsAsync(value, ct),
        });

    /// <summary>CheckCodeRequest / ResetPasswordRequest rules.</summary>
    private Task ValidateCodeRequestAsync(IValidationData input, bool verified, string phone, string? phoneCode, string phoneRule, string? passwordRule, string locale,
        CancellationToken cancellationToken)
    {
        var rules = new List<KeyValuePair<string, string>>
        {
            new("country_id", "required|exists:countries,id,deleted_at,NULL"),
            new("phone_code", "nullable|string"),
            new("phone", phoneRule),
            new("code", "required|exists:users,code"),
        };
        if (passwordRule is not null)
        {
            rules.Add(new("password", passwordRule));
        }

        return LaravelValidator.ValidateAsync(input, rules, locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute switch
            {
                "phone" => db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, ct),
                "code" => CodeExistsAsync(verified, value, ct),
                _ => CountryExistsAsync(value, ct),
            });
    }

    /// <summary><c>exists:users,reset_code</c> for a verified account, else <c>exists:users,verified_code</c> — any account's code.</summary>
    private async Task<bool> CodeExistsAsync(bool verified, object? value, CancellationToken cancellationToken)
    {
        var codes = verified
            ? await db.Users.IgnoreQueryFilters().Where(u => u.ResetCode != null).Select(u => u.ResetCode!).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false)
            : await db.Users.IgnoreQueryFilters().Where(u => u.VerifiedCode != null).Select(u => u.VerifiedCode!).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        return codes.Any(c => ClientAuthInput.SqlEquals(c, value));
    }

    private async Task<bool> CountryExistsAsync(object? value, CancellationToken cancellationToken) =>
        ClientAuthInput.CountryId(value) is { } id && await db.Countries.AnyAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false);

    private Task<Country> FindCountryAsync(object? value, CancellationToken cancellationToken)
    {
        var id = ClientAuthInput.CountryId(value);
        return db.Countries.FirstAsync(c => c.Id == id, cancellationToken);
    }

    /// <summary>A new code (<see cref="OtpCodes"/>), sent by SMS when the SMS service is enabled; returned for storing (Q-05, E5).</summary>
    private async Task<string> SendCodeAsync(string phone, string locale, CancellationToken cancellationToken)
    {
        var code = otp.Next().ToString(CultureInfo.InvariantCulture);
        if (await SmsEnabledAsync(cancellationToken).ConfigureAwait(false))
        {
            var text = LaravelTranslator.Default.Get("api.auth.verified_code_is", locale, new Dictionary<string, string> { ["code"] = code });
            await sms.SendAsync(phone, text, cancellationToken).ConfigureAwait(false);
        }

        return code;
    }

    private async Task<bool> SmsEnabledAsync(CancellationToken cancellationToken) =>
        Equals(await settings.GetAsync("use_sms_service", "", cancellationToken).ConfigureAwait(false), "enable");

    private static string? Text(object? value) => value is null ? null : PhpInput.Text(value);

    /// <summary>FLOAT(8,4) keeps four decimals (null when not sent; the rules guarantee a number otherwise).</summary>
    private static decimal? Coordinate(object? value) =>
        value is null ? null : Math.Round(decimal.Parse(PhpInput.Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), 4);
}
