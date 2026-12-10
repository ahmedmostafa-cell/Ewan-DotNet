using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Staff;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Mediator;

namespace Ewan.API.Endpoints.Staff;

/// <summary>
/// S-030: <c>Api/Dashboard/Auth/AuthController</c>, <c>Profile/ProfileController</c>, <c>Manager/ManagerController</c> and
/// <c>User/UserController</c> with Laravel's URIs, envelopes (login/logout/delete use <c>messages</c>) and resources.
/// </summary>
public static class StaffEndpoints
{
    public static IEndpointRouteBuilder MapStaff(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        routes.MapDashboard().MapPost("/api/dashboard/login", Login);

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapPost("/api/dashboard/logout", Logout).AllowRefusedAccount();
        dashboard.MapGet("/api/dashboard/profile", Profile);
        dashboard.MapPost("/api/dashboard/update_profile", UpdateProfile);
        dashboard.MapPost("/api/dashboard/change_password", ChangePassword);
        dashboard.MapGet("/api/dashboard/managers", Index);
        dashboard.MapPost("/api/dashboard/managers", Store);
        dashboard.MapGet("/api/dashboard/managers_without_pagination", WithoutPagination);
        dashboard.MapGet("/api/dashboard/managers/{manager}", Show);
        dashboard.MapMethods("/api/dashboard/managers/{manager}", ["PUT", "PATCH"], Update);
        dashboard.MapDelete("/api/dashboard/managers/{manager}", Destroy);
        dashboard.MapGet("/api/dashboard/managers/{manager}/active", Active);
        dashboard.MapGet("/api/dashboard/admin_side_bar", SideBar);
        dashboard.MapGet("/api/dashboard/get_my_permissions", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) =>
            Permissions(false, http, mediator, locale, auth));
        dashboard.MapGet("/api/dashboard/get_my_control_permissions", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) =>
            Permissions(true, http, mediator, locale, auth));
        dashboard.MapGet("/api/dashboard/users", Users);
        return routes;
    }

    private static async Task<IResult> Login(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var outcome = await mediator.Send(new LoginStaff(Input(http), locale.Value), http.RequestAborted);
        return outcome.Result switch
        {
            StaffLoginResult.Failed => Auth("credentials_not_found", null, locale, StatusCodes.Status403Forbidden),
            StaffLoginResult.Inactive => Auth("not_active", AuthAdmin(outcome.Staff!, null, http, disk), locale, StatusCodes.Status403Forbidden),
            StaffLoginResult.Banned => Auth("is_ban", AuthAdmin(outcome.Staff!, null, http, disk), locale, StatusCodes.Status403Forbidden),
            _ => Auth("login_success", AuthAdmin(outcome.Staff!, auth.Login(outcome.Staff!.User), http, disk), locale, StatusCodes.Status200OK),
        };
    }

    private static async Task<IResult> Logout(LaravelAuth auth, RequestLocale locale, HttpContext http)
    {
        await auth.LogoutAsync(http.RequestAborted);
        return Auth("logout_success", null, locale, StatusCodes.Status200OK);
    }

    private static async Task<IResult> Profile(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        return Single(Admin(await mediator.Send(new FindStaff(user.Id), http.RequestAborted), null, locale, http, disk), "");
    }

    private static async Task<IResult> UpdateProfile(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var staff = await mediator.Send(new UpdateStaffProfile(user.Id, Input(http), locale.Value), http.RequestAborted);
        return Single(Admin(staff, null, locale, http, disk), T("app/driver.auth.personal_info_added_successfully", locale));
    }

    private static async Task<IResult> ChangePassword(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new ChangeStaffPassword(user.Id, Input(http), locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", null), ("message", T("Profile data", locale)), ("status", "success")));
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new ManagerPageQuery(input.GetString("keyword"), input.Get("active"), LaravelPaginator.CurrentPage(input.Get("page"))),
            http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(m => (object?)Admin(m, null, locale, http, disk)).ToList(),
            page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> WithoutPagination(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var managers = await mediator.Send(new AllManagers(), http.RequestAborted);
        return Collection(managers.Select(m => Admin(m, null, locale, http, disk)));
    }

    private static async Task<IResult> Show(string manager, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Single(Admin(await mediator.Send(new FindManager(manager), http.RequestAborted), null, locale, http, disk), "");

    private static Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
        Save(null, http, mediator, locale, auth, disk);

    private static Task<IResult> Update(string manager, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
        Save(manager, http, mediator, locale, auth, disk);

    /// <summary>Store/update answer the fresh manager with a token minted for it (<c>JWTAuth::fromUser</c>).</summary>
    private static async Task<IResult> Save(string? manager, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var result = await mediator.Send(new SaveManager(manager, Input(http), locale.Value), http.RequestAborted);
        if (result.Saved is not { } saved)
        {
            return Fail(T(result.FailureMessageKey!, locale), StatusCodes.Status422UnprocessableEntity);
        }

        return Single(Admin(saved, auth.Mint(saved.User), locale, http, disk), T("app/driver.auth.personal_info_added_successfully", locale));
    }

    private static async Task<IResult> Active(string manager, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var (saved, failure) = await mediator.Send(new ActivateManager(manager, Input(http), locale.Value), http.RequestAborted);
        return saved is null ? Fail(failure!, StatusCodes.Status200OK) : Single(Admin(saved, null, locale, http, disk), "");
    }

    private static async Task<IResult> Destroy(string manager, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new DeleteManager(manager), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", T("dashboard/api.delete.city", locale))));
    }

    /// <summary><c>sideBar()</c> answers the bare array (no envelope).</summary>
    private static async Task<IResult> SideBar(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var labels = await mediator.Send(new SideBar(user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.List(labels.Select(l => Php.Obj(
            ("label", Current(l.Names, locale)),
            ("icon", l.Icon),
            ("categories", Php.List(l.Categories.Select(c => Php.Obj(
                ("id", c.Id),
                ("title", Current(c.Names, locale)),
                ("key", c.Key),
                ("icon", c.Icon),
                ("permissions", Php.List(c.Permissions.Select(p => MenuPermission(p, locale))))))))))));
    }

    private static async Task<IResult> Permissions(bool controlOnly, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var permissions = await mediator.Send(new MyPermissions(user.Id, controlOnly), http.RequestAborted);
        return permissions is null
            ? Fail("", StatusCodes.Status422UnprocessableEntity)
            : Collection(permissions.Select(p => MenuPermission(p, locale)));
    }

    private static async Task<IResult> Users(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var users = await mediator.Send(new DashboardUsers(), http.RequestAborted);
        var root = Root(http);
        return Collection(users.Select(u => CategoryEndpoints.SimpleUser(u, locale.Value, root, disk)));
    }

    /// <summary><c>Dashboard/Auth/AdminResource</c>: empty strings print null (<c>!= null</c> is loose).</summary>
    private static PhpMap AuthAdmin(StaffView staff, string? token, HttpContext http, IPublicDisk disk)
    {
        var user = staff.User;
        var resource = Php.Obj(
            ("id", user.Id),
            ("full_name", user.FullName),
            ("email", CountryResources.Nullable(user.Email)),
            ("phone_code", CountryResources.Nullable(user.PhoneCode)),
            ("phone", CountryResources.Nullable(user.Phone)),
            ("avatar", Avatar(user.AvatarFile, http, disk)),
            ("user_type", staff.UserType));
        if (token is not null)
        {
            resource.Set("token", token);
        }

        return resource;
    }

    /// <summary><c>Dashboard/Admin/AdminResource</c>.</summary>
    private static PhpMap Admin(StaffView staff, string? token, RequestLocale locale, HttpContext http, IPublicDisk disk)
    {
        var user = staff.User;
        var resource = Php.Obj(
            ("id", user.Id),
            ("full_name", user.FullName),
            ("avatar", Avatar(user.AvatarFile, http, disk)),
            ("phone_code", user.PhoneCode),
            ("phone", user.Phone),
            ("email", user.Email),
            ("user_type", staff.UserType),
            ("gender", user.Gender),
            ("is_active", user.IsActive),
            ("is_ban", user.IsBanned),
            ("ban_reason", user.BanReason),
            ("role", staff.Role is { } role ? Role(role, locale) : null));
        if (token is not null)
        {
            resource.Set("token", token);
        }

        resource.Set("created_at", CountryResources.Date(user.CreatedAt));
        return resource;
    }

    /// <summary><c>Dashboard/Role/RoleResource</c> with <c>Dashboard/Permission/PermissionResource</c> entries.</summary>
    private static PhpMap Role(StaffRoleView role, RequestLocale locale) => Php.Obj(
        ("id", role.Id),
        ("name", Current(role.Names, locale)),
        ("permission", Php.List(role.Permissions.Select(p => Php.Obj(
            ("id", p.Id),
            ("front_route_name", p.FrontRouteName),
            ("back_route_name", p.BackRouteName),
            ("icon", p.Icon),
            ("is_control_permission", p.IsControl ? 1L : 0L),
            ("show_in_side_bar", p.ShowInSideBar ? 1L : 0L),
            ("permission_category", Current(p.CategoryNames, locale)),
            ("ar", Php.Obj(("title", p.Titles.GetValueOrDefault("ar")))),
            ("en", Php.Obj(("title", p.Titles.GetValueOrDefault("en")))))))));

    /// <summary><c>Dashboard/Admin/PermissionResource</c> (menu entries).</summary>
    private static PhpMap MenuPermission(StaffPermissionView p, RequestLocale locale) => Php.Obj(
        ("id", p.Id),
        ("icon", p.Icon),
        ("title", Current(p.Titles, locale)),
        ("url", p.FrontRouteName),
        ("back_route_name", p.BackRouteName));

    private static string? Current(IReadOnlyDictionary<string, string> names, RequestLocale locale) => names.GetValueOrDefault(locale.Value);

    private static string Avatar(string? file, HttpContext http, IPublicDisk disk) =>
        file is not null ? disk.Url("images/user/" + file, Root(http)) : Root(http) + "/dashboardAssets/images/backgrounds/avatar.jpg";

    private static PhpJsonResult Auth(string message, PhpMap? data, RequestLocale locale, int status) =>
        new(Php.Obj(("status", status == StatusCodes.Status200OK ? "success" : "fail"), ("data", data), ("messages", T("dashboard.auth." + message, locale))), status);

    private static PhpJsonResult Fail(string message, int status) => new(Php.Obj(("status", "fail"), ("data", null), ("message", message)), status);

    private static PhpJsonResult Single(PhpMap data, string message) => new(Php.Obj(("data", data), ("status", "success"), ("message", message)));

    private static PhpJsonResult Collection(IEnumerable<PhpMap> items) => new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());
}
