using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Staff;
using Ewan.Application.Localization;
using Ewan.Application.Validation;
using Mediator;

namespace Ewan.API.Endpoints.Staff;

/// <summary>S-032: <c>PermissionLabelController</c> and <c>PermissionCategoryController</c> with Laravel's URIs and resources.</summary>
public static class PermissionCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPermissionCatalog(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/permission_label", LabelIndex);
        dashboard.MapPost("/api/dashboard/permission_label", (HttpContext http, IMediator mediator, RequestLocale locale) =>
            Save(new SavePermissionLabel(null, Input(http), locale.Value), "dashboard/admin.PermissionLabel.created", http, mediator, locale));
        dashboard.MapGet("/api/dashboard/permission_label_not_paginated", LabelsNotPaginated);
        dashboard.MapGet("/api/dashboard/permission_label/{permission_label}", LabelShow);
        dashboard.MapMethods("/api/dashboard/permission_label/{permission_label}", ["PUT", "PATCH"], (string permission_label, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Save(new SavePermissionLabel(permission_label, Input(http), locale.Value), "dashboard/admin.PermissionLabel.updated", http, mediator, locale));
        dashboard.MapDelete("/api/dashboard/permission_label/{permission_label}", (string permission_label, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Delete(new DeletePermissionLabel(permission_label), "dashboard/admin.PermissionLabel.destroy", http, mediator, locale));

        dashboard.MapGet("/api/dashboard/permission_category", CategoryIndex);
        dashboard.MapPost("/api/dashboard/permission_category", (HttpContext http, IMediator mediator, RequestLocale locale) =>
            Save(new SavePermissionCategory(null, Input(http), locale.Value), "dashboard/admin.PermissionCategory.created", http, mediator, locale));
        dashboard.MapGet("/api/dashboard/permission_category_not_paginated", CategoriesNotPaginated);
        dashboard.MapGet("/api/dashboard/permission_category/{permission_category}", CategoryShow);
        dashboard.MapMethods("/api/dashboard/permission_category/{permission_category}", ["PUT", "PATCH"], (string permission_category, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Save(new SavePermissionCategory(permission_category, Input(http), locale.Value), "dashboard/admin.PermissionCategory.updated", http, mediator, locale));
        dashboard.MapDelete("/api/dashboard/permission_category/{permission_category}", (string permission_category, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Delete(new DeletePermissionCategory(permission_category), "dashboard/admin.PermissionCategory.destroy", http, mediator, locale));
        return routes;
    }

    private static async Task<IResult> LabelIndex(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var page = await mediator.Send(new PermissionLabelPageQuery(LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return Paginated(page.Items.Select(l => (object?)Label(l)).ToList(), page.Total, page.Page, http, locale);
    }

    private static async Task<IResult> LabelsNotPaginated(HttpContext http, IMediator mediator) =>
        List((await mediator.Send(new AllPermissionLabels(), http.RequestAborted)).Select(Label));

    private static async Task<IResult> LabelShow(string permission_label, HttpContext http, IMediator mediator) =>
        Single(Label(await mediator.Send(new FindPermissionLabel(permission_label), http.RequestAborted)));

    private static async Task<IResult> CategoryIndex(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var page = await mediator.Send(new PermissionCategoryPageQuery(LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return Paginated(page.Items.Select(c => (object?)Category(c)).ToList(), page.Total, page.Page, http, locale);
    }

    /// <summary><c>PermissionCategoryWithPermissionResource</c>: the label as its name in the request locale.</summary>
    private static async Task<IResult> CategoriesNotPaginated(HttpContext http, IMediator mediator, RequestLocale locale) =>
        List((await mediator.Send(new AllPermissionCategories(), http.RequestAborted)).Select(c => Php.Obj(
            ("id", c.Id),
            ("key", c.Key),
            ("icon", c.Icon),
            ("permission_label", c.Label.Names.GetValueOrDefault(locale.Value)),
            ("created_at", CountryResources.Date(c.CreatedAt)),
            ("permissions", Php.List(c.Permissions.Select(p => AccessResources.Permission(p, locale.Value)))),
            ("ar", Php.Obj(("name", c.Names.GetValueOrDefault("ar")))),
            ("en", Php.Obj(("name", c.Names.GetValueOrDefault("en")))))));

    private static async Task<IResult> CategoryShow(string permission_category, HttpContext http, IMediator mediator) =>
        Single(Category(await mediator.Send(new FindPermissionCategory(permission_category), http.RequestAborted)));

    private static async Task<IResult> Save<TCommand>(TCommand command, string key, HttpContext http, IMediator mediator, RequestLocale locale)
        where TCommand : IRequest<bool>
    {
        await mediator.Send(command, http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("message", T(key, locale))));
    }

    /// <summary>S-032 decision 1: an in-use label or category is refused instead of cascading (FE-9).</summary>
    private static async Task<IResult> Delete<TCommand>(TCommand command, string key, HttpContext http, IMediator mediator, RequestLocale locale)
        where TCommand : IRequest<bool> =>
        await mediator.Send(command, http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("message", T(key, locale))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", T("dashboard.messages.something_went_wrong_please_try_again", locale))),
                StatusCodes.Status422UnprocessableEntity);

    /// <summary><c>PermissionLabelResource</c>.</summary>
    private static PhpMap Label(PermissionLabelView l) => Php.Obj(
        ("id", l.Id),
        ("key", l.Key),
        ("icon", l.Icon),
        ("created_at", CountryResources.Date(l.CreatedAt)),
        ("ar", Php.Obj(("name", l.Names.GetValueOrDefault("ar")))),
        ("en", Php.Obj(("name", l.Names.GetValueOrDefault("en")))));

    /// <summary><c>PermissionCategoryResource</c>: the label nested whole.</summary>
    private static PhpMap Category(PermissionCategoryView c) => Php.Obj(
        ("id", c.Id),
        ("key", c.Key),
        ("icon", c.Icon),
        ("permission_label", Label(c.Label)),
        ("created_at", CountryResources.Date(c.CreatedAt)),
        ("ar", Php.Obj(("name", c.Names.GetValueOrDefault("ar")))),
        ("en", Php.Obj(("name", c.Names.GetValueOrDefault("en")))));

    private static PhpJsonResult Paginated(List<object?> items, long total, int page, HttpContext http, RequestLocale locale) =>
        new(LaravelPaginator.ResourceCollection(items, total, CatalogPage<object>.PerPage, page, LaravelAuth.RequestUrl(http.Request), locale.Value,
            Php.Obj(("message", ""), ("status", "success"))));

    private static PhpJsonResult List(IEnumerable<PhpMap> items) => new(Php.Obj(("data", Php.List(items)), ("message", ""), ("status", "success")));

    private static PhpJsonResult Single(PhpMap data) => new(Php.Obj(("data", data), ("status", "success"), ("message", "")));

    private static string T(string key, RequestLocale locale) => LaravelTranslator.Default.Get(key, locale.Value);

    private static LaravelValidationData Input(HttpContext http) => new(http.LaravelInput());
}
