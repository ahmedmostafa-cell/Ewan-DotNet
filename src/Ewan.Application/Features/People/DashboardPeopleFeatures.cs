using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Identity;
using Ewan.Application.Localization;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.People;

/// <summary>The dashboard list filters shared by the client and provider indexes.</summary>
public sealed record PeopleFilter(string? Keyword, string? CountryId, string? CityId, string? StartDate, string? EndDate, string? Status, int Page)
{
    /// <summary><c>paginate()</c>: Laravel's default page size.</summary>
    public const int PerPage = 15;
}

public sealed record PeoplePage(IReadOnlyList<ClientView> Items, long Total, int Page);

/// <summary><c>Dashboard\Client\ClientResource</c> data: the simple view plus the profile location.</summary>
public sealed record ClientDetail(ClientView View, double? Lat, double? Lng, string? LocationDescription);

public sealed record ClientPageQuery(PeopleFilter Filter) : IRequest<PeoplePage>;

public sealed record AllClients : IRequest<IReadOnlyList<ClientView>>;

public sealed record FindClient(string Id) : IRequest<ClientDetail>;

/// <summary>Store (<see cref="Id"/> null) or update; null when the save fails (Laravel's caught 422).</summary>
public sealed record SaveClient(string? Id, IValidationData Input, string Locale) : IRequest<ClientDetail?>;

public sealed record DeleteClient(string Id) : IRequest<Unit>;

/// <summary>G-06 (B9): ban a client with a reason (<c>ban_reason</c>, required); banning a banned client replaces the reason.</summary>
public sealed record BanClient(string Id, IValidationData Input, string Locale) : IRequest<ClientDetail>;

/// <summary>G-06 (B9): lift a client's ban and clear its reason; a client who is not banned is answered as is.</summary>
public sealed record UnbanClient(string Id) : IRequest<ClientDetail>;

public sealed record ProviderPageQuery(PeopleFilter Filter) : IRequest<PeoplePage>;

public sealed record AllProviders : IRequest<IReadOnlyList<ClientView>>;

public sealed record DeleteProvider(string Id) : IRequest<Unit>;

/// <summary><c>delete_provider_category</c>: false when the account does not exist or has no such parent category link.</summary>
public sealed record DeleteProviderCategory(IValidationData Input) : IRequest<bool>;

/// <summary>
/// origin/release <c>Api/Dashboard/Client/ClientController</c> and the list/delete part of <c>Provider/ProviderController</c>
/// (S-033). The routes that print order or product resources live with the stories that port those resources.
/// </summary>
public sealed class DashboardPeopleHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<ClientPageQuery, PeoplePage>,
    IRequestHandler<AllClients, IReadOnlyList<ClientView>>,
    IRequestHandler<FindClient, ClientDetail>,
    IRequestHandler<SaveClient, ClientDetail?>,
    IRequestHandler<DeleteClient, Unit>,
    IRequestHandler<BanClient, ClientDetail>,
    IRequestHandler<UnbanClient, ClientDetail>,
    IRequestHandler<ProviderPageQuery, PeoplePage>,
    IRequestHandler<AllProviders, IReadOnlyList<ClientView>>,
    IRequestHandler<DeleteProvider, Unit>,
    IRequestHandler<DeleteProviderCategory, bool>
{
    private const string PasswordRegex = "regex:/^(?=.*?[A-Z])(?=.*?[a-z])(?=.*?[0-9])(?=.*?[#?!@$%^&*-]).{8,}$/";

    public async ValueTask<PeoplePage> Handle(ClientPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = request.Filter;
        var query = Filtered(Clients(), f);
        if (PhpInput.Truthy(f.CountryId))
        {
            var country = PhpInput.IntVal(f.CountryId);
            query = query.Where(u => u.CountryId == country);
        }

        return await PageAsync(query, f.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<ClientView>> Handle(AllClients request, CancellationToken cancellationToken) =>
        await ViewsAsync(await Latest(Clients()).ToListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async ValueTask<ClientDetail> Handle(FindClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DetailAsync(await ClientAsync(request.Id, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ClientDetail?> Handle(SaveClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var input = new OverlayValidationData(request.Input, overlay);
        var store = request.Id is null;
        var required = store ? "required" : "nullable";

        // PhoneNumberByCountry($this->phone_code, $this->country_id): the sent code, else the sent country's.
        var sentCode = input.Value("phone_code") is { } sent ? PhpInput.Text(sent) : null;
        var ruleCode = sentCode ?? await ClientAuthInput.PhoneCodeAsync(db, input, cancellationToken).ConfigureAwait(false);
        var routeId = store ? (long?)null : PhpInput.IntVal(request.Id);
        await LaravelValidator.ValidateAsync(input,
        [
            new("full_name", required + "|string|between:3,250"),
            new("password", required + "|min:6|" + PasswordRegex),
            new("email", store ? @"required|email|max:255|regex:/^\S+@\S+\.\S+$/|unique" : @"nullable|email|regex:/^\S+@\S+\.\S+$/|unique"),
            new("phone_code", "nullable|string"),
            new("phone", $"{required}|numeric|phone_number_by_country:{ruleCode}|unique"),
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("country_id", required + "|exists"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location_description", "nullable|string|between:3,250"),
            new("is_active", required + "|in:0,1"),
        ], request.Locale, cancellationToken,
            // store: unique:users,email,NULL,id,deleted_at,NULL; update: unique:users,email,<client> (deleted rows count);
            // phone: unique:users,phone,<client or NULL>,id,phone_code,<phone_code> (deleted rows count).
            unique: (attribute, value, _, ct) =>
            {
                var text = PhpInput.Text(value);
                var code = sentCode ?? "";
                return attribute == "email"
                    ? store
                        ? NotTakenAsync(db.Users, u => u.Email == text, ct)
                        : NotTakenAsync(db.Users.IgnoreQueryFilters(), u => u.Email == text && u.Id != routeId, ct)
                    : NotTakenAsync(db.Users.IgnoreQueryFilters(), u => u.Phone == text && u.PhoneCode == code && u.Id != routeId, ct);
            },
            exists: (_, value, _, ct) =>
            {
                var id = PhpInput.IntVal(value);
                return db.Countries.AnyAsync(c => c.Id == id, ct);
            },
            messages: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["password.regex"] = LaravelTranslator.Default.Get("dashboard.user.password_regex", request.Locale),
            }).ConfigureAwait(false);

        User user;
        if (store)
        {
            user = new User { AccountType = AccountTypes.Client };
            db.Users.Add(user);
        }
        else
        {
            user = await Clients().FirstOrDefaultAsync(u => u.Id == routeId, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        }

        // $request->safe()->except(['avatar', 'profile_date']): the sent keys only.
        if (input.Has("full_name"))
        {
            user.FullName = PhpInput.Text(input.Value("full_name"));
        }

        if (PhpInput.Truthy(input.Value("password")))
        {
            user.Password = LaravelPasswordHasher.Hash(PhpInput.Text(input.Value("password")));
        }

        if (input.Has("email"))
        {
            user.Email = input.Value("email") is { } email ? PhpInput.Text(email) : null;
        }

        if (input.Has("phone_code"))
        {
            user.PhoneCode = sentCode ?? "";
        }

        if (input.Has("phone") && input.Value("phone") is { } phone)
        {
            user.Phone = PhpInput.Text(phone);
        }

        if (input.Has("is_active") && input.Value("is_active") is { } active)
        {
            user.IsActive = PhpInput.Text(active) == "1";
        }

        // profile_date: S-033 decision 2 — an update keeps the location fields it did not send (Laravel nulled them).
        if (store || input.Has("country_id"))
        {
            user.CountryId = ClientAuthInput.CountryId(input.Value("country_id"));
        }

        if (store || input.Has("lat"))
        {
            user.Lat = Coordinate(input.Value("lat"));
        }

        if (store || input.Has("lng"))
        {
            user.Lng = Coordinate(input.Value("lng"));
        }

        if (store || input.Has("location_description"))
        {
            user.LocationDescription = input.Value("location_description") is { } description ? PhpInput.Text(description) : null;
        }

        // S-033 decision 3: the uploaded avatar is kept (Laravel's except(['avatar']) dropped it).
        var oldAvatar = user.AvatarFile;
        if (input.Value("avatar") is UploadedFileContent avatar)
        {
            user.AvatarFile = uploads.UploadImage(avatar, "user");
        }

        try
        {
            await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (store)
            {
                db.Wallets.Add(new Wallet { UserId = user.Id });
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // The schema's per-type uniqueness can refuse what the rules let through: Laravel's catch answers 422.
            return null;
        }

        if (oldAvatar is not null && oldAvatar != user.AvatarFile)
        {
            disk.Delete("images/user/" + oldAvatar);
        }

        return await DetailAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Unit> Handle(DeleteClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await SoftDeleteAsync(await ClientAsync(request.Id, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<ClientDetail> Handle(BanClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await ClientAsync(request.Id, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(request.Input, [new("ban_reason", "required|string|between:3,250")], request.Locale, cancellationToken).ConfigureAwait(false);
        return await StandingAsync(user, banned: true, PhpInput.Text(request.Input.Value("ban_reason")), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ClientDetail> Handle(UnbanClient request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await ClientAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return await StandingAsync(user, banned: false, null, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<PeoplePage> Handle(ProviderPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = request.Filter;

        // whereHas('provider', country_id / city_id on the store).
        var stores = db.Providers.AsQueryable();
        if (PhpInput.Truthy(f.CountryId))
        {
            var country = PhpInput.IntVal(f.CountryId);
            stores = stores.Where(p => p.CountryId == country);
        }

        if (PhpInput.Truthy(f.CityId))
        {
            var city = PhpInput.IntVal(f.CityId);
            stores = stores.Where(p => p.CityId == city);
        }

        var query = Filtered(Providers().Where(u => stores.Any(p => p.UserId == u.Id)), f);
        return await PageAsync(query, f.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<ClientView>> Handle(AllProviders request, CancellationToken cancellationToken) =>
        await ViewsAsync(await Latest(Providers()).ToListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async ValueTask<Unit> Handle(DeleteProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.Id);
        var user = await Providers().FirstOrDefaultAsync(u => u.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        await SoftDeleteAsync(user, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<bool> Handle(DeleteProviderCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = PhpInput.IntVal(request.Input.Value("user_id"));

        // Laravel read a property of null (500) for an unknown account; G-09 decision 1 refuses it like a missing link (422 fail).
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        // provider_categories held the parent links; on the one-table schema those are the account's root categories (S-028 decision 4).
        var categoryId = PhpInput.IntVal(request.Input.Value("category_id"));
        var link = await db.ProviderCategories
            .Where(pc => pc.ProviderUserId == user.Id && pc.CategoryId == categoryId && db.Categories.Any(c => c.Id == pc.CategoryId && c.ParentId == null))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return false;
        }

        db.ProviderCategories.Remove(link);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private IQueryable<User> Clients() => db.Users.Where(u => u.AccountType == AccountTypes.Client);

    private IQueryable<User> Providers() => db.Users.Where(u => u.AccountType == AccountTypes.Provider);

    private static IQueryable<User> Latest(IQueryable<User> query) => query.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id);

    /// <summary>keyword (grouped LIKE), start_date + end_date (whereBetween created_at), status active / not_active.</summary>
    private static IQueryable<User> Filtered(IQueryable<User> query, PeopleFilter f)
    {
        if (PhpInput.Truthy(f.Keyword))
        {
            var keyword = f.Keyword!;
            query = query.Where(u => u.FullName.Contains(keyword) || (u.Email != null && u.Email.Contains(keyword)) || u.Phone.Contains(keyword));
        }

        if (PhpInput.Truthy(f.StartDate) && PhpInput.Truthy(f.EndDate))
        {
            // MySQL compares the datetime with each string as a date-time ('2025-01-31' is that day's midnight); an
            // unreadable bound matches nothing.
            if (Bound(f.StartDate!) is { } start && Bound(f.EndDate!) is { } end)
            {
                query = query.Where(u => u.CreatedAt >= start && u.CreatedAt <= end);
            }
            else
            {
                query = query.Where(u => false);
            }
        }

        return f.Status switch
        {
            "active" => query.Where(u => u.IsActive),
            "not_active" => query.Where(u => !u.IsActive),
            _ => query,
        };
    }

    private static DateTime? Bound(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;

    private async Task<PeoplePage> PageAsync(IQueryable<User> query, int page, CancellationToken cancellationToken)
    {
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var users = await Latest(query).Skip((page - 1) * PeopleFilter.PerPage).Take(PeopleFilter.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PeoplePage(await ViewsAsync(users, cancellationToken).ConfigureAwait(false), total, page);
    }

    private async Task<User> ClientAsync(string id, CancellationToken cancellationToken)
    {
        var key = PhpInput.IntVal(id);
        return await Clients().FirstOrDefaultAsync(u => u.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
    }

    /// <summary>
    /// G-06: the ban flag and its reason change together. The ban takes effect on the client's next request
    /// (<see cref="AccountStanding"/>, Q-02), so no token is revoked here.
    /// </summary>
    private async Task<ClientDetail> StandingAsync(User user, bool banned, string? reason, CancellationToken cancellationToken)
    {
        user.IsBanned = banned;
        user.BanReason = reason;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(user, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>SoftDeletes: the account becomes a guest (FE-2).</summary>
    private async Task SoftDeleteAsync(User user, CancellationToken cancellationToken)
    {
        user.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<ClientDetail> DetailAsync(User user, CancellationToken cancellationToken) =>
        new((await ViewsAsync([user], cancellationToken).ConfigureAwait(false))[0], user.Lat, user.Lng, user.LocationDescription);

    private Task<IReadOnlyList<ClientView>> ViewsAsync(IReadOnlyList<User> users, CancellationToken cancellationToken) =>
        PeopleViews.LoadAsync(db, users, cancellationToken);

    private static async Task<bool> NotTakenAsync(IQueryable<User> users, System.Linq.Expressions.Expression<Func<User, bool>> taken, CancellationToken cancellationToken) =>
        !await users.AnyAsync(taken, cancellationToken).ConfigureAwait(false);

    /// <summary><c>profiles.lat/lng</c> are FLOAT(8,4).</summary>
    private static double? Coordinate(object? value) =>
        value is null ? null : Math.Round(double.Parse(PhpInput.Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), 4);
}
