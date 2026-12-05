using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Countries;

/// <summary>
/// S-016: <c>Api/Client/Help/CountryController</c>, <c>Api/Provider/Help/CountryController</c> and
/// <c>Api/Dashboard/Country/CountryController</c> with Laravel's URIs and resources.
/// </summary>
public static class CountryEndpoints
{
    public static IEndpointRouteBuilder MapCountries(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        api.MapGet("/api/client/countries", AppList);
        api.MapGet("/api/provider/countries", AppList);

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/countries", Index);
        dashboard.MapPost("/api/dashboard/countries", Store);
        dashboard.MapGet("/api/dashboard/countries_without_pagination", WithoutPagination);
        dashboard.MapGet("/api/dashboard/countries/{country}", Show);
        dashboard.MapMethods("/api/dashboard/countries/{country}", ["PUT", "PATCH"], Update);
        dashboard.MapDelete("/api/dashboard/countries/{country}", Destroy);
        dashboard.MapGet("/api/dashboard/country/{country}/cities", Cities);
        return routes;
    }

    private static async Task<IResult> AppList(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var countries = await mediator.Send(new AllCountries(), http.RequestAborted);
        return Collection(countries.Select(c => CountryResources.App(c, locale.Value, Root(http), disk)));
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new CountryPageQuery(input.GetString("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(c => (object?)CountryResources.Simple(c, locale.Value, Root(http), disk)).ToList(),
            page.Total, page.PerPage, page.Page, Url(http), locale.Value, Success("")));
    }

    private static async Task<IResult> WithoutPagination(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var countries = await mediator.Send(new AllCountries(), http.RequestAborted);
        return Collection(countries.Select(c => CountryResources.Simple(c, locale.Value, Root(http), disk)));
    }

    private static async Task<IResult> Show(string country, HttpContext http, IMediator mediator, IPublicDisk disk) =>
        Single(CountryResources.Full(await mediator.Send(new FindCountry(Id(country)), http.RequestAborted), Root(http), disk), "");

    private static async Task<IResult> Cities(string country, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var cities = await mediator.Send(new CountryCities(Id(country)), http.RequestAborted);
        return Collection(cities.Select(c => CountryResources.SimpleCity(c, locale.Value)));
    }

    private static Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Save(null, "dashboard.messages.success_add", http, mediator, locale, disk);

    private static Task<IResult> Update(string country, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Save(Id(country), "dashboard.messages.success_update", http, mediator, locale, disk);

    private static async Task<IResult> Save(long? id, string messageKey, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveCountry(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return saved is null
            ? new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", Trans("dashboard/api.update.fail", locale.Value))), StatusCodes.Status422UnprocessableEntity)
            : Single(CountryResources.Full(saved, Root(http), disk), Trans(messageKey, locale.Value), created: id is null);
    }

    private static async Task<IResult> Destroy(string country, HttpContext http, IMediator mediator, RequestLocale locale) =>
        await mediator.Send(new DestroyCountry(Id(country)), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", Trans("dashboard.messages.deleted_successfully", locale.Value))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", Trans("dashboard.messages.something_went_wrong_please_try_again", locale.Value))), StatusCodes.Status422UnprocessableEntity);

    /// <summary>A route id Laravel would bind; anything else finds nothing (<c>findOrFail</c> → 404).</summary>
    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static PhpJsonResult Collection(IEnumerable<PhpMap> items) =>
        new PhpJsonResult(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));

    /// <summary>A resource response; <paramref name="created"/> = Laravel's 201 for a model created in this request.</summary>
    private static PhpJsonResult Single(PhpMap item, string message, bool created = false) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)), created ? StatusCodes.Status201Created : StatusCodes.Status200OK);

    private static PhpMap Success(string message) => Php.Obj(("status", "success"), ("message", message));

    private static string Trans(string key, string locale) => LaravelTranslator.Default.Get(key, locale);

    /// <summary>The request root (scheme + host) Laravel's <c>asset()</c> / <c>url()</c> build on.</summary>
    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();

    /// <summary><c>$request-&gt;url()</c>: the paginator's path.</summary>
    private static string Url(HttpContext http) => LaravelAuth.RequestUrl(http.Request);
}
