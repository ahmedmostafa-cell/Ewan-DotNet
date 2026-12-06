using System.Globalization;
using System.Security.Cryptography;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Identity;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Auth;

/// <summary><c>register</c>: the generated code (<c>dev_message</c>), or null = the 422 <c>not_registered_try_again</c> body.</summary>
public sealed record RegisterClient(IValidationData Input, string Locale) : IRequest<long?>;

/// <summary><c>editNumber</c>: <c>Ok</c> false = the 422 body; <c>DevMessage</c> is the stored (unchanged) verified code.</summary>
public sealed record EditClientNumber(IValidationData Input, string Locale) : IRequest<(bool Ok, string? DevMessage)>;

/// <summary><c>verify</c>: the verified user (the endpoint mints the token).</summary>
public sealed record VerifyClient(IValidationData Input, string Locale) : IRequest<User>;

/// <summary><c>resendCode</c>: <c>Ok</c> false = the 422 body; <c>DevMessage</c> is the stored code after the update.</summary>
public sealed record ResendClientCode(IValidationData Input, string Locale) : IRequest<(bool Ok, string? DevMessage)>;

public sealed record LoginClient(IValidationData Input, string Locale) : IRequest<LoginOutcome>;

/// <summary><c>forgotPassword</c>: the reset code, or null = the 422 body (SMS failure; the code stays stored).</summary>
public sealed record ForgotClientPassword(IValidationData Input, string Locale) : IRequest<long?>;

/// <summary><c>checkCode</c>: the message key and the <c>is_active</c> flag of the (always 200) answer.</summary>
public sealed record CheckClientCode(IValidationData Input, string Locale) : IRequest<(string MessageKey, bool IsActive)>;

/// <summary><c>resetPassword</c>: false = the 422 <c>please_try_new_password</c> body.</summary>
public sealed record ResetClientPassword(IValidationData Input, string Locale) : IRequest<bool>;

/// <summary><c>logout</c>'s database part (the endpoint revokes the token).</summary>
public sealed record LogoutClient(long UserId, IValidationData Input, string Locale) : IRequest;

public enum LoginResult
{
    /// <summary>402: no user with that phone/email, or a wrong password.</summary>
    Failed,

    /// <summary>403 <c>api.auth.failed</c>: not a client.</summary>
    NotClient,

    /// <summary>403 with <c>is_verify</c> and <c>dev_message</c>: never verified (a new code is stored).</summary>
    NotVerified,

    /// <summary>403 <c>account_is_not_activated</c>.</summary>
    Inactive,

    /// <summary>403 <c>account_banned_by_admin</c>.</summary>
    Banned,

    Success,
}

public sealed record LoginOutcome(LoginResult Result, User? User = null, long? Code = null);

/// <summary>origin/release <c>Api/Client/Auth/AuthController</c> and its FormRequests (S-026).</summary>
public sealed class ClientAuthHandlers(IAppDb db, ISmsSender sms, ISettings settings, LaravelUploads uploads, TimeProvider clock) :
    IRequestHandler<RegisterClient, long?>,
    IRequestHandler<EditClientNumber, (bool Ok, string? DevMessage)>,
    IRequestHandler<VerifyClient, User>,
    IRequestHandler<ResendClientCode, (bool Ok, string? DevMessage)>,
    IRequestHandler<LoginClient, LoginOutcome>,
    IRequestHandler<ForgotClientPassword, long?>,
    IRequestHandler<CheckClientCode, (string MessageKey, bool IsActive)>,
    IRequestHandler<ResetClientPassword, bool>,
    IRequestHandler<LogoutClient>
{
    /// <summary>The fixed SMS text (the generated code appended).</summary>
    public const string SmsText = "كود التحقق لمشروع ايوان القصيم هو ";

    private const string Devices = "in:ios,android,huawei";

    public async ValueTask<long?> Handle(RegisterClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var phoneCode = await ClientAuthInput.PhoneCodeAsync(db, request.Input, cancellationToken).ConfigureAwait(false);
        overlay["phone_code"] = phoneCode;
        overlay["profile_date"] = new Dictionary<string, object?>(StringComparer.Ordinal);
        var input = new OverlayValidationData(request.Input, overlay);
        var phone = PhpInput.Text(input.Value("phone"));
        await LaravelValidator.ValidateAsync(input,
        [
            new("full_name", "required|string|between:2,250"),
            new("password", "required|min:6"),
            new("email", @"required|email|max:255|regex:/^\S+@\S+\.\S+$/|unique"),
            new("phone_code", "nullable|string"),
            new("phone", $"required|numeric|phone_number_by_country:{phoneCode}|unique"),
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("country_id", "required|exists:countries,id"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location_description", "nullable|string|between:3,250"),
            new("profile_date", "nullable"),
            new("guest_token", "nullable"),
        ], request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) => attribute == "email"
                ? !await db.Users.AnyAsync(u => u.Email == PhpInput.Text(value), ct).ConfigureAwait(false)
                : !await db.Users.AnyAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Client && u.PhoneCode == (phoneCode ?? ""), ct).ConfigureAwait(false),
            exists: (_, value, _, ct) => CountryExistsAsync(value, ct)).ConfigureAwait(false);

        var code = await NewCodeAsync(cancellationToken).ConfigureAwait(false);
        var user = new User
        {
            AccountType = AccountTypes.Client,
            FullName = PhpInput.Text(input.Value("full_name")),
            Email = PhpInput.Text(input.Value("email")),
            PhoneCode = phoneCode!, // exists:countries,id passed, so the country (and its code) was found
            Phone = phone,
            Password = LaravelPasswordHasher.Hash(PhpInput.Text(input.Value("password"))),
            VerifiedCode = code.ToString(CultureInfo.InvariantCulture),
            IsActive = false,
            CountryId = ClientAuthInput.CountryId(input.Value("country_id")),
            Lat = Coordinate(input.Value("lat")),
            Lng = Coordinate(input.Value("lng")),
            LocationDescription = input.Value("location_description") is { } description ? PhpInput.Text(description) : null,
        };
        if (input.Value("avatar") is UploadedFileContent avatar)
        {
            user.AvatarFile = uploads.UploadImage(avatar, "user");
        }

        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            db.Wallets.Add(new Wallet { UserId = user.Id });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return code;
        }
        catch (Exception)
        {
            // Laravel's catch: rollback → not_registered_try_again (e.g. a concurrent registration of the same phone).
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    public async ValueTask<(bool Ok, string? DevMessage)> Handle(EditClientNumber request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        ClientAuthInput.NormalisePhone(overlay, request.Input, "old_phone");
        var input = new OverlayValidationData(request.Input, overlay);

        // phone_code is not computed here: the rule object resolves the code from country_id when none is sent.
        var rawCode = input.Value("phone_code") is { } sent ? PhpInput.Text(sent) : null;
        var ruleCode = rawCode ?? await ClientAuthInput.PhoneCodeAsync(db, input, cancellationToken).ConfigureAwait(false);
        var phone = PhpInput.Text(input.Value("phone"));
        var oldPhone = PhpInput.Text(input.Value("old_phone"));
        await LaravelValidator.ValidateAsync(input,
        [
            new("old_country_id", "required|exists:countries,id"),
            new("country_id", "required|exists:countries,id"),
            new("old_phone", "required|numeric|digits_between:8,23|exists:users,phone"),
            new("phone", $"required|numeric|phone_number_by_country:{ruleCode}|unique"),
            new("phone_code", "nullable|string"),
        ], request.Locale, cancellationToken,
            unique: async (_, _, _, ct) => !await db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == (rawCode ?? ""), ct).ConfigureAwait(false),
            exists: async (attribute, value, _, ct) => attribute == "old_phone"
                ? await db.Users.AnyAsync(u => u.Phone == oldPhone, ct).ConfigureAwait(false)
                : await CountryExistsAsync(value, ct).ConfigureAwait(false)).ConfigureAwait(false);

        // Country::findOrFail after exists: countries are hard-deleted on the new schema, so both always find the row.
        var oldCountry = await FindCountryAsync(input.Value("old_country_id"), cancellationToken).ConfigureAwait(false);
        var user = await db.Users.FirstOrDefaultAsync(u => u.PhoneCode == oldCountry.PhoneCode && u.Phone == oldPhone && u.PhoneVerifiedAt == null, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var code = await NewCodeAsync(cancellationToken).ConfigureAwait(false);
            var country = await FindCountryAsync(input.Value("country_id"), cancellationToken).ConfigureAwait(false);
            user.Phone = phone;
            user.PhoneCode = country.PhoneCode;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await sms.SendAsync(phone, SmsText + code.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
            user.CountryId = country.Id;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return (true, user.VerifiedCode);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return (false, null);
        }
    }

    public async ValueTask<User> Handle(VerifyClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var input = new OverlayValidationData(request.Input, overlay);
        var phone = PhpInput.Text(input.Value("phone"));
        var sentCode = input.Value("phone_code");
        var phoneCode = sentCode is null ? null : PhpInput.Text(sentCode);

        // VerifyRequest::rules() looks the account up first (phone_code as sent; absent = IS NULL → never found).
        var owner = await db.Users.Where(u => u.Phone == phone && phoneCode != null && u.PhoneCode == phoneCode)
            .Select(u => new { u.Id, Verified = u.PhoneVerifiedAt != null || u.EmailVerifiedAt != null })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var required = await db.Devices.AnyAsync(d => d.UserId == owner.Id, cancellationToken).ConfigureAwait(false) ? "nullable" : "required";
        await LaravelValidator.ValidateAsync(input,
        [
            new("country_id", "required|exists:countries,id,deleted_at,NULL"),
            new("phone_code", "nullable|string"),
            new("phone", $"required|numeric|phone_number_by_country:{phoneCode}|exists:users,phone"),
            new("code", "required|exists:users,code"),
            new("device_token", required),
            new("type", $"{required}|{Devices}"),
            new("guest_token", "nullable"),
        ], request.Locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute switch
            {
                "phone" => db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, ct),
                "code" => CodeExistsAsync(owner.Verified, value, ct),
                _ => CountryExistsAsync(value, ct),
            }).ConfigureAwait(false);

        var code = input.Value("code");
        var candidates = await db.Users.Where(u => u.Phone == phone && u.PhoneCode == phoneCode && u.AccountType == AccountTypes.Client && u.PhoneVerifiedAt == null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var user = candidates.FirstOrDefault(u => ClientAuthInput.SqlEquals(u.VerifiedCode, code)) ?? throw new ModelNotFoundException();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        user.IsActive = true;
        user.VerifiedCode = null;
        user.PhoneVerifiedAt = clock.GetUtcNow().UtcDateTime;
        await DeviceAsync(user.Id, input, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await MergeGuestAsync(user.Id, input, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return user;
    }

    public async ValueTask<(bool Ok, string? DevMessage)> Handle(ResendClientCode request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
        [
            new("phone_code", "nullable|string|exists:users,phone_code"),
            new("phone", "required|numeric|digits_between:8,23|exists:users,phone"),
            new("country_id", "required|required_with:city_id|exists:countries,id"),
        ], request.Locale, cancellationToken, exists: (attribute, value, _, ct) => PhoneExistsAsync(attribute, value, phone, ct)).ConfigureAwait(false);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        try
        {
            if (!Equals(await settings.GetAsync("verification_type", "", cancellationToken).ConfigureAwait(false), "email"))
            {
                // The stored code is always 1111; the SMS carries a new code (random when SMS is enabled).
                user.VerifiedCode = "1111";
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                var code = await NewCodeAsync(cancellationToken).ConfigureAwait(false);
                await sms.SendAsync(user.Phone, SmsText + code.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            return (false, null);
        }

        return (true, user.VerifiedCode);
    }

    public async ValueTask<LoginOutcome> Handle(LoginClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        var email = false;
        if (request.Input.Value("phone") is { } given && PhpInput.Truthy(given))
        {
            email = LaravelValidator.IsEmailAddress(PhpInput.Text(given));
            if (!email)
            {
                overlay["phone"] = ClientAuthInput.FilterMobile(PhpInput.Text(given));
            }

            overlay["identifier_type"] = email ? "email" : "phone";
        }

        overlay["phone_code"] = await ClientAuthInput.PhoneCodeAsync(db, request.Input, cancellationToken).ConfigureAwait(false);
        var input = new OverlayValidationData(request.Input, overlay);
        var phoneMode = Equals(input.Value("identifier_type"), "phone");
        var identifier = PhpInput.Text(input.Value("phone"));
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
            new("location_description", "nullable|string|between:3,250"),
            new("guest_token", "nullable"),
            new("locale", "nullable|in:ar,en"),
            new("user_type", "nullable|in:client"),
        ], request.Locale, cancellationToken,
            exists: async (attribute, value, _, ct) => attribute switch
            {
                "phone" when !phoneMode => await db.Users.AnyAsync(u => u.Email == identifier, ct).ConfigureAwait(false),
                _ => await PhoneExistsAsync(attribute, value, identifier, ct).ConfigureAwait(false),
            }).ConfigureAwait(false);

        // auth('api')->attempt(): the first account with that phone (or email) — neither phone_code nor user_type is part of it.
        // The exists rule above guarantees the account, so only the password can fail.
        var user = await (email ? db.Users.Where(u => u.Email == identifier) : db.Users.Where(u => u.Phone == identifier))
            .OrderBy(u => u.Id).FirstAsync(cancellationToken).ConfigureAwait(false);
        if (!LaravelPasswordHasher.Check(PhpInput.Text(input.Value("password")), user.Password))
        {
            return new LoginOutcome(LoginResult.Failed);
        }

        if (user.AccountType != AccountTypes.Client)
        {
            return new LoginOutcome(LoginResult.NotClient, user);
        }

        if (!user.IsActive && user.PhoneVerifiedAt is null)
        {
            var code = 1111L;
            if (await SmsEnabledAsync(cancellationToken).ConfigureAwait(false))
            {
                code = RandomNumberGenerator.GetInt32(1111, 10000);
                await sms.SendAsync(user.Phone, SmsText + code.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
            }

            user.VerifiedCode = code.ToString(CultureInfo.InvariantCulture);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new LoginOutcome(LoginResult.NotVerified, user, code);
        }

        if (!user.IsActive)
        {
            return new LoginOutcome(LoginResult.Inactive, user);
        }

        if (user.IsBanned)
        {
            return new LoginOutcome(LoginResult.Banned, user);
        }

        // Laravel writes locale = null when none is sent; the new schema keeps the account's locale (S-026 decision 1).
        if (input.Value("locale") is string locale)
        {
            user.Locale = locale;
        }

        await DeviceAsync(user.Id, input, cancellationToken).ConfigureAwait(false);
        user.LastLoginAt = clock.GetUtcNow().UtcDateTime;
        if (!await db.Wallets.AnyAsync(w => w.UserId == user.Id, cancellationToken).ConfigureAwait(false))
        {
            db.Wallets.Add(new Wallet { UserId = user.Id });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await MergeGuestAsync(user.Id, input, cancellationToken).ConfigureAwait(false);
        return new LoginOutcome(LoginResult.Success, user);
    }

    public async ValueTask<long?> Handle(ForgotClientPassword request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
        [
            new("phone_code", "nullable|string|exists:users,phone_code"),
            new("country_id", "required|required_with:city_id|exists:countries,id"),
            new("phone", "required|numeric|digits_between:8,23|exists:users,phone"),
        ], request.Locale, cancellationToken, exists: (attribute, value, _, ct) => PhoneExistsAsync(attribute, value, phone, ct)).ConfigureAwait(false);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.PhoneCode == phoneCode && u.AccountType == AccountTypes.Client, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var code = await NewCodeAsync(cancellationToken).ConfigureAwait(false);
        user.ResetCode = code.ToString(CultureInfo.InvariantCulture);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await sms.SendAsync(phone, SmsText + code.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
            return code;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async ValueTask<(string MessageKey, bool IsActive)> Handle(CheckClientCode request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);

        // CheckCodeRequest::rules(): User::where(phone)->firstOrFail() — the phone alone.
        var owner = await db.Users.Where(u => u.Phone == phone).Select(u => new { Verified = u.PhoneVerifiedAt != null || u.EmailVerifiedAt != null })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        await ValidateCodeRequestAsync(input, owner.Verified, phone, phoneCode, null, request.Locale, cancellationToken).ConfigureAwait(false);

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

    public async ValueTask<bool> Handle(ResetClientPassword request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneRequestAsync(request.Input, cancellationToken).ConfigureAwait(false);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.PhoneCode == phoneCode, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await ValidateCodeRequestAsync(input, user.PhoneVerifiedAt is not null || user.EmailVerifiedAt is not null, phone, phoneCode,
            "required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/", request.Locale, cancellationToken).ConfigureAwait(false);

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

    public async ValueTask<Unit> Handle(LogoutClient request, CancellationToken cancellationToken)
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

        var token = input.Value("device_token") is { } t ? PhpInput.Text(t) : null;
        var type = input.Value("type") is { } y ? PhpInput.Text(y) : null;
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

    /// <summary>Forgot/resend/check/reset input: phone normalised, phone_code computed from country_id.</summary>
    private async Task<(OverlayValidationData Input, string Phone, string? PhoneCode)> PhoneRequestAsync(IValidationData raw, CancellationToken cancellationToken)
    {
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, raw, "phone");
        var phoneCode = await ClientAuthInput.PhoneCodeAsync(db, raw, cancellationToken).ConfigureAwait(false);
        overlay["phone_code"] = phoneCode;
        var input = new OverlayValidationData(raw, overlay);
        return (input, PhpInput.Text(input.Value("phone")), phoneCode);
    }

    /// <summary>CheckCodeRequest / ResetPasswordRequest rules (reset adds the password rule).</summary>
    private Task ValidateCodeRequestAsync(IValidationData input, bool verified, string phone, string? phoneCode, string? passwordRule, string locale, CancellationToken cancellationToken)
    {
        var rules = new List<KeyValuePair<string, string>>
        {
            new("country_id", "required|exists:countries,id,deleted_at,NULL"),
            new("phone_code", "nullable|string"),
            new("phone", "required|numeric|digits_between:8,23|exists:users,phone"),
            new("code", "required|exists:users,code"),
        };
        if (passwordRule is not null)
        {
            rules.Add(new("password", passwordRule));
        }

        return LaravelValidator.ValidateAsync(input, rules, locale, cancellationToken,
            exists: (attribute, value, _, ct) => attribute switch
            {
                "phone" => db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == (phoneCode ?? ""), ct),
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

    /// <summary>The shared <c>exists:users,phone</c> / <c>exists:users,phone_code</c> / <c>exists:countries,id</c> checks.</summary>
    private async Task<bool> PhoneExistsAsync(string attribute, object? value, string phone, CancellationToken cancellationToken) => attribute switch
    {
        "phone" => await db.Users.AnyAsync(u => u.Phone == phone, cancellationToken).ConfigureAwait(false),
        "phone_code" => await db.Users.AnyAsync(u => u.PhoneCode == PhpInput.Text(value), cancellationToken).ConfigureAwait(false),
        _ => await CountryExistsAsync(value, cancellationToken).ConfigureAwait(false),
    };

    private async Task<bool> CountryExistsAsync(object? value, CancellationToken cancellationToken) =>
        ClientAuthInput.CountryId(value) is { } id && await db.Countries.AnyAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false);

    private Task<Country> FindCountryAsync(object? value, CancellationToken cancellationToken)
    {
        var id = ClientAuthInput.CountryId(value);
        return db.Countries.FirstAsync(c => c.Id == id, cancellationToken);
    }

    /// <summary>
    /// <c>$user-&gt;devices()-&gt;firstOrCreate($request-&gt;only(['device_token', 'type']))</c> on a schema where a device token
    /// is unique: the token's row is (re)assigned to this user (S-026 decision 2). No token sent = the user already has a
    /// device (the rules require one otherwise), which Laravel's <c>firstOrCreate([])</c> finds.
    /// </summary>
    private async Task DeviceAsync(long userId, OverlayValidationData input, CancellationToken cancellationToken)
    {
        if (input.Value("device_token") is not { } sent)
        {
            return;
        }

        var token = PhpInput.Text(sent);
        var type = input.Value("type") is { } given ? PhpInput.Text(given) : null;
        var device = await db.Devices.FirstOrDefaultAsync(d => d.DeviceToken == token, cancellationToken).ConfigureAwait(false);
        if (device is null)
        {
            db.Devices.Add(new Device { UserId = userId, DeviceToken = token, Type = type ?? "" });
            return;
        }

        device.UserId = userId;
        device.Type = type ?? device.Type;
    }

    /// <summary><c>favGuestAndUser</c> + <c>addGuestDataToUserCart</c> when a guest_token is sent.</summary>
    private async Task MergeGuestAsync(long userId, OverlayValidationData input, CancellationToken cancellationToken)
    {
        if (input.Value("guest_token") is not { } raw || !PhpInput.Truthy(raw))
        {
            return;
        }

        var guest = PhpInput.Text(raw);
        foreach (var favourite in await db.Favourites.Where(f => f.GuestToken == guest && f.UserId == null).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await db.Favourites.AnyAsync(f => f.ProviderListingVariantId == favourite.ProviderListingVariantId && f.UserId == userId && f.GuestToken == null, cancellationToken).ConfigureAwait(false))
            {
                db.Favourites.Remove(favourite);
            }
            else
            {
                favourite.GuestToken = null;
                favourite.UserId = userId;
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var guestCart = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.GuestToken == guest && c.UserId == null, cancellationToken).ConfigureAwait(false);
        if (guestCart is null)
        {
            return;
        }

        var userCart = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == userId && c.GuestToken == null, cancellationToken).ConfigureAwait(false);
        if (userCart is null)
        {
            db.Carts.Add(userCart = new Cart { UserId = userId });
        }

        // Laravel keeps carts.provider_id; here a cart's provider is its items' provider (an empty cart has none).
        var guestProvider = await CartProviderAsync(guestCart, cancellationToken).ConfigureAwait(false);
        var userProvider = await CartProviderAsync(userCart, cancellationToken).ConfigureAwait(false);
        if (userProvider is null || userProvider == guestProvider)
        {
            var stock = await db.ProviderListingVariants.Where(v => guestCart.Items.Select(i => i.ProviderListingVariantId).Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, v => v.Quantity, cancellationToken).ConfigureAwait(false);
            foreach (var item in guestCart.Items.ToList())
            {
                var mine = userCart.Items.FirstOrDefault(i => i.ProviderListingVariantId == item.ProviderListingVariantId);
                if (mine is null)
                {
                    userCart.Items.Add(mine = new CartItem { ProviderListingVariantId = item.ProviderListingVariantId });
                }

                mine.Quantity = Math.Min(item.Quantity + mine.Quantity, stock.GetValueOrDefault(item.ProviderListingVariantId));
            }
        }

        db.Carts.Remove(guestCart);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<long?> CartProviderAsync(Cart cart, CancellationToken cancellationToken)
    {
        if (cart.Items.Count == 0)
        {
            return null;
        }

        var variant = cart.Items.OrderBy(i => i.Id).First().ProviderListingVariantId;
        return await db.ProviderListingVariants.Where(v => v.Id == variant)
            .Join(db.ProviderListings, v => v.ProviderListingId, l => l.Id, (_, l) => (long?)l.ProviderUserId)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>1111, or <c>mt_rand(1111, 9999)</c> when <c>setting('use_sms_service') == 'enable'</c>.</summary>
    private async Task<long> NewCodeAsync(CancellationToken cancellationToken) =>
        await SmsEnabledAsync(cancellationToken).ConfigureAwait(false) ? RandomNumberGenerator.GetInt32(1111, 10000) : 1111;

    private async Task<bool> SmsEnabledAsync(CancellationToken cancellationToken) =>
        Equals(await settings.GetAsync("use_sms_service", "", cancellationToken).ConfigureAwait(false), "enable");

    /// <summary>A coordinate as FLOAT(8,4) keeps it (null when not sent; the rules guarantee a number otherwise).</summary>
    private static double? Coordinate(object? value) =>
        value is null ? null : Math.Round(double.Parse(PhpInput.Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), 4);
}
