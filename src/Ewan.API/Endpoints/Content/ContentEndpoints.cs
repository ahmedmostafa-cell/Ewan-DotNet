using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Content;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Content;

/// <summary>
/// S-019: <c>Api/Dashboard/About|Term|Privacy/*Controller</c> — the same five routes per kind, with each kind's resource
/// differences (About's simple <c>image</c> and Privacy's are <c>(string)</c>, Term's raw; About's full resource has no
/// <c>image</c>).
/// </summary>
public static class ContentEndpoints
{
    private sealed record Route(ContentKind Kind, string Prefix, string Parameter, bool SimpleImageAsString, bool FullImage, bool FullImageAsString);

    private static readonly Route[] Routes =
    [
        new(ContentKind.About, "about", "about", SimpleImageAsString: true, FullImage: false, FullImageAsString: false),
        new(ContentKind.Terms, "terms", "term", SimpleImageAsString: false, FullImage: true, FullImageAsString: false),
        new(ContentKind.Privacy, "privacy", "privacy", SimpleImageAsString: true, FullImage: true, FullImageAsString: true),
    ];

    public static IEndpointRouteBuilder MapContent(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        foreach (var route in Routes)
        {
            var item = $"/api/dashboard/{route.Prefix}/{{{route.Parameter}}}";
            dashboard.MapGet($"/api/dashboard/{route.Prefix}", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Index(route, http, mediator, locale, disk));
            dashboard.MapPost($"/api/dashboard/{route.Prefix}", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(route, null, http, mediator, locale, disk));
            dashboard.MapGet(item, (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Show(route, http, mediator, locale, disk));
            dashboard.MapMethods(item, ["PUT", "PATCH"], (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(route, Id(http, route), http, mediator, locale, disk));
            dashboard.MapDelete(item, (HttpContext http, IMediator mediator, RequestLocale locale) => Destroy(route, http, mediator, locale));
        }

        return routes;
    }

    private static async Task<IResult> Index(Route route, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var page = await mediator.Send(new ContentPageQuery(route.Kind, LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(c => (object?)Simple(route, c, locale.Value, Root(http), disk)).ToList(),
            page.Total, page.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Show(Route route, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Single(Full(route, await mediator.Send(new FindContent(route.Kind, Id(http, route)), http.RequestAborted), locale.Value, Root(http), disk), "");

    private static async Task<IResult> Save(Route route, long? id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveContent(route.Kind, id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return saved is null
            ? Fail(locale.Value)
            : Single(Full(route, saved, locale.Value, Root(http), disk), LaravelTranslator.Default.Get(id is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value), created: id is null);
    }

    private static async Task<IResult> Destroy(Route route, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        await mediator.Send(new DestroyContent(route.Kind, Id(http, route)), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));
    }

    /// <summary>Simple…Resource: the request locale's title/desc/slug, ordering, the locale's image, date.</summary>
    private static PhpMap Simple(Route route, ContentView content, string locale, string root, IPublicDisk disk)
    {
        var text = content.Text(locale);
        var image = Image(route, text.ImageFile, root, disk);
        return Php.Obj(
            ("id", content.Id),
            ("title", CountryResources.Nullable(text.Title)),
            ("desc", CountryResources.Nullable(text.Desc)),
            ("slug", CountryResources.Nullable(text.Slug)),
            ("ordering", (long)content.Ordering),
            ("image", route.SimpleImageAsString ? image ?? "" : image),
            ("created_at", CountryResources.Date(content.CreatedAtUtc)));
    }

    /// <summary>About|Term|PrivacyResource: id, ordering, <c>images</c> per locale, [image], date, then each locale's block.</summary>
    private static PhpMap Full(Route route, ContentView content, string locale, string root, IPublicDisk disk)
    {
        var images = new PhpMap();
        foreach (var code in CountryCommandHandlers.Locales)
        {
            if (Image(route, content.Text(code).ImageFile, root, disk) is { } url)
            {
                images.Set(code, url);
            }
        }

        var resource = Php.Obj(("id", content.Id), ("ordering", (long)content.Ordering), ("images", images));
        if (route.FullImage)
        {
            var image = Image(route, content.Text(locale).ImageFile, root, disk);
            resource.Set("image", route.FullImageAsString ? image ?? "" : image);
        }

        resource.Set("created_at", CountryResources.Date(content.CreatedAtUtc));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = content.Text(code);
            resource.Set(code, Php.Obj(("title", CountryResources.Nullable(text.Title)), ("desc", CountryResources.Nullable(text.Desc)), ("slug", CountryResources.Nullable(text.Slug))));
        }

        return resource;
    }

    private static string? Image(Route route, string? file, string root, IPublicDisk disk) =>
        file is null ? null : disk.Url($"images/{route.Kind.Folder}/{file}", root);

    private static PhpJsonResult Fail(string locale) =>
        new(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale))), StatusCodes.Status422UnprocessableEntity);

    private static long Id(HttpContext http, Route route) =>
        long.TryParse(http.GetRouteValue(route.Parameter) as string, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    /// <summary>A resource response; <paramref name="created"/> = Laravel's 201 for a model created in this request.</summary>
    private static PhpJsonResult Single(PhpMap item, string message, bool created = false) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), created ? StatusCodes.Status201Created : StatusCodes.Status200OK);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
