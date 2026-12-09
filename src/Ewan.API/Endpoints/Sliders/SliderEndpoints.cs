using System.Text.Json.Nodes;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.Products;
using Ewan.Application.Features.Sliders;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Sliders;

/// <summary>
/// S-021: <c>Api/Dashboard/Slider/SliderController</c> (index, store, show, update, destroy) and its V2 (store, update:
/// the same plus a refusal of products that are not verified), with Laravel's resources and envelopes.
/// </summary>
public static class SliderEndpoints
{
    /// <summary>The image a slider shows when its locale has none (<c>getImageAttribute</c>'s fallback asset).</summary>
    public const string DefaultImage = "/dashboardAssets/global/images/cover/consult-cover2.jpg";

    public static IEndpointRouteBuilder MapSliders(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/slider", Index);
        dashboard.MapPost("/api/dashboard/slider", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(null, false, http, mediator, locale, disk));
        dashboard.MapGet("/api/dashboard/slider/{slider}", (string slider, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Show(slider, http, mediator, locale, disk));
        dashboard.MapMethods("/api/dashboard/slider/{slider}", ["PUT", "PATCH"], (string slider, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Save(slider, false, http, mediator, locale, disk));
        dashboard.MapDelete("/api/dashboard/slider/{slider}", Destroy);
        dashboard.MapPost("/api/v2/dashboard/slider", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(null, true, http, mediator, locale, disk));
        dashboard.MapPut("/api/v2/dashboard/slider/{id}", (string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(id, true, http, mediator, locale, disk));
        return routes;
    }

    /// <summary>A slider image URL: the stored file under <c>images/sliders/</c>, else the default cover (client and dashboard resources).</summary>
    internal static string Image(string? file, string root, IPublicDisk disk) =>
        file is null ? root + DefaultImage : disk.Url($"images/{DashboardSliderHandlers.Folder}/{file}", root);

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new DashboardSliderQuery(input.Get("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        var root = Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(s => (object?)Simple(page, s, locale.Value, root, disk)).ToList(),
            page.Total, DashboardSliders.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Show(string slider, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var found = await mediator.Send(new FindDashboardSlider(slider), http.RequestAborted);
        return Single(await Full(found, found.Items[0], mediator, http, locale.Value, disk), "");
    }

    private static async Task<IResult> Save(string? id, bool v2, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveDashboardSlider(id, new LaravelValidationData(http.LaravelInput()), locale.Value, v2), http.RequestAborted);
        if (saved.Sliders is not { } sliders)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get(saved.Failure!, locale.Value))),
                StatusCodes.Status422UnprocessableEntity);
        }

        return Single(await Full(sliders, sliders.Items[0], mediator, http, locale.Value, disk),
            LaravelTranslator.Default.Get(id is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value), created: id is null);
    }

    private static async Task<IResult> Destroy(string slider, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new DeleteDashboardSlider(slider), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));
    }

    /// <summary><c>SimpleSliderResource</c>.</summary>
    private static PhpMap Simple(DashboardSliders data, DashboardSlider slider, string locale, string root, IPublicDisk disk)
    {
        var text = slider.Text(locale);
        return Php.Obj(
            ("id", slider.Id),
            ("ordering", (long)slider.Ordering),
            ("name", CountryResources.Nullable(text.Name)),
            ("desc", CountryResources.Nullable(text.Desc)),
            ("slug", CountryResources.Nullable(text.Slug)),
            ("is_active", slider.IsActive),
            ("image", Image(text.ImageFile, root, disk)),
            ("category_id", Category(data, slider, locale, root, disk)),
            ("type", slider.Type),
            ("provider", Provider(data, slider, locale, root, disk)),
            ("created_at", CountryResources.Date(slider.CreatedAt)));
    }

    /// <summary><c>SliderResource</c>: <c>images</c> per locale, the stored <c>product_ids</c>, their products, then each locale's name/desc.</summary>
    private static async Task<PhpMap> Full(DashboardSliders data, DashboardSlider slider, IMediator mediator, HttpContext http, string locale, IPublicDisk disk)
    {
        var root = Root(http);
        var images = new PhpMap();
        foreach (var code in CountryCommandHandlers.Locales)
        {
            if (slider.Text(code).ImageFile is { } file)
            {
                images.Set(code, Image(file, root, disk));
            }
        }

        object? products = Php.List([]);
        if (slider.ProductIdsJson is not null)
        {
            var page = await mediator.Send(new DashboardProductsByIds(slider.ProductIds()), http.RequestAborted);
            var productData = page.Data;
            products = Php.List(page.Items.Select(p => (object?)DashboardProductEndpoints.SimpleProduct(productData, p, locale, root, disk)));
        }

        var map = Php.Obj(
            ("id", slider.Id),
            ("ordering", (long)slider.Ordering),
            ("is_active", slider.IsActive),
            ("images", images),
            ("image", Image(slider.Text(locale).ImageFile, root, disk)),
            ("product_ids", slider.ProductIdsJson is { } json ? Value(JsonNode.Parse(json)) : null),
            ("products", products),
            ("category_id", Category(data, slider, locale, root, disk)),
            ("type", slider.Type),
            ("provider", Provider(data, slider, locale, root, disk)),
            ("created_at", CountryResources.Date(slider.CreatedAt)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = slider.Text(code);
            map.Set(code, Php.Obj(("name", CountryResources.Nullable(text.Name)), ("desc", CountryResources.Nullable(text.Desc))));
        }

        return map;
    }

    private static PhpMap? Category(DashboardSliders data, DashboardSlider slider, string locale, string root, IPublicDisk disk) =>
        slider.CategoryId is { } id && data.Catalog.Catalog.Find(id) is { } node ? CategoryEndpoints.Simple(data.Catalog.Catalog, node, locale, root, disk) : null;

    private static PhpMap? Provider(DashboardSliders data, DashboardSlider slider, string locale, string root, IPublicDisk disk) =>
        slider.ProviderUserId is { } id && data.Users.TryGetValue(id, out var user) ? CategoryEndpoints.SimpleUser(user, locale, root, disk) : null;

    /// <summary>The json cast read back: arrays as lists, objects as maps, numbers and strings as they were stored.</summary>
    private static object? Value(JsonNode? node) => node switch
    {
        null => null,
        JsonArray array => Php.List(array.Select(Value)),
        JsonObject obj => Map(obj),
        JsonValue value when value.TryGetValue<long>(out var whole) => whole,
        JsonValue value when value.TryGetValue<double>(out var real) => real,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
        _ => node.GetValue<string>(),
    };

    private static PhpMap Map(JsonObject obj)
    {
        var map = new PhpMap();
        foreach (var (key, value) in obj)
        {
            map.Set(key, Value(value));
        }

        return map;
    }

    /// <summary>A resource response; <paramref name="created"/> = Laravel's 201 for a model created in this request.</summary>
    private static PhpJsonResult Single(PhpMap item, string message, bool created = false) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), created ? StatusCodes.Status201Created : StatusCodes.Status200OK);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
