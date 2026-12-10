using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Staff;
using Ewan.Application.Localization;
using Ewan.Application.Validation;
using Mediator;

namespace Ewan.API.Endpoints.Staff;

/// <summary>
/// S-031: <c>Api/Dashboard/Role/RoleController</c> and <c>Permission/PermissionController</c> with Laravel's URIs, resources
/// and envelope key orders (several lists put <c>message</c> before <c>status</c>).
/// </summary>
public static class AccessEndpoints
{
    public static IEndpointRouteBuilder MapAccess(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/role", RoleIndex);
        dashboard.MapPost("/api/dashboard/role", (HttpContext http, IMediator mediator, RequestLocale locale) => SaveRole(null, http, mediator, locale));
        dashboard.MapGet("/api/dashboard/role_not_paginated", RolesNotPaginated);
        dashboard.MapGet("/api/dashboard/role/{role}", RoleShow);
        dashboard.MapMethods("/api/dashboard/role/{role}", ["PUT", "PATCH"], (string role, HttpContext http, IMediator mediator, RequestLocale locale) =>
            SaveRole(role, http, mediator, locale));
        dashboard.MapDelete("/api/dashboard/role/{role}", RoleDestroy);

        dashboard.MapGet("/api/dashboard/permission", PermissionIndex);
        dashboard.MapPost("/api/dashboard/permission", PermissionStore);
        dashboard.MapGet("/api/dashboard/permission_not_paginated", PermissionsNotPaginated);
        dashboard.MapGet("/api/dashboard/permission/{permission}", PermissionShow);
        dashboard.MapMethods("/api/dashboard/permission/{permission}", ["PUT", "PATCH"], PermissionUpdate);
        dashboard.MapDelete("/api/dashboard/permission/{permission}", PermissionDestroy);
        return routes;
    }

    private static async Task<IResult> RoleIndex(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var page = await mediator.Send(new RolePageQuery(LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(r => (object?)AccessResources.Role(r, locale.Value)).ToList(),
            page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("message", ""), ("status", "success"))));
    }

    private static async Task<IResult> RolesNotPaginated(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var roles = await mediator.Send(new AllRoles(), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.List(roles.Select(r => AccessResources.Role(r, locale.Value)))), ("message", ""), ("status", "success")));
    }

    /// <summary><c>TranslatedRoleResource</c>.</summary>
    private static async Task<IResult> RoleShow(string role, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var view = await mediator.Send(new FindRole(role), http.RequestAborted);
        return Single(Php.Obj(
            ("id", view.Id),
            ("permission", Php.List(view.Permissions.Select(p => AccessResources.Permission(p, locale.Value)))),
            ("ar", Php.Obj(("name", view.Names.GetValueOrDefault("ar")))),
            ("en", Php.Obj(("name", view.Names.GetValueOrDefault("en"))))));
    }

    private static async Task<IResult> SaveRole(string? role, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new SaveRole(role, Input(http), locale.Value), http.RequestAborted);
        return Done(role is null ? "dashboard/admin.role.created" : "dashboard/admin.role.updated", locale);
    }

    /// <summary>
    /// Q-05 (QC F309): an unused role is deleted (200, the role messages); a role an account holds keeps Laravel's refusal, 422
    /// with <c>"status":"success"</c>.
    /// </summary>
    private static async Task<IResult> RoleDestroy(string role, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        if (await mediator.Send(new DeleteRole(role), http.RequestAborted))
        {
            return Done("dashboard/admin.role.deleted", locale);
        }

        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("message", T("dashboard/admin.role.has_users", locale))), StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary><c>PermissionsByCategoryResource</c> pages (status before message).</summary>
    private static async Task<IResult> PermissionIndex(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var page = await mediator.Send(new PermissionGroupPageQuery(LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(c => (object?)Php.Obj(
                ("id", c.Id),
                ("key", c.Key),
                ("icon", c.Icon),
                ("created_at", CountryResources.Date(c.CreatedAt)),
                ("permissions", Php.List(c.Permissions.Select(p => AccessResources.Permission(p, locale.Value)))),
                ("ar", Php.Obj(("name", c.Names.GetValueOrDefault("ar")))),
                ("en", Php.Obj(("name", c.Names.GetValueOrDefault("en")))))).ToList(),
            page.Total, page.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> PermissionsNotPaginated(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var permissions = await mediator.Send(new AllPermissions(), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.List(permissions.Select(p => AccessResources.Permission(p, locale.Value)))), ("message", ""), ("status", "success")));
    }

    private static async Task<IResult> PermissionShow(string permission, HttpContext http, IMediator mediator, RequestLocale locale) =>
        Single(AccessResources.Permission(await mediator.Send(new FindPermissionRow(permission), http.RequestAborted), locale.Value));

    private static async Task<IResult> PermissionStore(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new StorePermissions(Input(http), locale.Value), http.RequestAborted);
        return Done("dashboard/admin.Permission.created", locale);
    }

    private static async Task<IResult> PermissionUpdate(string permission, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new UpdatePermissionRow(permission, Input(http), locale.Value), http.RequestAborted);
        return Done("dashboard/admin.Permission.updated", locale);
    }

    private static async Task<IResult> PermissionDestroy(string permission, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new DeletePermissionRow(permission), http.RequestAborted);
        return Done("dashboard/admin.Permission.delete", locale);
    }

    private static PhpJsonResult Done(string key, RequestLocale locale) =>
        new(Php.Obj(("status", "success"), ("data", null), ("message", T(key, locale))));

    private static PhpJsonResult Single(PhpMap data) => new(Php.Obj(("data", data), ("status", "success"), ("message", "")));

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());
}

/// <summary>The role and permission resources shared by the staff and access routes.</summary>
internal static class AccessResources
{
    /// <summary><c>Dashboard/Role/RoleResource</c>.</summary>
    internal static PhpMap Role(StaffRoleView role, string locale) => Php.Obj(
        ("id", role.Id),
        ("name", role.Names.GetValueOrDefault(locale)),
        ("permission", Php.List(role.Permissions.Select(p => Permission(p, locale)))));

    /// <summary><c>Dashboard/Permission/PermissionResource</c>: the flags print as the stored tinyint.</summary>
    internal static PhpMap Permission(StaffPermissionView p, string locale) => Php.Obj(
        ("id", p.Id),
        ("front_route_name", p.FrontRouteName),
        ("back_route_name", p.BackRouteName),
        ("icon", p.Icon),
        ("is_control_permission", p.IsControl ? 1L : 0L),
        ("show_in_side_bar", p.ShowInSideBar ? 1L : 0L),
        ("permission_category", p.CategoryNames.GetValueOrDefault(locale)),
        ("ar", Php.Obj(("title", p.Titles.GetValueOrDefault("ar")))),
        ("en", Php.Obj(("title", p.Titles.GetValueOrDefault("en")))));
}
