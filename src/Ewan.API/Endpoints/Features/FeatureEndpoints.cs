using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Features;

/// <summary>S-024: <c>Api/Dashboard/Feature/FeatureController</c> (answers 200 on store: <c>response()-&gt;json</c>, not a resource).</summary>
public static class FeatureEndpoints
{
    public static IEndpointRouteBuilder MapFeatures(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/feature", async (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        {
            var input = http.LaravelInput();
            var page = await mediator.Send(new FeatureList(input.GetString("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
            var items = page.Items.Select(f => (object?)SimpleFeature(page.Catalog, f, locale.Value, Root(http), disk)).ToList();
            return new PhpJsonResult(LaravelPaginator.ResourceCollection(items, page.Total, page.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
        });
        dashboard.MapPost("/api/dashboard/feature", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(null, http, mediator, locale, disk));
        dashboard.MapPost("/api/dashboard/feature/{feature}/values", async (string feature, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Saved(await mediator.Send(new AddFeatureValues(Id(feature), new LaravelValidationData(http.LaravelInput())), http.RequestAborted), "dashboard.messages.success_add", http, locale, disk));
        dashboard.MapGet("/api/dashboard/feature/{feature}", async (string feature, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        {
            var page = await mediator.Send(new FindFeature(Id(feature)), http.RequestAborted);
            return new PhpJsonResult(Php.Obj(("data", Feature(page.Catalog, page.Items[0], locale.Value, Root(http), disk)), ("status", "success"), ("message", "")));
        });
        dashboard.MapMethods("/api/dashboard/feature/{feature}", ["PUT", "PATCH"], (string feature, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(Id(feature), http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/feature/{feature}", async (string feature, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DestroyFeature(Id(feature)), http.RequestAborted);
            return Deleted(locale.Value);
        });
        dashboard.MapDelete("/api/dashboard/feature/{feature}/values/{value}", async (string feature, string value, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DestroyFeatureValue(Id(feature), Id(value)), http.RequestAborted);
            return Deleted(locale.Value);
        });
        return routes;
    }

    /// <summary>SimpleFeatureResource.</summary>
    internal static PhpMap SimpleFeature(CategoryCatalog catalog, FeatureDetail feature, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", feature.Id), ("name", feature.Names.GetValueOrDefault(locale)), ("is_active", feature.IsActive), ("ordering", (long)feature.Ordering),
        ("categories", Categories(catalog, feature, locale, root, disk)));

    /// <summary>FeatureResource: SimpleFeatureResource + values, then <c>{name}</c> per locale.</summary>
    internal static PhpMap Feature(CategoryCatalog catalog, FeatureDetail feature, string locale, string root, IPublicDisk disk)
    {
        var map = SimpleFeature(catalog, feature, locale, root, disk);
        map.Set("values", Php.List(feature.Values.Select(v => (object?)Value(v, locale))));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            map.Set(code, Php.Obj(("name", feature.Names.GetValueOrDefault(code))));
        }

        return map;
    }

    /// <summary>FeatureValueResource: id, value, then <c>{value}</c> per locale.</summary>
    internal static PhpMap Value(FeatureValueDetail value, string locale)
    {
        var map = Php.Obj(("id", value.Id), ("value", value.Values.GetValueOrDefault(locale)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            map.Set(code, Php.Obj(("value", value.Values.GetValueOrDefault(code))));
        }

        return map;
    }

    private static PhpMap Categories(CategoryCatalog catalog, FeatureDetail feature, string locale, string root, IPublicDisk disk) =>
        Php.List(feature.CategoryIds.Select(catalog.Find).OfType<CategoryNode>().Select(n => (object?)CategoryEndpoints.Simple(catalog, n, locale, root, disk)));

    private static async Task<IResult> Save(long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Saved(await mediator.Send(new SaveFeature(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted),
            id is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", http, locale, disk);

    private static PhpJsonResult Saved(FeaturePage? page, string message, HttpContext http, RequestLocale locale, IPublicDisk disk) => page is null
        ? new(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))), StatusCodes.Status422UnprocessableEntity)
        : new(Php.Obj(("status", "success"), ("data", Feature(page.Catalog, page.Items[0], locale.Value, Root(http), disk)), ("message", LaravelTranslator.Default.Get(message, locale.Value))));

    private static PhpJsonResult Deleted(string locale) =>
        new(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale))));

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
