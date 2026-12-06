using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Cities;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.Products;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.People;

/// <summary>
/// <c>Dashboard/Provider/ProviderResource</c> data: the account row, its store with country/city/district, the products it
/// lists, and the categories the resource prints (<see cref="Categories"/>: <c>category_provider</c> of the request's
/// <c>provider_id</c>, else of the authenticated user — Laravel's choice).
/// </summary>
public sealed record DashboardProviderView(
    ClientView User, Provider? Store, CountryView? StoreCountry, CityView? City, DistrictView? District, ProductPage Products, IReadOnlyList<CategoryNode> Categories);

/// <summary><c>provider/{id}</c>: <see cref="ProviderId"/> is the query's <c>provider_id</c>.</summary>
public sealed record FindDashboardProvider(string Id, object? ProviderId, long AuthUserId) : IRequest<DashboardProviderView>;

/// <summary><c>provider_products/{id}</c>: the products the provider lists, newest first, 15 per page.</summary>
public sealed record DashboardProviderProducts(string Id, object? Keyword, int Page) : IRequest<ProductPage>;

/// <summary>Store (<see cref="Id"/> null) or update; null = Laravel's caught 422.</summary>
public sealed record SaveDashboardProvider(string? Id, IValidationData Input, string Locale, long AuthUserId) : IRequest<DashboardProviderView?>;

/// <summary>origin/release <c>Api/Dashboard/Provider/ProviderController</c> show/products/store/update (S-036; moved from S-033/S-034).</summary>
public sealed class DashboardProviderHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<FindDashboardProvider, DashboardProviderView>,
    IRequestHandler<DashboardProviderProducts, ProductPage>,
    IRequestHandler<SaveDashboardProvider, DashboardProviderView?>
{
    /// <summary><c>paginate()</c>.</summary>
    public const int PerPage = 15;

    private const string PasswordRegex = "regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/";

    public async ValueTask<DashboardProviderView> Handle(FindDashboardProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await ProviderAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return await ViewAsync(user, request.ProviderId, request.AuthUserId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ProductPage> Handle(DashboardProviderProducts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await ProviderAsync(request.Id, cancellationToken).ConfigureAwait(false);
        var query = db.Products.AsNoTracking().Where(p => db.ProviderListings.Any(l => l.ProductId == p.Id && l.ProviderUserId == user.Id));
        if (PhpInput.Truthy(request.Keyword))
        {
            // S-036 decision 9: Laravel passed 'like' as the value (the keyword as the locale), so nothing ever matched.
            var keyword = PhpInput.Text(request.Keyword);
            query = query.Where(p => p.Translations.Any(t => (t.Name != null && t.Name.Contains(keyword)) || (t.Desc != null && t.Desc.Contains(keyword))));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Select(p => p.Id)
            .Skip((request.Page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ProductsAsync(ids, total, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardProviderView?> Handle(SaveDashboardProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var update = request.Id is not null;

        // S-036 decision 8: an unknown provider answers 404 (Laravel read the store of null, a 500).
        User? user = null;
        Provider? store = null;
        if (update)
        {
            user = await ProviderAsync(request.Id!, cancellationToken).ConfigureAwait(false);
            store = await db.Providers.FirstOrDefaultAsync(p => p.UserId == user.Id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        }

        // getValidatorInstance: phone normalised; phone_code and provider_phone_code from the countries sent.
        var raw = request.Input;
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, raw, "phone");
        var phoneCode = await ClientAuthInput.PhoneCodeAsync(db, raw, cancellationToken).ConfigureAwait(false);
        overlay["phone_code"] = phoneCode;
        var providerCountry = ClientAuthInput.CountryId(raw.Value("provider_country_id"));
        var providerPhoneCode = (providerCountry is { } country
            ? await db.Countries.Where(c => c.Id == country).Select(c => c.PhoneCode).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null) ?? store?.PhoneCode;
        overlay["provider_phone_code"] = providerPhoneCode;
        var input = new OverlayValidationData(raw, overlay);

        // $phone_limit: the phone code's country's limit, else 9.
        var limit = phoneCode is null
            ? "9"
            : (await db.Countries.Where(c => c.PhoneCode == phoneCode).OrderBy(c => c.Id).Select(c => c.PhoneNumberLimit).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false))
                ?.ToString(CultureInfo.InvariantCulture) ?? "";
        var required = update ? "nullable" : "required";
        var email = update ? @"nullable|email|regex:/^\S+@\S+\.\S+$/|unique:users" : @"required|email|max:255|regex:/^\S+@\S+\.\S+$/|unique:users";
        var storeEmail = (update ? "nullable" : "required") + @"|email|max:255|regex:/^\S+@\S+\.\S+$/|unique:providers";
        await LaravelValidator.ValidateAsync(input,
        [
            new("full_name", required + "|string|between:3,250"),
            new("password", required + "|min:6|" + PasswordRegex),
            new("email", email),
            new("phone_code", "nullable|string"),
            new("phone", $"{required}|numeric|digits:{limit}|unique:users"),
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("country_id", required + "|exists:countries"),
            new("profile_date", "nullable"),
            new("is_active", required + "|in:0,1"),
            new("store_name", required + "|string|between:3,250"),
            new("image", "nullable|image|mimes:jpg,jpeg,png"),
            new("category_ids", "required|array"),
            new("category_ids.*", "required|exists:categories"),
            new("provider_country_id", required + "|exists:countries"),
            new("city_id", required + "|exists:cities"),
            new("district_id", required + "|exists:districts"),
            new("location_instruction", required + "|string|min:2|max:225"),
            new("lat", required + "|numeric"),
            new("lng", required + "|numeric"),
            new("location_description", required + "|string|min:2|max:225"),
            new("is_open", required + "|in:0,1"),
            new("provider_email", storeEmail),
            new("provider_phone_code", "nullable|string"),
            new("provider_phone", $"{required}|numeric|digits:{limit}|unique:providers"),
        ], request.Locale, cancellationToken,
            unique: (attribute, value, parameters, ct) => FreeAsync(attribute, parameters[0], PhpInput.Text(value), user?.Id, store?.Id, phoneCode, providerPhoneCode, ct),
            exists: (_, value, parameters, ct) => ExistsAsync(parameters[0], value, ct),
            messages: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["password.regex"] = LaravelTranslator.Default.Get("dashboard.user.password_regex", request.Locale),
            }).ConfigureAwait(false);

        if (user is null)
        {
            user = new User { AccountType = AccountTypes.Provider };
            store = new Provider { User = user, RegisterCompleteStep = 2 };
            db.Users.Add(user);
            db.Providers.Add(store);
        }

        Apply(user, store!, input, update, phoneCode);
        var oldAvatar = user.AvatarFile;
        var oldImage = store!.ImageFile;
        if (input.Value("avatar") is UploadedFileContent avatar)
        {
            // S-036 decision 7: the uploads are kept (Laravel's except(['avatar', 'image']) dropped them).
            user.AvatarFile = uploads.UploadImage(avatar, "user");
        }

        if (input.Value("image") is UploadedFileContent image)
        {
            store.ImageFile = uploads.UploadImage(image, "providers");
        }

        try
        {
            await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (!update)
            {
                db.Wallets.Add(new Wallet { UserId = user.Id });
            }

            var chosen = input.Expand("category_ids.*").Select(k => ClientAuthInput.CountryId(input.Value(k))!.Value).ToList();
            await ProviderAuthHandlers.LinkCategoriesAsync(db, user.Id, chosen, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            return null;
        }

        DeleteReplaced(oldAvatar, user.AvatarFile, "images/user/");
        DeleteReplaced(oldImage, store.ImageFile, "images/providers/");
        return await ViewAsync(user, null, request.AuthUserId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The account and store columns. An update keeps what it does not send, the account's phone code and country
    /// included (S-036 decision 8: Laravel nulled them); the store's phone is <c>provider_phone</c> (decision 7).
    /// </summary>
    private static void Apply(User user, Provider store, OverlayValidationData input, bool update, string? phoneCode)
    {
        if (Sent(input, "full_name") is { } fullName)
        {
            user.FullName = fullName;
        }

        if (PhpInput.Truthy(input.Value("password")))
        {
            user.Password = LaravelPasswordHasher.Hash(PhpInput.Text(input.Value("password")));
        }

        if (Sent(input, "email") is { } email)
        {
            user.Email = email;
        }

        if (Sent(input, "phone") is { } phone)
        {
            user.Phone = phone;
        }

        if (Sent(input, "is_active") is { } active)
        {
            user.IsActive = active == "1";
        }

        if (!update || input.Value("country_id") is not null)
        {
            // country_id passed exists:countries, so its phone code was found.
            user.PhoneCode = phoneCode!;
            user.CountryId = ClientAuthInput.CountryId(input.Value("country_id"));
        }

        store.StoreName = Sent(input, "store_name") ?? store.StoreName;
        store.CountryId = ClientAuthInput.CountryId(input.Value("provider_country_id")) ?? store.CountryId;
        store.CityId = ClientAuthInput.CountryId(input.Value("city_id")) ?? store.CityId;
        store.DistrictId = ClientAuthInput.CountryId(input.Value("district_id")) ?? store.DistrictId;
        store.LocationInstruction = Sent(input, "location_instruction") ?? store.LocationInstruction;
        store.Lat = Sent(input, "lat") is { } lat ? decimal.Parse(lat.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) : store.Lat;
        store.Lng = Sent(input, "lng") is { } lng ? decimal.Parse(lng.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture) : store.Lng;
        store.LocationDescription = Sent(input, "location_description") ?? store.LocationDescription;
        store.IsOpen = Sent(input, "is_open") is { } open ? open == "1" : store.IsOpen;
        store.Email = Sent(input, "provider_email") ?? store.Email;
        // The overlay already falls back to the store's own code when no provider_country_id is sent.
        store.PhoneCode = Sent(input, "provider_phone_code");
        store.Phone = Sent(input, "provider_phone") ?? store.Phone;
    }

    private static string? Sent(OverlayValidationData input, string key) => input.Value(key) is { } value ? PhpInput.Text(value) : null;

    private void DeleteReplaced(string? old, string? current, string folder)
    {
        if (old is not null && old != current)
        {
            disk.Delete(folder + old);
        }
    }

    /// <summary>
    /// <c>unique:users,email</c> (store: live accounts; update: every other account), <c>unique:users,phone</c> with the
    /// phone code, and the same on <c>providers</c> for the store's email and phone.
    /// </summary>
    private async Task<bool> FreeAsync(string attribute, string table, string value, long? userId, long? storeId, string? phoneCode, string? storePhoneCode,
        CancellationToken cancellationToken)
    {
        if (table == "providers")
        {
            var code = storePhoneCode ?? "";
            return attribute == "provider_email"
                ? !await db.Providers.AnyAsync(p => p.Email == value && p.Id != storeId, cancellationToken).ConfigureAwait(false)
                : !await db.Providers.AnyAsync(p => p.Phone == value && p.PhoneCode == code && p.Id != storeId, cancellationToken).ConfigureAwait(false);
        }

        if (attribute == "email")
        {
            return userId is null
                ? !await db.Users.AnyAsync(u => u.Email == value, cancellationToken).ConfigureAwait(false)
                : !await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == value && u.Id != userId, cancellationToken).ConfigureAwait(false);
        }

        var phone = phoneCode ?? "";
        return !await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == value && u.PhoneCode == phone && u.Id != userId, cancellationToken).ConfigureAwait(false);
    }

    private Task<bool> ExistsAsync(string table, object? value, CancellationToken cancellationToken)
    {
        var id = ClientAuthInput.CountryId(value);
        return table switch
        {
            "countries" => db.Countries.AnyAsync(c => c.Id == id, cancellationToken),
            "categories" => db.Categories.IgnoreQueryFilters().AnyAsync(c => c.Id == id, cancellationToken),
            "cities" => db.Cities.AnyAsync(c => c.Id == id, cancellationToken),
            _ => db.Districts.AnyAsync(d => d.Id == id, cancellationToken),
        };
    }

    /// <summary><c>User::where('user_type', 'provider')-&gt;findOrFail($id)</c>.</summary>
    private async Task<User> ProviderAsync(string id, CancellationToken cancellationToken)
    {
        var key = PhpInput.IntVal(id);
        return await db.Users.FirstOrDefaultAsync(u => u.Id == key && u.AccountType == AccountTypes.Provider, cancellationToken).ConfigureAwait(false)
               ?? throw new ModelNotFoundException();
    }

    private async Task<DashboardProviderView> ViewAsync(User user, object? providerId, long authUserId, CancellationToken cancellationToken)
    {
        var row = (await PeopleViews.LoadAsync(db, [user], cancellationToken).ConfigureAwait(false))[0];
        var store = await db.Providers.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id, cancellationToken).ConfigureAwait(false);
        var country = store?.CountryId is { } countryId
            ? await db.Countries.AsNoTracking().Include(c => c.Translations).Where(c => c.Id == countryId).Select(c => CountryView.From(c)).FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false)
            : null;
        var city = store?.CityId is { } cityId
            ? await db.Cities.AsNoTracking().Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == cityId, cancellationToken).ConfigureAwait(false)
            : null;
        var district = store?.DistrictId is { } districtId
            ? await db.Districts.AsNoTracking().Include(d => d.Translations).FirstOrDefaultAsync(d => d.Id == districtId, cancellationToken).ConfigureAwait(false)
            : null;
        var districtCity = district is null
            ? null
            : await db.Cities.AsNoTracking().Include(c => c.Translations).FirstAsync(c => c.Id == district.CityId, cancellationToken).ConfigureAwait(false);

        var ids = await db.ProviderListings.AsNoTracking().Where(l => l.ProviderUserId == user.Id && db.Products.Any(p => p.Id == l.ProductId))
            .OrderBy(l => l.Id).Select(l => l.ProductId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductsAsync(ids, ids.Count, 1, cancellationToken).ConfigureAwait(false);

        // category_provider of the request's provider_id, else of the authenticated user: the account's non-root rows.
        var owner = providerId is not null && PhpInput.Truthy(providerId) ? PhpInput.IntVal(providerId) : authUserId;
        var linked = await db.ProviderCategories.AsNoTracking().Where(pc => pc.ProviderUserId == owner).Select(pc => pc.CategoryId).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var categories = linked.Select(id => products.Data.Catalog.Find(id)).OfType<CategoryNode>().Where(n => n.ParentId is not null).OrderBy(n => n.Id).ToList();
        return new DashboardProviderView(row, store, country, city is null ? null : CityView.From(city),
            district is null ? null : DistrictView.From(district, CityView.From(districtCity!)), products, categories);
    }

    /// <summary>Provider <c>SimpleProductResource</c> data: the products in the given order.</summary>
    private async Task<ProductPage> ProductsAsync(List<long> ids, long total, int page, CancellationToken cancellationToken)
    {
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var views = await ProductLoader.ProductsAsync(db, ids.Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        return new ProductPage(data, ids.Select(id => views[id]).ToList(), total, page);
    }
}
