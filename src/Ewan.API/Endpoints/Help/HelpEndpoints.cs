using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Content;
using Ewan.Application.Features.Help;
using Ewan.Application.Features.Settings;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Help;

/// <summary>
/// S-020: <c>Api/Client|Provider/Help/SettingController</c> (about/terms/policy/contact/return_policy) and
/// <c>Api/Dashboard/Setting/SettingController</c>.
/// </summary>
public static class HelpEndpoints
{
    public static IEndpointRouteBuilder MapHelp(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        foreach (var app in new[] { "client", "provider" })
        {
            var clientApp = app == "client";
            api.MapGet($"/api/{app}/about", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Content(ContentKind.About, http, mediator, locale, disk));
            api.MapGet($"/api/{app}/terms", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Content(ContentKind.Terms, http, mediator, locale, disk));
            api.MapGet($"/api/{app}/policy", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Content(ContentKind.Privacy, http, mediator, locale, disk));
            api.MapGet($"/api/{app}/contact", ContactInfo);
            api.MapPost($"/api/{app}/contact", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) => SendContact(clientApp, http, mediator, locale, auth));
        }

        api.MapGet("/api/client/return_policy", ReturnPolicy);

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/settings", Settings);
        dashboard.MapPost("/api/dashboard/settings", SaveSettings);
        return routes;
    }

    /// <summary>Help About|Terms|PrivacyResource: <c>{id, title, desc, image (request locale's URL or null), created_at}</c>.</summary>
    private static async Task<IResult> Content(ContentKind kind, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var blocks = await mediator.Send(new OrderedContent(kind), http.RequestAborted);
        return Collection(blocks.Select(b =>
        {
            var text = b.Text(locale.Value);
            return Php.Obj(
                ("id", b.Id),
                ("title", CountryResources.Nullable(text.Title)),
                ("desc", CountryResources.Nullable(text.Desc)),
                ("image", text.ImageFile is { } file ? disk.Url($"images/{kind.Folder}/{file}", Root(http)) : null),
                ("created_at", CountryResources.Date(b.CreatedAtUtc)));
        }));
    }

    private static async Task<IResult> ContactInfo(HttpContext http, IMediator mediator)
    {
        var values = await mediator.Send(new ContactInfo(Root(http)), http.RequestAborted);
        object? Value(string key) => values[key];
        return Single(Php.Obj(
            ("lat", Value("lat")), ("lng", Value("lng")), ("description_location", Value("description_location")),
            ("phone", Value("phone")), ("email", Value("email")), ("whatsapp", Value("whatsapp")),
            ("ios_link", Value("ios_link")), ("android_link", Value("android_link")),
            ("social", Php.Obj(
                ("facebook", Value("facebook")), ("twitter", Value("twitter")), ("instagram", Value("instagram")),
                ("youtube", Value("youtube")), ("pinterest", Value("pinterest")), ("snapchat", Value("snapchat")),
                ("tik_tok", Value("tik_tok"))))), "");
    }

    private static async Task<IResult> ReturnPolicy(HttpContext http, IMediator mediator, RequestLocale locale) =>
        Single(Php.Obj(("return_policy", await mediator.Send(new ReturnPolicy(locale.Value), http.RequestAborted))), "");

    private static async Task<IResult> SendContact(bool clientApp, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        await mediator.Send(new SendContact(clientApp, new LaravelValidationData(http.LaravelInput()), user is null ? null : checked((ulong)user.Id), locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("message", LaravelTranslator.Default.Get("api.messages.send_successfully", locale.Value))));
    }

    private static async Task<IResult> Settings(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var page = await mediator.Send(new SettingPageQuery(LaravelPaginator.CurrentPage(http.LaravelInput().Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(s => (object?)Setting(s)).ToList(), page.Total, page.PerPage, page.Page,
            LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> SaveSettings(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var settings = await mediator.Send(new SaveSettings(new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.List(settings.Select(s => (object?)Setting(s)))), ("status", "success"),
            ("message", LaravelTranslator.Default.Get("app/driver.auth.personal_info_added_successfully", locale.Value))));
    }

    /// <summary><c>SettingResource</c>: <c>{id, key, value (string)}</c>.</summary>
    private static PhpMap Setting(SettingView setting) => Php.Obj(("id", setting.Id), ("key", setting.Key), ("value", setting.Value ?? ""));

    private static PhpJsonResult Collection(IEnumerable<PhpMap> items) =>
        new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));

    private static PhpJsonResult Single(PhpMap item, string message) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)));

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
