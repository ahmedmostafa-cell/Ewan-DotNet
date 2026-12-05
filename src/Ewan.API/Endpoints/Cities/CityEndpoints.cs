using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Cities;
using Ewan.Application.Features.Countries;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Cities;

/// <summary>
/// S-017: <c>Api/Client|Provider/Help/CityController</c> and <c>Api/Dashboard/City/CityController</c> with Laravel's URIs
/// and resources.
/// </summary>
public static class CityEndpoints
{
    public static IEndpointRouteBuilder MapCities(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        api.MapGet("/api/client/country/{country_id}/cities", OfCountry);
        api.MapGet("/api/provider/country/{country_id}/cities", OfCountry);
        api.MapGet("/api/client/all_cities", All);

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/cities", Index);
        dashboard.MapPost("/api/dashboard/cities", Store);
        dashboard.MapGet("/api/dashboard/cities_without_pagination", WithoutPagination);
        dashboard.MapGet("/api/dashboard/cities/{city}", Show);
        dashboard.MapMethods("/api/dashboard/cities/{city}", ["PUT", "PATCH"], Update);
        dashboard.MapDelete("/api/dashboard/cities/{city}", Destroy);
        dashboard.MapGet("/api/dashboard/city/{city}/districts", Districts);
        return routes;
    }

    private static async Task<IResult> OfCountry(string country_id, HttpContext http, IMediator mediator, RequestLocale locale) =>
        AppList(await mediator.Send(new CitiesOfCountry(Id(country_id)), http.RequestAborted), locale.Value);

    private static async Task<IResult> All(HttpContext http, IMediator mediator, RequestLocale locale) =>
        AppList(await mediator.Send(new AllCities(), http.RequestAborted), locale.Value);

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new CityPageQuery(input.GetString("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(c => (object?)CountryResources.SimpleCity(c, locale.Value)).ToList(),
            page.Total, page.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> WithoutPagination(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var cities = await mediator.Send(new AllCities(), http.RequestAborted);
        return Collection(cities.Select(c => CountryResources.SimpleCity(c, locale.Value)));
    }

    private static async Task<IResult> Show(string city, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Single(Full(await mediator.Send(new FindCity(Id(city)), http.RequestAborted), locale.Value, http, disk), "");

    private static async Task<IResult> Districts(string city, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var districts = await mediator.Send(new CityDistricts(Id(city)), http.RequestAborted);
        return Collection(districts.Select(d => Php.Obj(
            ("id", d.Id),
            ("city", CountryResources.SimpleCity(d.City, locale.Value)),
            ("name", CountryResources.Nullable(d.Names.GetValueOrDefault(locale.Value))),
            ("slug", null), // District translates only 'name': $this->slug reads a column that does not exist
            ("short_name", null), // no column in the new schema yet (S-018 adds it)
            ("postal_code", null),
            ("created_at", CountryResources.Date(d.CreatedAtUtc)))));
    }

    private static Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Save(null, "dashboard.messages.success_add", http, mediator, locale, disk);

    private static Task<IResult> Update(string city, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        Save(Id(city), "dashboard.messages.success_update", http, mediator, locale, disk);

    private static async Task<IResult> Save(long? id, string messageKey, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveCity(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return Single(Full(saved, locale.Value, http, disk), LaravelTranslator.Default.Get(messageKey, locale.Value));
    }

    private static async Task<IResult> Destroy(string city, HttpContext http, IMediator mediator, RequestLocale locale) =>
        await mediator.Send(new DestroyCity(Id(city)), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))), StatusCodes.Status422UnprocessableEntity);

    /// <summary><c>Api/Dashboard/City/CityResource</c>: fields, nested SimpleCountryResource, then <c>{name, slug}</c> per locale.</summary>
    private static PhpMap Full(CityDetail detail, string locale, HttpContext http, IPublicDisk disk)
    {
        var city = detail.City;
        var resource = Php.Obj(
            ("id", city.Id),
            ("area", Php.List(city.Area.Select(p => (object?)Php.Obj(("lat", p.Lat), ("lng", p.Lng))))),
            ("country", CountryResources.Simple(detail.Country, locale, http.Request.Scheme + "://" + http.Request.Host.ToUriComponent(), disk)),
            ("is_shapping", city.IsShipping),
            ("short_name", CountryResources.Nullable(city.ShortName)),
            ("postal_code", CountryResources.Nullable(city.PostalCode)),
            ("shipping_price", (double)city.ShippingPrice),
            ("created_at", CountryResources.Date(city.CreatedAtUtc)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var (name, slug) = city.Texts.GetValueOrDefault(code);
            resource.Set(code, Php.Obj(("name", CountryResources.Nullable(name)), ("slug", CountryResources.Nullable(slug))));
        }

        return resource;
    }

    /// <summary><c>Api/Client|Provider/Help/CityResource</c>: <c>{id, name}</c> with <c>(string)</c> name.</summary>
    private static PhpJsonResult AppList(IReadOnlyList<CityView> cities, string locale) =>
        Collection(cities.Select(c => Php.Obj(("id", c.Id), ("name", c.Texts.GetValueOrDefault(locale).Name ?? ""))));

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static PhpJsonResult Collection(IEnumerable<PhpMap> items) =>
        new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));

    private static PhpJsonResult Single(PhpMap item, string message) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)));
}
