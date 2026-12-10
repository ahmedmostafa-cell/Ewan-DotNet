using System.Globalization;
using Ewan.Application.Authorization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Identity;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Staff;

/// <summary>A permission as the role and menu resources print it (titles and category names per locale).</summary>
public sealed record StaffPermissionView(
    long Id, string? FrontRouteName, string BackRouteName, string? Icon, bool IsControl, bool ShowInSideBar, long CategoryId,
    IReadOnlyDictionary<string, string> Titles, IReadOnlyDictionary<string, string> CategoryNames);

public sealed record StaffRoleView(long Id, IReadOnlyDictionary<string, string> Names, IReadOnlyList<StaffPermissionView> Permissions);

/// <summary>
/// A staff account as Laravel saw it (S-030 decision 1): <c>user_type</c> is <c>superadmin</c> for the superadmin role,
/// else <c>admin</c>; the superadmin has no role in Laravel, so <see cref="Role"/> is null for it (decision 2).
/// </summary>
public sealed record StaffView(User User, bool IsSuperAdmin, StaffRoleView? Role)
{
    public string UserType => IsSuperAdmin ? PermissionRules.SuperAdmin : "admin";
}

public enum StaffLoginResult
{
    Failed,
    Inactive,
    Banned,
    Success,
}

public sealed record StaffLoginOutcome(StaffLoginResult Result, StaffView? Staff);

/// <summary><c>Dashboard/Auth/AuthController@login</c>.</summary>
public sealed record LoginStaff(IValidationData Input, string Locale) : IRequest<StaffLoginOutcome>;

/// <summary>The staff account behind a token (profile, permission and menu routes).</summary>
public sealed record FindStaff(long UserId) : IRequest<StaffView>;

/// <summary><c>Dashboard/Profile/ProfileController@update</c>.</summary>
public sealed record UpdateStaffProfile(long UserId, IValidationData Input, string Locale) : IRequest<StaffView>;

/// <summary><c>Dashboard/Profile/ProfileController@changePassword</c>.</summary>
public sealed record ChangeStaffPassword(long UserId, IValidationData Input, string Locale) : IRequest<bool>;

public sealed record ManagerPage(IReadOnlyList<StaffView> Items, long Total, int PerPage, int Page);

/// <summary><c>ManagerController@index</c>: 25 per page, newest first.</summary>
public sealed record ManagerPageQuery(string? Keyword, object? Active, int Page) : IRequest<ManagerPage>
{
    public const int PerPage = 25;
}

/// <summary><c>getManagersWithoutPagination</c>.</summary>
public sealed record AllManagers : IRequest<IReadOnlyList<StaffView>>;

/// <summary><c>ManagerController@show</c>: an admin (not the superadmin), else 404.</summary>
public sealed record FindManager(string Id) : IRequest<StaffView>;

/// <summary>Store (<see cref="RouteManager"/> null) or update: the saved manager, or Laravel's 422 message key.</summary>
public sealed record SaveManager(string? RouteManager, IValidationData Input, string Locale) : IRequest<SaveManagerResult>;

public sealed record SaveManagerResult(StaffView? Saved, string? FailureMessageKey);

/// <summary><c>ManagerController@active</c>: the manager, or the caught exception's message.</summary>
public sealed record ActivateManager(string Id, IValidationData Input, string Locale) : IRequest<(StaffView? Manager, string? Failure)>;

/// <summary><c>ManagerController@destroy</c>.</summary>
public sealed record DeleteManager(string Id) : IRequest<bool>;

/// <summary><c>getMyPermissions</c> / <c>getMyControlPermissions</c>: null when the account has no role.</summary>
public sealed record MyPermissions(long UserId, bool ControlOnly) : IRequest<IReadOnlyList<StaffPermissionView>?>;

public sealed record SideBarCategory(long Id, IReadOnlyDictionary<string, string> Names, string? Key, string? Icon, IReadOnlyList<StaffPermissionView> Permissions);

public sealed record SideBarLabel(IReadOnlyDictionary<string, string> Names, string? Icon, IReadOnlyList<SideBarCategory> Categories);

/// <summary><c>ManagerController@sideBar</c>.</summary>
public sealed record SideBar(long UserId) : IRequest<IReadOnlyList<SideBarLabel>>;

/// <summary><c>Dashboard/User/UserController@index</c>: every client and provider, newest first.</summary>
public sealed record DashboardUsers : IRequest<IReadOnlyList<ClientView>>;

/// <summary>
/// origin/release <c>Api/Dashboard/Auth/AuthController</c>, <c>Profile/ProfileController</c>, <c>Manager/ManagerController</c>
/// and <c>User/UserController</c> (S-030) on the new schema: staff accounts carry one role; Laravel's <c>profiles.lat/lng</c>
/// are the user's own columns; deleting a manager soft-deletes it (S-027 decision 1).
/// </summary>
public sealed class StaffHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk, TimeProvider clock) :
    IRequestHandler<LoginStaff, StaffLoginOutcome>,
    IRequestHandler<FindStaff, StaffView>,
    IRequestHandler<UpdateStaffProfile, StaffView>,
    IRequestHandler<ChangeStaffPassword, bool>,
    IRequestHandler<ManagerPageQuery, ManagerPage>,
    IRequestHandler<AllManagers, IReadOnlyList<StaffView>>,
    IRequestHandler<FindManager, StaffView>,
    IRequestHandler<SaveManager, SaveManagerResult>,
    IRequestHandler<ActivateManager, (StaffView? Manager, string? Failure)>,
    IRequestHandler<DeleteManager, bool>,
    IRequestHandler<MyPermissions, IReadOnlyList<StaffPermissionView>?>,
    IRequestHandler<SideBar, IReadOnlyList<SideBarLabel>>,
    IRequestHandler<DashboardUsers, IReadOnlyList<ClientView>>
{
    private const string NotRegistered = "app/driver.auth.not_registered_try_again";

    public async ValueTask<StaffLoginOutcome> Handle(LoginStaff request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input,
        [
            new("email", "required|exists"),
            new("password", "required"),
        ], request.Locale, cancellationToken,
            exists: (_, value, _, ct) => db.Users.AnyAsync(u => u.Email == PhpInput.Text(value) && u.AccountType == AccountTypes.Staff, ct)).ConfigureAwait(false);

        // auth('api')->attempt(['email', 'password']): the account with that (validated) email, checked against the password.
        var email = PhpInput.Text(input.Value("email"));
        var user = await db.Users.FirstAsync(u => u.Email == email && u.AccountType == AccountTypes.Staff, cancellationToken).ConfigureAwait(false);
        if (!LaravelPasswordHasher.Check(PhpInput.Text(input.Value("password")), user.Password))
        {
            return new StaffLoginOutcome(StaffLoginResult.Failed, null);
        }

        var staff = await ViewAsync(user, cancellationToken).ConfigureAwait(false);
        var result = !user.IsActive ? StaffLoginResult.Inactive : user.IsBanned ? StaffLoginResult.Banned : StaffLoginResult.Success;
        return new StaffLoginOutcome(result, staff);
    }

    public async ValueTask<StaffView> Handle(FindStaff request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == request.UserId, cancellationToken).ConfigureAwait(false);
        return await ViewAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<StaffView> Handle(UpdateStaffProfile request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var input = new OverlayValidationData(request.Input, overlay);

        // PhoneNumberByCountry($this->phone_code, $this->country_id): the sent code, else the sent country's.
        var sentCode = input.Value("phone_code") is { } sent ? PhpInput.Text(sent) : null;
        var ruleCode = sentCode ?? await ClientAuthInput.PhoneCodeAsync(db, input, cancellationToken).ConfigureAwait(false);
        var ownId = request.UserId.ToString(CultureInfo.InvariantCulture);
        await LaravelValidator.ValidateAsync(input,
        [
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("full_name", "required|string|between:2,255"),
            new("password", "nullable|min:6|confirmed"),
            new("phone_code", "nullable|string"),
            new("phone", $"required|numeric|phone_number_by_country:{ruleCode}|unique"),
            // Q-05 (QC F310): Laravel's regex:/(.*)@[a-z]*\.com/i refused every address outside letters-only ".com" domains; the
            // manager rule (email) applies instead.
            new("email", "required|email|unique"),
            new("gender", "required|in:male,female"),
        ], request.Locale, cancellationToken,
            // unique:users,phone,NULL,id,phone_code,<auth id> (sic: the phone code column against the account id);
            // unique:users,email,<auth id>.
            unique: (attribute, value, _, ct) => attribute == "email"
                ? NotTakenAsync(u => u.Email == PhpInput.Text(value) && u.Id != request.UserId, ct)
                : NotTakenAsync(u => u.Phone == PhpInput.Text(value) && u.PhoneCode == ownId, ct)).ConfigureAwait(false);

        var user = await db.Users.FirstAsync(u => u.Id == request.UserId, cancellationToken).ConfigureAwait(false);
        var oldAvatar = user.AvatarFile;
        await using (var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            // $user->update($validated): a sent null phone code stores '' (the column is NOT NULL here; both print "").
            user.FullName = PhpInput.Text(input.Value("full_name"));
            SetPassword(user, input.Value("password"));
            if (input.Has("phone_code"))
            {
                user.PhoneCode = sentCode ?? "";
            }

            user.Phone = PhpInput.Text(input.Value("phone"));
            user.Email = PhpInput.Text(input.Value("email"));
            user.Gender = PhpInput.Text(input.Value("gender"));
            ReplaceAvatar(user, input);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        DeleteReplacedAvatar(oldAvatar, user);
        return await ViewAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(ChangeStaffPassword request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await db.Users.FirstAsync(u => u.Id == request.UserId, cancellationToken).ConfigureAwait(false);

        // current_password:api with the request's own message: trans('dashboard.incorrect_password') has no line (raw key).
        await LaravelValidator.ValidateAsync(request.Input,
        [
            new("password", "required|custom"),
            new("new_password", "required|min:6|confirmed"),
            new("new_password_confirmation", "required|same:new_password"),
        ], request.Locale, cancellationToken,
            custom: (_, value, _) => Task.FromResult(LaravelPasswordHasher.Check(PhpInput.Text(value), user.Password)
                ? null
                : Localization.LaravelTranslator.Default.Get("dashboard.incorrect_password", request.Locale))).ConfigureAwait(false);

        user.Password = LaravelPasswordHasher.Hash(PhpInput.Text(request.Input.Value("new_password")));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<ManagerPage> Handle(ManagerPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Managers();

        // S-030 decision 3: the keyword is grouped (Laravel's ungrouped OR also listed clients and providers).
        if (request.Keyword is { Length: > 0 } keyword && keyword != "0")
        {
            query = query.Where(u => u.FullName.Contains(keyword) || u.Phone.Contains(keyword) || (u.Email != null && u.Email.Contains(keyword)));
        }

        // ->when($request->active, fn => where('is_active', $request->active)): only a truthy value filters; MySQL compares
        // the tinyint with the value as a number.
        if (request.Active is { } active && PhpInput.Truthy(active))
        {
            var number = PhpInput.IntVal(active);
            query = number switch
            {
                1 => query.Where(u => u.IsActive),
                0 => query.Where(u => !u.IsActive),
                _ => query.Where(_ => false),
            };
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var users = await Latest(query).Skip((request.Page - 1) * ManagerPageQuery.PerPage).Take(ManagerPageQuery.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ManagerPage(await ViewsAsync(users, cancellationToken).ConfigureAwait(false), total, ManagerPageQuery.PerPage, request.Page);
    }

    public async ValueTask<IReadOnlyList<StaffView>> Handle(AllManagers request, CancellationToken cancellationToken) =>
        await ViewsAsync(await Latest(Managers()).ToListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public async ValueTask<StaffView> Handle(FindManager request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await FindManagerAsync(request.Id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return await ViewAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<SaveManagerResult> Handle(SaveManager request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var overlay = new Dictionary<string, object?>(StringComparer.Ordinal);
        ClientAuthInput.NormalisePhone(overlay, request.Input, "phone");
        var input = new OverlayValidationData(request.Input, overlay);

        // rules(): a truthy phone_code reads its country's limit (no such country: a property of null, 500); else 9.
        var limit = 9;
        if (input.Value("phone_code") is { } code && PhpInput.Truthy(code))
        {
            var text = PhpInput.Text(code);
            limit = await db.Countries.Where(c => c.PhoneCode == text).Select(c => (int?)c.PhoneNumberLimit).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("no country has phone code " + text);
        }

        var required = request.RouteManager is null ? "required" : "nullable";
        var phoneCodeExtra = request.RouteManager ?? "";
        long? ignoreId = request.RouteManager is null ? null : Key(request.RouteManager);
        await LaravelValidator.ValidateAsync(input,
        [
            new("avatar", "nullable|image|mimes:jpg,jpeg,png"),
            new("full_name", "required|string|between:2,255"),
            new("password", required + "|min:6|confirmed"),
            new("phone_code", "nullable|string|exists"),
            new("phone", $"required|numeric|digits:{limit}|unique"),
            new("email", "required|email|unique"),
            new("is_active", "required|in:0,1"),
            new("gender", "required|in:male,female"),
            new("role_id", "required|exists"),
            new("lat", "nullable|numeric"),
            new("lng", "nullable|numeric"),
            new("location", "nullable|string|between:3,250"),
        ], request.Locale, cancellationToken,
            // unique:users,phone,NULL,id,phone_code,<route manager> (sic) and unique:users,email,<route manager>.
            unique: (attribute, value, _, ct) => attribute == "email"
                ? NotTakenAsync(u => u.Email == PhpInput.Text(value) && u.Id != ignoreId, ct)
                : NotTakenAsync(u => u.Phone == PhpInput.Text(value) && u.PhoneCode == phoneCodeExtra, ct),
            // exists:roles,id — S-030 decision 4: the superadmin role cannot be given to a manager.
            exists: (attribute, value, _, ct) => attribute == "phone_code"
                ? db.Countries.AnyAsync(c => c.PhoneCode == PhpInput.Text(value), ct)
                : ClientAuthInput.CountryId(value) is { } roleId
                    ? db.Roles.AnyAsync(r => r.Id == roleId && r.Slug != PermissionRules.SuperAdmin, ct)
                    : Task.FromResult(false)).ConfigureAwait(false);

        User user;
        if (request.RouteManager is null)
        {
            user = new User { AccountType = AccountTypes.Staff, IsBanned = false };
            db.Users.Add(user);
        }
        else
        {
            // findOrFail inside the try: a missing id answers the caught 422; a non-admin the "not store" message.
            var found = await db.Users.FirstOrDefaultAsync(u => u.Id == ignoreId, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                return new SaveManagerResult(null, NotRegistered);
            }

            if (!await IsManagerAsync(found, cancellationToken).ConfigureAwait(false))
            {
                return new SaveManagerResult(null, "dashboard.messages.this_user_not_store");
            }

            user = found;
        }

        var oldAvatar = user.AvatarFile;
        user.FullName = PhpInput.Text(input.Value("full_name"));
        SetPassword(user, input.Value("password"));
        if (input.Has("phone_code"))
        {
            user.PhoneCode = input.Value("phone_code") is { } sentCode ? PhpInput.Text(sentCode) : "";
        }

        user.Phone = PhpInput.Text(input.Value("phone"));
        user.Email = PhpInput.Text(input.Value("email"));
        user.IsActive = PhpInput.Text(input.Value("is_active")) == "1";
        user.Gender = PhpInput.Text(input.Value("gender"));
        user.RoleId = ClientAuthInput.CountryId(input.Value("role_id"));

        // profile_date: lat/lng are always written (null when not sent); location has no column.
        user.Lat = Coordinate(input.Value("lat"));
        user.Lng = Coordinate(input.Value("lng"));
        ReplaceAvatar(user, input);
        try
        {
            await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // S-030 decision 5: the schema's per-type phone uniqueness lands in Laravel's catch.
            return new SaveManagerResult(null, NotRegistered);
        }

        DeleteReplacedAvatar(oldAvatar, user);
        return new SaveManagerResult(await ViewAsync(user, cancellationToken).ConfigureAwait(false), null);
    }

    public async ValueTask<(StaffView? Manager, string? Failure)> Handle(ActivateManager request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // $this->is_active == false (PHP 8 loose): absent, null, "", "0", 0 and false need a reason.
        var isActive = request.Input.Value("is_active");
        var required = PhpInput.Truthy(isActive) ? "nullable" : "required";
        await LaravelValidator.ValidateAsync(request.Input,
        [
            new("is_active", "required|bool"),
            new("deactivate_reason", required + "|string"),
        ], request.Locale, cancellationToken).ConfigureAwait(false);

        var user = await FindManagerAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            // The catch(Throwable) answers the ModelNotFoundException's message with 200.
            return (null, $"No query results for model [App\\Models\\User] {request.Id}");
        }

        // update($validated): deactivate_reason has no column, so only is_active changes.
        user.IsActive = PhpInput.Truthy(isActive);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ViewAsync(user, cancellationToken).ConfigureAwait(false), null);
    }

    public async ValueTask<bool> Handle(DeleteManager request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await FindManagerAsync(request.Id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        user.DeletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<IReadOnlyList<StaffPermissionView>?> Handle(MyPermissions request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var staff = await Handle(new FindStaff(request.UserId), cancellationToken).ConfigureAwait(false);
        return (await PermissionsOfAsync(staff, cancellationToken).ConfigureAwait(false))?.Where(p => !request.ControlOnly || p.IsControl).ToList();
    }

    /// <summary>
    /// The permissions a staff member holds: its role's, or Q-05 (QC F317) every permission for the superadmin, whose role is
    /// not printed (Laravel answered 422 and an empty side bar for it). Null for staff without a role.
    /// </summary>
    private async Task<IReadOnlyList<StaffPermissionView>?> PermissionsOfAsync(StaffView staff, CancellationToken cancellationToken)
    {
        if (!staff.IsSuperAdmin)
        {
            return staff.Role?.Permissions;
        }

        var ids = await db.Permissions.Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await AccessViews.PermissionsAsync(db, ids, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<SideBarLabel>> Handle(SideBar request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var staff = await Handle(new FindStaff(request.UserId), cancellationToken).ConfigureAwait(false);
        if (await PermissionsOfAsync(staff, cancellationToken).ConfigureAwait(false) is not { } held)
        {
            return [];
        }

        var categoryIds = held.Select(p => p.CategoryId).Distinct().ToList();
        var categories = await db.PermissionCategories.AsNoTracking().Include(c => c.Translations).Where(c => categoryIds.Contains(c.Id)).OrderBy(c => c.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var labelIds = categories.Select(c => c.PermissionLabelId).Distinct().ToList();
        var labels = await db.PermissionLabels.AsNoTracking().Include(l => l.Translations).Where(l => labelIds.Contains(l.Id)).OrderBy(l => l.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return labels.Select(l => new SideBarLabel(Names(l.Translations.Select(t => (t.Locale, t.Name))), l.Icon,
            categories.Where(c => c.PermissionLabelId == l.Id).Select(c => new SideBarCategory(c.Id, Names(c.Translations.Select(t => (t.Locale, t.Name))), c.Key, c.Icon,
                held.Where(p => p.CategoryId == c.Id && p.ShowInSideBar).ToList())).ToList())).ToList();
    }

    public async ValueTask<IReadOnlyList<ClientView>> Handle(DashboardUsers request, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking().Where(u => u.AccountType == AccountTypes.Client || u.AccountType == AccountTypes.Provider)
            .OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

        // number_of_orders: orders as client for a client, as provider otherwise.
        var asClient = await db.Orders.AsNoTracking().GroupBy(o => o.UserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var asProvider = await db.Orders.AsNoTracking().GroupBy(o => o.ProviderUserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var countries = (await db.Countries.AsNoTracking().Include(c => c.Translations).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id, CountryView.From);
        return users.Select(u => new ClientView(u.Id, u.FullName, u.Email, u.PhoneCode, u.Phone, u.AvatarFile,
            (u.AccountType == AccountTypes.Client ? asClient : asProvider).GetValueOrDefault(u.Id), u.AccountType, u.IsActive,
            countries.GetValueOrDefault(u.CountryId ?? 0))).ToList();
    }

    /// <summary><c>User::where('user_type', 'admin')</c>: staff other than the superadmin.</summary>
    private IQueryable<User> Managers() =>
        db.Users.Where(u => u.AccountType == AccountTypes.Staff && (u.Role == null || u.Role.Slug != PermissionRules.SuperAdmin));

    private static IQueryable<User> Latest(IQueryable<User> query) => query.OrderByDescending(u => u.CreatedAt).ThenByDescending(u => u.Id);

    /// <summary>MySQL compares the bigint key with the route string as a number (<c>'5abc'</c> finds 5, <c>'abc'</c> nothing).</summary>
    private static long Key(string id) => PhpInput.IntVal(id);

    private async Task<User?> FindManagerAsync(string id, CancellationToken cancellationToken)
    {
        var key = Key(id);
        return await Managers().FirstOrDefaultAsync(u => u.Id == key, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> IsManagerAsync(User user, CancellationToken cancellationToken) =>
        user.AccountType == AccountTypes.Staff
        && !await db.Roles.AnyAsync(r => r.Id == user.RoleId && r.Slug == PermissionRules.SuperAdmin, cancellationToken).ConfigureAwait(false);

    private async Task<bool> NotTakenAsync(System.Linq.Expressions.Expression<Func<User, bool>> taken, CancellationToken cancellationToken) =>
        !await db.Users.AnyAsync(taken, cancellationToken).ConfigureAwait(false);

    /// <summary><c>setPasswordAttribute</c>: only a truthy value is hashed and stored.</summary>
    private static void SetPassword(User user, object? password)
    {
        if (PhpInput.Truthy(password))
        {
            user.Password = LaravelPasswordHasher.Hash(PhpInput.Text(password));
        }
    }

    private void ReplaceAvatar(User user, OverlayValidationData input)
    {
        if (input.Value("avatar") is UploadedFileContent avatar)
        {
            user.AvatarFile = uploads.UploadImage(avatar, "user");
        }
    }

    /// <summary>UserObserver::saved deletes the replaced avatar file.</summary>
    private void DeleteReplacedAvatar(string? oldAvatar, User user)
    {
        if (oldAvatar is not null && oldAvatar != user.AvatarFile)
        {
            disk.Delete("images/user/" + oldAvatar);
        }
    }

    /// <summary><c>profiles.lat/lng</c> are FLOAT(8,4).</summary>
    private static double? Coordinate(object? value) =>
        value is null ? null : Math.Round(double.Parse(PhpInput.Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture), 4);

    private async Task<StaffView> ViewAsync(User user, CancellationToken cancellationToken) =>
        (await ViewsAsync([user], cancellationToken).ConfigureAwait(false))[0];

    private async Task<IReadOnlyList<StaffView>> ViewsAsync(IReadOnlyList<User> users, CancellationToken cancellationToken)
    {
        var roleIds = users.Select(u => u.RoleId).OfType<long>().Distinct().ToList();
        var roles = await db.Roles.AsNoTracking().Include(r => r.Translations).Include(r => r.Permissions).Where(r => roleIds.Contains(r.Id))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var permissionIds = roles.SelectMany(r => r.Permissions.Select(p => p.PermissionId)).Distinct().ToList();
        var permissions = await db.Permissions.AsNoTracking().Include(p => p.Translations).Where(p => permissionIds.Contains(p.Id)).OrderBy(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var categoryIds = permissions.Select(p => p.PermissionCategoryId).Distinct().ToList();
        var categories = await db.PermissionCategories.AsNoTracking().Include(c => c.Translations).Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => Names(c.Translations.Select(t => (t.Locale, t.Name))), cancellationToken).ConfigureAwait(false);
        var views = permissions.Select(p => new StaffPermissionView(p.Id, p.FrontRouteName, p.BackRouteName, p.Icon, p.IsControlPermission, p.ShowInSideBar,
            p.PermissionCategoryId, Names(p.Translations.Select(t => (t.Locale, t.Title))), categories[p.PermissionCategoryId]))
            .ToList();
        return users.Select(u => roles.FirstOrDefault(r => r.Id == u.RoleId) is { } role
            ? role.Slug == PermissionRules.SuperAdmin
                ? new StaffView(u, true, null)
                : new StaffView(u, false, new StaffRoleView(role.Id, Names(role.Translations.Select(t => (t.Locale, t.Name))),
                    views.Where(v => role.Permissions.Any(rp => rp.PermissionId == v.Id)).ToList()))
            : new StaffView(u, false, null)).ToList();
    }

    private static Dictionary<string, string> Names(IEnumerable<(string Locale, string Name)> translations) =>
        translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal);
}
