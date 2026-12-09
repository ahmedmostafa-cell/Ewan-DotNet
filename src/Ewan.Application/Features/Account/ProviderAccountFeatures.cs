using System.Globalization;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Account;

/// <summary><c>countValues</c>: all notifications and the provider's pending orders.</summary>
public sealed record ProviderCounts(long UserId) : IRequest<(long Notifications, long NewOrders)>;

/// <summary><c>updateProfile</c>: the updated account (the endpoint mints the token).</summary>
public sealed record UpdateProviderProfile(long UserId, IValidationData Input, string Locale) : IRequest<User>;

/// <summary><c>updateProviderData</c>: the updated store.</summary>
public sealed record UpdateProviderStore(long UserId, IValidationData Input, string Locale) : IRequest<Provider>;

/// <summary>
/// origin/release <c>Api/Provider/User/UserController</c> (S-029): the routes that differ from the client controller. The
/// language, notification toggle, password, verify-phone and delete routes reuse the client handlers (same rules and
/// writes); add-phone passes the provider account type.
/// </summary>
public sealed class ProviderAccountHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<ProviderCounts, (long Notifications, long NewOrders)>,
    IRequestHandler<UpdateProviderProfile, User>,
    IRequestHandler<UpdateProviderStore, Provider>
{
    public async ValueTask<(long Notifications, long NewOrders)> Handle(ProviderCounts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var notifications = await db.Notifications.LongCountAsync(n => n.UserId == request.UserId, cancellationToken).ConfigureAwait(false);
        var orders = await db.Orders.LongCountAsync(o => o.ProviderUserId == request.UserId && o.Status == "pending", cancellationToken).ConfigureAwait(false);
        return (notifications, orders);
    }

    public async ValueTask<User> Handle(UpdateProviderProfile request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var input = new OverlayValidationData(request.Input, overlay);

        // phone_code is NOT derived here (commented out in Laravel): the rule uses the sent code, else the country's.
        var sentCode = input.Value("phone_code") is { } sent ? PhpInput.Text(sent) : null;
        var ruleCode = sentCode ?? await ClientAuthInput.PhoneCodeAsync(db, input, cancellationToken).ConfigureAwait(false);
        var phone = input.Value("phone") is { } given ? PhpInput.Text(given) : null;
        await LaravelValidator.ValidateAsync(input,
        [
            new("full_name", "nullable|string|between:3,250"),
            new("email", @"nullable|email|regex:/^\S+@\S+\.\S+$/|unique"),
            new("category_id", "nullable|array"),
            new("category_id.*", "nullable|exists:categories,id"),
            new("phone_code", "nullable|string"),
            new("phone", $"nullable|numeric|phone_number_by_country:{ruleCode}|unique"),
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("country_id", "nullable|exists:countries,id,deleted_at,NULL"),
            new("device_token", "nullable"),
            new("type", "nullable|in:ios,android,huawei"),
        ], request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) => attribute == "email"
                ? !await db.Users.AnyAsync(u => u.Email == PhpInput.Text(value) && u.Id != request.UserId, ct).ConfigureAwait(false)
                : !await db.Users.AnyAsync(u => u.Phone == phone && u.AccountType == AccountTypes.Provider && u.PhoneCode == sentCode && u.Id != request.UserId, ct)
                    .ConfigureAwait(false),
            exists: (attribute, value, _, ct) => ClientAuthInput.CountryId(value) is not { } id
                ? Task.FromResult(false)
                : attribute == "country_id" ? db.Countries.AnyAsync(c => c.Id == id, ct) : db.Categories.AnyAsync(c => c.Id == id, ct)).ConfigureAwait(false);

        var user = await db.Users.FirstAsync(u => u.Id == request.UserId, cancellationToken).ConfigureAwait(false);
        var oldAvatar = user.AvatarFile;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // $user->update($validated minus country_id): the sent columns only. The connection is not strict, so a sent null
        // reaching a NOT NULL column stores '' (full_name, phone_code, phone).
        if (input.Has("full_name"))
        {
            user.FullName = Text(input.Value("full_name")) ?? "";
        }

        if (input.Has("email"))
        {
            user.Email = Text(input.Value("email"));
        }

        if (input.Has("phone_code"))
        {
            user.PhoneCode = sentCode ?? "";
        }

        if (input.Has("phone"))
        {
            user.Phone = phone ?? "";
        }

        // profile()->updateOrCreate([...], array_only($validated, ['country_id'])): only a sent country changes.
        if (input.Has("country_id"))
        {
            user.CountryId = ClientAuthInput.CountryId(input.Value("country_id"));
        }

        if (input.Value("avatar") is UploadedFileContent avatar)
        {
            user.AvatarFile = uploads.UploadImage(avatar, "user");
        }

        await ClientDevices.FirstOrCreateAsync(db, user.Id, input, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        // UserObserver::saved deletes the replaced avatar file.
        if (oldAvatar is not null && oldAvatar != user.AvatarFile)
        {
            disk.Delete("images/user/" + oldAvatar);
        }

        return user;
    }

    public async ValueTask<Provider> Handle(UpdateProviderStore request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // rules() and getValidatorInstance() read auth()->user()->provider: an account without a store fails (500) first.
        var provider = await db.Providers.FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("the account has no store");
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");

        // phone_code: the sent country's code, else the store's current one.
        var countryId = ClientAuthInput.CountryId(request.Input.Value("country_id"));
        var phoneCode = await db.Countries.Where(c => c.Id == countryId).Select(c => c.PhoneCode).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? provider.PhoneCode;
        overlay["phone_code"] = phoneCode;
        var input = new OverlayValidationData(request.Input, overlay);
        var phone = input.Value("phone") is { } given ? PhpInput.Text(given) : null;

        // Q-01: Laravel's 10–23 refused the 9-digit Saudi store phone sign-up step 2 demands (QC F212); the store phone
        // takes step 2's rule, the digit count of the phone code in effect.
        var phoneDigits = await PhoneDigits.ByCountryLimitAsync(db, phoneCode, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
        [
            new("store_name", "nullable|string|between:3,250"),
            new("image", "nullable|image|mimes:jpg,jpeg,png"),
            new("category_id", "nullable|array"),
            new("category_id.*", "nullable|exists:categories,id"),
            new("country_id", "nullable|exists:countries,id"),
            new("city_id", "nullable|exists:cities,id"),
            new("district_id", "nullable|exists:districts,id"),
            new("location_instruction", "nullable|string|min:2|max:225"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location_description", "nullable|string|min:2|max:225"),
            new("is_open", "nullable|in:0,1"),
            new("email", @"nullable|email|regex:/^\S+@\S+\.\S+$/|unique"),
            new("phone_code", "nullable|string"),
            new("phone", $"nullable|numeric|{phoneDigits}|unique"),
        ], request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) => attribute == "email"
                ? !await db.Providers.AnyAsync(p => p.Email == PhpInput.Text(value) && p.Id != provider.Id, ct).ConfigureAwait(false)
                : !await db.Providers.AnyAsync(p => p.Phone == phone && p.PhoneCode == phoneCode && p.Id != provider.Id, ct).ConfigureAwait(false),
            exists: (attribute, value, _, ct) => ClientAuthInput.CountryId(value) is not { } id
                ? Task.FromResult(false)
                : attribute switch
                {
                    "country_id" => db.Countries.AnyAsync(c => c.Id == id, ct),
                    "city_id" => db.Cities.AnyAsync(c => c.Id == id, ct),
                    "district_id" => db.Districts.AnyAsync(d => d.Id == id, ct),
                    _ => db.Categories.AnyAsync(c => c.Id == id, ct),
                }).ConfigureAwait(false);

        var oldImage = provider.ImageFile;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // $provider->update($validated): the sent columns (phone_code is always present after the rewrite).
        provider.PhoneCode = phoneCode;
        Apply(input, "store_name", v => provider.StoreName = Text(v));
        Apply(input, "country_id", v => provider.CountryId = ClientAuthInput.CountryId(v));
        Apply(input, "city_id", v => provider.CityId = ClientAuthInput.CountryId(v));
        Apply(input, "district_id", v => provider.DistrictId = ClientAuthInput.CountryId(v));
        Apply(input, "location_instruction", v => provider.LocationInstruction = Text(v));
        Apply(input, "lat", v => provider.Lat = Coordinate(v));
        Apply(input, "lng", v => provider.Lng = Coordinate(v));
        Apply(input, "location_description", v => provider.LocationDescription = Text(v));

        // A sent null reaches the NOT NULL column as 0 on the non-strict connection.
        Apply(input, "is_open", v => provider.IsOpen = Text(v) == "1");
        Apply(input, "email", v => provider.Email = Text(v));
        Apply(input, "phone", _ => provider.Phone = phone);
        if (input.Value("image") is UploadedFileContent image)
        {
            provider.ImageFile = uploads.UploadImage(image, "providers");
        }

        // `$request->category_id != null`: a sent non-empty list replaces every link — the chosen ids (category_provider
        // sync) and their parents (provider_categories, deleted then re-created). An absent, null or empty list expands to
        // nothing (anything else failed the array rule).
        var ids = input.Expand("category_id.*").Select(k => ClientAuthInput.CountryId(input.Value(k))).OfType<long>().ToList();
        if (ids.Count > 0)
        {
            var parents = await db.Categories.Where(c => ids.Contains(c.Id) && c.ParentId != null).Select(c => c.ParentId!.Value).ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            await db.ProviderCategories.Where(pc => pc.ProviderUserId == request.UserId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            db.ProviderCategories.AddRange(ids.Concat(parents).Distinct().Select(id => new ProviderCategory { ProviderUserId = request.UserId, CategoryId = id }));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        // ProviderObserver::saved deletes the replaced image.
        if (oldImage is not null && oldImage != provider.ImageFile)
        {
            disk.Delete("images/providers/" + oldImage);
        }

        return provider;
    }

    private static void Apply(OverlayValidationData input, string key, Action<object?> write)
    {
        if (input.Has(key))
        {
            write(input.Value(key));
        }
    }

    private static string? Text(object? value) => value is null ? null : PhpInput.Text(value);

    /// <summary>FLOAT(8,4).</summary>
    private static decimal? Coordinate(object? value) =>
        value is null ? null : Math.Round(decimal.Parse(PhpInput.Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), 4);
}
