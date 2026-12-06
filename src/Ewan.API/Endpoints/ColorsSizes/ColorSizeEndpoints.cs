using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.ColorsSizes;

/// <summary>Laravel's color and size resources (shared with S-022's <c>get_categories_features</c>).</summary>
internal static class ColorSizeResources
{
    /// <summary>SimpleColorResource: <c>(string)</c> name and image.</summary>
    public static PhpMap SimpleColor(ColorDetail color, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", color.Id), ("name", color.Names.GetValueOrDefault(locale) ?? ""), ("hex", CountryResources.Nullable(color.Hex)),
        ("image", Image(color, root, disk)), ("ordering", (long)color.Ordering));

    /// <summary>ColorResource: then <c>{name}</c> per locale (raw translation value).</summary>
    public static PhpMap Color(ColorDetail color, string root, IPublicDisk disk)
    {
        var map = Php.Obj(("id", color.Id), ("hex", CountryResources.Nullable(color.Hex)), ("image", Image(color, root, disk)), ("ordering", (long)color.Ordering));
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            map.Set(locale, Php.Obj(("name", color.Names.GetValueOrDefault(locale))));
        }

        return map;
    }

    /// <summary>SimpleSizeResource.</summary>
    public static PhpMap SimpleSize(CategoryCatalog catalog, SizeDetail size, string locale, string root, IPublicDisk disk)
    {
        var text = size.Texts.GetValueOrDefault(locale) ?? new SizeText(null, null, null);
        return Php.Obj(
            ("id", size.Id), ("name", CountryResources.Nullable(text.Name)), ("tag", CountryResources.Nullable(text.Tag)), ("desc", CountryResources.Nullable(text.Desc)),
            ("categories", Categories(catalog, size, locale, root, disk)), ("ordering", (long)size.Ordering));
    }

    /// <summary>SizeResource: id, categories, ordering, then <c>{name, tag, desc}</c> per locale.</summary>
    public static PhpMap Size(CategoryCatalog catalog, SizeDetail size, string locale, string root, IPublicDisk disk)
    {
        var map = Php.Obj(("id", size.Id), ("categories", Categories(catalog, size, locale, root, disk)), ("ordering", (long)size.Ordering));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = size.Texts.GetValueOrDefault(code) ?? new SizeText(null, null, null);
            map.Set(code, Php.Obj(("name", CountryResources.Nullable(text.Name)), ("tag", CountryResources.Nullable(text.Tag)), ("desc", CountryResources.Nullable(text.Desc))));
        }

        return map;
    }

    private static PhpMap Categories(CategoryCatalog catalog, SizeDetail size, string locale, string root, IPublicDisk disk) =>
        Php.List(size.CategoryIds.Select(catalog.Find).OfType<CategoryNode>().Select(n => (object?)CategoryEndpoints.Simple(catalog, n, locale, root, disk)));

    internal static string Image(ColorDetail color, string root, IPublicDisk disk) =>
        color.ImageFile is { } file ? disk.Url("images/colors/" + file, root) : "";
}

/// <summary>S-023: <c>Api/Dashboard/Color/ColorController</c> and <c>Api/Dashboard/Size/SizeController</c>.</summary>
public static class ColorSizeEndpoints
{
    public static IEndpointRouteBuilder MapColorsAndSizes(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/color", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Colors(true, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/colors_without_pagination", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Colors(false, http, mediator, locale, disk));
        dashboard.MapPost("/api/dashboard/color", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => SaveColor(null, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/color/{color}", async (string color, HttpContext http, IMediator mediator, IPublicDisk disk) =>
            Single(ColorSizeResources.Color(await mediator.Send(new FindColor(Id(color)), http.RequestAborted), Root(http), disk), ""));
        dashboard.MapMethods("/api/dashboard/color/{color}", ["PUT", "PATCH"], (string color, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => SaveColor(Id(color), http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/color/{color}", async (string color, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Deleted(await mediator.Send(new DestroyColor(Id(color)), http.RequestAborted), locale.Value));

        dashboard.MapGet("/api/dashboard/size", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Sizes(true, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/sizes_without_pagination", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Sizes(false, http, mediator, locale, disk));
        dashboard.MapPost("/api/dashboard/size", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => SaveSize(null, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/size/{size}", async (string size, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        {
            var page = await mediator.Send(new FindSize(Id(size)), http.RequestAborted);
            return Single(ColorSizeResources.Size(page.Catalog, page.Items[0], locale.Value, Root(http), disk), "");
        });
        dashboard.MapMethods("/api/dashboard/size/{size}", ["PUT", "PATCH"], (string size, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => SaveSize(Id(size), http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/size/{size}", async (string size, HttpContext http, IMediator mediator, RequestLocale locale) =>
            Deleted(await mediator.Send(new DestroySize(Id(size)), http.RequestAborted), locale.Value));
        return routes;
    }

    private static async Task<IResult> Colors(bool paged, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new ColorList(paged ? input.GetString("keyword") : null, paged ? LaravelPaginator.CurrentPage(input.Get("page")) : null), http.RequestAborted);
        var items = page.Items.Select(c => (object?)ColorSizeResources.SimpleColor(c, locale.Value, Root(http), disk)).ToList();
        return paged
            ? new PhpJsonResult(LaravelPaginator.ResourceCollection(items, page.Total, page.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))))
            : new PhpJsonResult(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Sizes(bool paged, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new SizeList(paged ? input.GetString("category_id") : null, paged ? input.GetString("keyword") : null, paged ? LaravelPaginator.CurrentPage(input.Get("page")) : null), http.RequestAborted);
        var items = page.Items.Select(s => (object?)ColorSizeResources.SimpleSize(page.Catalog, s, locale.Value, Root(http), disk)).ToList();
        return paged
            ? new PhpJsonResult(LaravelPaginator.ResourceCollection(items, page.Total, page.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))))
            : new PhpJsonResult(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> SaveColor(long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveColor(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return Single(ColorSizeResources.Color(saved, Root(http), disk), Message(id, locale.Value), created: id is null);
    }

    private static async Task<IResult> SaveSize(long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveSize(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return Single(ColorSizeResources.Size(saved.Catalog, saved.Items[0], locale.Value, Root(http), disk), Message(id, locale.Value), created: id is null);
    }

    private static PhpJsonResult Deleted(bool deleted, string locale) => deleted
        ? new(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale))))
        : new(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale))), StatusCodes.Status422UnprocessableEntity);

    private static string Message(long? id, string locale) =>
        LaravelTranslator.Default.Get(id is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale);

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    /// <summary>A resource response; <paramref name="created"/> = Laravel's 201 for a model created in this request.</summary>
    private static PhpJsonResult Single(PhpMap item, string message, bool created = false) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), created ? StatusCodes.Status201Created : StatusCodes.Status200OK);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
