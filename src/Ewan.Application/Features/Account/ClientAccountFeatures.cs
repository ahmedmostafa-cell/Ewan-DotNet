using System.Globalization;
using Ewan.Application.Features.Auth;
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

namespace Ewan.Application.Features.Account;

/// <summary><c>updateLang</c>.</summary>
public sealed record UpdateClientLocale(long UserId, IValidationData Input, string Locale) : IRequest;

/// <summary>
/// <c>POST contributor/fcm_update</c> (approved route addition, Q-03, QC F122): the Flutter app sends its refreshed push
/// token (<c>type</c>, <c>device_token</c>) at start-up; it is recorded as login / profile record a device
/// (<see cref="Auth.ClientDevices"/>). Laravel had no such route, so a refreshed token waited for the next login.
/// </summary>
public sealed record UpdateDeviceToken(long UserId, IValidationData Input, string Locale) : IRequest;

/// <summary><c>isNotification</c>: the new <c>is_allow_notification</c>.</summary>
public sealed record ToggleClientNotifications(long UserId) : IRequest<bool>;

/// <summary><c>countValues</c>.</summary>
public sealed record ClientCounts(long UserId) : IRequest<(long Cart, long Notifications)>;

/// <summary><c>editPassword</c>.</summary>
public sealed record EditClientPassword(long UserId, IValidationData Input, string Locale) : IRequest;

/// <summary><c>updateProfile</c>: the updated user (the endpoint mints the token), or null = Laravel's 422 catch.</summary>
public sealed record UpdateClientProfile(long UserId, IValidationData Input, string Locale) : IRequest<User?>;

/// <summary>
/// <c>addPhone</c> (client and provider controllers): false = 422 <c>phone_used_before</c> when an account of
/// <paramref name="AccountType"/> already holds the phone.
/// </summary>
public sealed record AddClientPhone(long UserId, IValidationData Input, string Locale, string AccountType = AccountTypes.Client) : IRequest<bool>;

/// <summary><c>verifyPhone</c>: false = 422 <c>code_not_true</c>.</summary>
public sealed record VerifyClientPhone(long UserId, IValidationData Input, string Locale) : IRequest<bool>;

/// <summary><c>deleteMyAccount</c>.</summary>
public sealed record DeleteClientAccount(long UserId) : IRequest;

/// <summary>origin/release <c>Api/Client/User/UserController</c> and its FormRequests (S-027).</summary>
public sealed class ClientAccountHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk, TimeProvider clock, OtpCodes otp, ISmsSender sms, ISettings settings) :
    IRequestHandler<UpdateClientLocale>,
    IRequestHandler<UpdateDeviceToken>,
    IRequestHandler<ToggleClientNotifications, bool>,
    IRequestHandler<ClientCounts, (long Cart, long Notifications)>,
    IRequestHandler<EditClientPassword>,
    IRequestHandler<UpdateClientProfile, User?>,
    IRequestHandler<AddClientPhone, bool>,
    IRequestHandler<VerifyClientPhone, bool>,
    IRequestHandler<DeleteClientAccount>
{
    public async ValueTask<Unit> Handle(UpdateClientLocale request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input, [new("locale", "required|in:ar,en")], request.Locale, cancellationToken).ConfigureAwait(false);
        var user = await UserAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        user.Locale = PhpInput.Text(request.Input.Value("locale"));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(UpdateDeviceToken request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input,
        [
            new("device_token", "required|string|max:255"),
            new("type", "required|in:ios,android,huawei"),
        ], request.Locale, cancellationToken).ConfigureAwait(false);
        await ClientDevices.FirstOrCreateAsync(db, request.UserId, request.Input, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<bool> Handle(ToggleClientNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await UserAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        user.IsAllowNotification = !user.IsAllowNotification;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return user.IsAllowNotification;
    }

    public async ValueTask<(long Cart, long Notifications)> Handle(ClientCounts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // $user->cart is a hasOne: the first cart of the user.
        var cart = await db.Carts.Where(c => c.UserId == request.UserId).OrderBy(c => c.Id).Select(c => (long?)c.Items.Sum(i => i.Quantity))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var notifications = await db.Notifications.LongCountAsync(n => n.UserId == request.UserId, cancellationToken).ConfigureAwait(false);
        return (cart ?? 0, notifications);
    }

    public async ValueTask<Unit> Handle(EditClientPassword request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await UserAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(request.Input,
        [
            new("old_password", "required|min:6|custom"),
            new("password", "required|min:6|regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/"),
        ], request.Locale, cancellationToken,
            custom: (_, value, _) => Task.FromResult(LaravelPasswordHasher.Check(PhpInput.Text(value), user.Password)
                ? null
                : Localization.LaravelTranslator.Default.Get("api.auth.the_old_password_is_incorrect", request.Locale))).ConfigureAwait(false);

        user.Password = LaravelPasswordHasher.Hash(PhpInput.Text(request.Input.Value("password")));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<User?> Handle(UpdateClientProfile request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input,
        [
            new("full_name", "nullable|string|between:3,250"),
            new("email", @"nullable|email|regex:/^\S+@\S+\.\S+$/|unique"),
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location_description", "nullable|string|between:3,250"),
            new("device_token", "nullable"),
            new("type", "nullable|in:ios,android,huawei"),
            new("profile_data", "nullable"),
        ], request.Locale, cancellationToken,
            unique: async (_, value, _, ct) => !await db.Users.AnyAsync(u => u.Email == PhpInput.Text(value) && u.Id != request.UserId, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        var user = await UserAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        var oldAvatar = user.AvatarFile;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // $user->update($validated): only the sent keys; a sent null clears a nullable column.
            if (input.Has("full_name"))
            {
                user.FullName = input.Value("full_name") is { } name ? PhpInput.Text(name) : "";
            }

            if (input.Has("email"))
            {
                user.Email = input.Value("email") is { } email ? PhpInput.Text(email) : null;
            }

            // profile()->updateOrCreate(profile_data): always runs, so an absent coordinate becomes NULL.
            user.Lat = Coordinate(ProfileValue(input.Value("lat")));
            user.Lng = Coordinate(ProfileValue(input.Value("lng")));
            user.LocationDescription = input.Value("location_description") is { } description ? PhpInput.Text(description) : null;
            if (input.Value("avatar") is UploadedFileContent avatar)
            {
                user.AvatarFile = uploads.UploadImage(avatar, "user");
            }

            await ClientDevices.FirstOrCreateAsync(db, user.Id, input, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        // UserObserver::saved deletes the replaced avatar file.
        if (oldAvatar is not null && oldAvatar != user.AvatarFile)
        {
            disk.Delete("images/user/" + oldAvatar);
        }

        return user;
    }

    public async ValueTask<bool> Handle(AddClientPhone request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (_, phone, phoneCode) = await PhoneInputAsync(request.Input, [], request.Locale, cancellationToken).ConfigureAwait(false);
        if (await db.Users.AnyAsync(u => u.Phone == phone && u.PhoneCode == phoneCode && u.AccountType == request.AccountType, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // UpdatePhone::updateOrCreate({phone, phone_code, added_by_id}, {..., code: 1111}). Q-05 (E5): a new code, stored and sent
        // to the new number when the SMS service is enabled (Laravel stored 1111 and sent nothing).
        var pending = await db.PhoneChangeRequests.FirstOrDefaultAsync(r => r.Phone == phone && r.PhoneCode == phoneCode && r.UserId == request.UserId, cancellationToken)
            .ConfigureAwait(false);
        if (pending is null)
        {
            db.PhoneChangeRequests.Add(pending = new PhoneChangeRequest { UserId = request.UserId, Phone = phone, PhoneCode = phoneCode });
        }

        pending.Code = otp.Next().ToString(CultureInfo.InvariantCulture);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (Equals(await settings.GetAsync("use_sms_service", "", cancellationToken).ConfigureAwait(false), "enable"))
        {
            var text = LaravelTranslator.Default.Get("api.auth.verified_code_is", request.Locale, new Dictionary<string, string> { ["code"] = pending.Code });
            await sms.SendAsync(phone, text, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    public async ValueTask<bool> Handle(VerifyClientPhone request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (input, phone, phoneCode) = await PhoneInputAsync(request.Input, [new("code", "required")], request.Locale, cancellationToken).ConfigureAwait(false);
        var code = input.Value("code");
        var candidates = await db.PhoneChangeRequests.Where(r => r.Phone == phone && r.PhoneCode == phoneCode && r.UserId == request.UserId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var pending = candidates.FirstOrDefault(r => ClientAuthInput.SqlEquals(r.Code, code));
        if (pending is null)
        {
            return false;
        }

        var user = await UserAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        user.Phone = phone;
        user.PhoneCode = phoneCode;

        // `if ($country)` always holds: the exists:countries,phone_code rule has already found one.
        user.CountryId = await db.Countries.Where(c => c.PhoneCode == phoneCode).Select(c => c.Id).FirstAsync(cancellationToken).ConfigureAwait(false);

        db.PhoneChangeRequests.Remove(pending);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<Unit> Handle(DeleteClientAccount request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // S-027 decision 1: Laravel hard-deletes the row (FK cascades); the new schema soft-deletes it (the phone and email
        // become free again, the token stops resolving) and removes its devices so no push reaches the phone.
        var user = await UserAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        user.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.Devices.Where(d => d.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary>
    /// AddPhoneRequest / VerifyCodeRequest (client and provider): one leading 0 dropped, then the shared rules. Laravel's
    /// <c>digits_between:10,23</c> refused every 9-digit Saudi number (QC F104); the phone is checked against the sent
    /// phone code's country as client sign-up checks it (Q-01).
    /// </summary>
    private async Task<(IValidationData Input, string Phone, string PhoneCode)> PhoneInputAsync(
        IValidationData raw, List<KeyValuePair<string, string>> extra, string locale, CancellationToken cancellationToken)
    {
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (raw.Value("phone") is { } given && PhpInput.Truthy(given))
        {
            var text = PhpInput.Text(given);
            overlay["phone"] = text.StartsWith('0') ? text[1..] : text;
        }

        var input = new OverlayValidationData(raw, overlay);
        var phoneRule = "required|numeric|" + PhoneDigits.ByCountry(input.Value("phone_code") is { } code ? PhpInput.Text(code) : null);
        await LaravelValidator.ValidateAsync(input,
            [new("phone", phoneRule), new("phone_code", "required|exists:countries,phone_code"), .. extra],
            locale, cancellationToken,
            exists: (_, value, _, ct) => db.Countries.AnyAsync(c => c.PhoneCode == PhpInput.Text(value), ct)).ConfigureAwait(false);
        return (input, PhpInput.Text(input.Value("phone")), PhpInput.Text(input.Value("phone_code")));
    }

    /// <summary>The authenticated user (auth:api already resolved it).</summary>
    private Task<User> UserAsync(long id, CancellationToken cancellationToken) => db.Users.FirstAsync(u => u.Id == id, cancellationToken);

    /// <summary>
    /// EditProfileRequest's <c>isset($v) &amp;&amp; $v != null ? $v : null</c>: PHP compares a string with null as strings (only ""
    /// is null, and the empty-string middleware already made it null), anything else as booleans (a JSON 0 is null). Only the numeric coordinates can carry a non-string past the rules.
    /// </summary>
    private static object? ProfileValue(object? value) => value is string || PhpInput.Truthy(value) ? value : null;

    /// <summary>FLOAT(8,4).</summary>
    private static double? Coordinate(object? value) =>
        value is null ? null : Math.Round(double.Parse(PhpInput.Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), 4);
}
