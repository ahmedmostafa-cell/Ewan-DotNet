using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.RejectReasons;

/// <summary>
/// S-025: <c>Api/Dashboard/RejectReason/RejectReasonController</c>. Writes answer hand-built <c>response()-&gt;json</c>
/// bodies (200 on store; delete is data-first with a singular <c>message</c>).
/// </summary>
public static class RejectReasonEndpoints
{
    public static IEndpointRouteBuilder MapRejectReasons(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/reject_reason", async (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        {
            var input = http.LaravelInput();
            var page = await mediator.Send(new RejectReasonList(input.GetString("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
            return new PhpJsonResult(LaravelPaginator.ResourceCollection(Items(page, locale.Value, Root(http), disk), page.Total, page.PerPage, page.Page,
                LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
        });
        dashboard.MapGet("/api/dashboard/all_reject_reason", async (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        {
            var page = await mediator.Send(new RejectReasonList(null, null), http.RequestAborted);
            return new PhpJsonResult(Php.Obj(("data", Php.List(Items(page, locale.Value, Root(http), disk))), ("status", "success"), ("message", "")));
        });
        dashboard.MapPost("/api/dashboard/reject_reason", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(null, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/reject_reason/{reject_reason}", async (string reject_reason, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Single(await mediator.Send(new FindRejectReason(Id(reject_reason)), http.RequestAborted), "", locale.Value, Root(http), disk));
        dashboard.MapMethods("/api/dashboard/reject_reason/{reject_reason}", ["PUT", "PATCH"], (string reject_reason, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Save(Id(reject_reason), http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/reject_reason/{reject_reason}", async (string reject_reason, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DestroyRejectReason(Id(reject_reason)), http.RequestAborted);
            return new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));
        });
        return routes;
    }

    /// <summary>
    /// RejectReasonResource: id, name (<c>(string)</c>, current locale), type, category (SimpleCategoryResource; a missing
    /// category is a null resource → null), desc, created_at (Y-m-d), then <c>{name, desc}</c> per locale.
    /// </summary>
    internal static PhpMap RejectReason(CategoryCatalog catalog, RejectReasonDetail reason, string locale, string root, IPublicDisk disk)
    {
        var current = reason.Texts.GetValueOrDefault(locale);
        var category = reason.CategoryId is { } id && catalog.Find(id) is { } node ? CategoryEndpoints.Simple(catalog, node, locale, root, disk) : null;
        var map = Php.Obj(
            ("id", reason.Id), ("name", current?.Name ?? ""), ("type", CountryResources.Nullable(reason.Type)), ("category", category),
            ("desc", CountryResources.Nullable(current?.Desc)), ("created_at", CountryResources.Date(reason.CreatedAt)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = reason.Texts.GetValueOrDefault(code);
            map.Set(code, Php.Obj(("name", text?.Name ?? ""), ("desc", CountryResources.Nullable(text?.Desc))));
        }

        return map;
    }

    private static List<object?> Items(RejectReasonPage page, string locale, string root, IPublicDisk disk) =>
        page.Items.Select(r => (object?)RejectReason(page.Catalog, r, locale, root, disk)).ToList();

    private static async Task<IResult> Save(long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveRejectReason(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        if (saved is null)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))),
                StatusCodes.Status422UnprocessableEntity);
        }

        return Single(saved, LaravelTranslator.Default.Get(id is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value), locale.Value, Root(http), disk);
    }

    private static PhpJsonResult Single(RejectReasonPage page, string message, string locale, string root, IPublicDisk disk) =>
        new(Php.Obj(("data", RejectReason(page.Catalog, page.Items[0], locale, root, disk)), ("status", "success"), ("message", message)));

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
