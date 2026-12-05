using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Cities;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.Districts;
using Ewan.Application.Localization;
using Mediator;

namespace Ewan.API.Endpoints.Districts;

/// <summary>S-018: <c>Api/Provider/Help/DistrictController</c> and <c>Api/Dashboard/District/DistrictController</c>.</summary>
public static class DistrictEndpoints
{
    public static IEndpointRouteBuilder MapDistricts(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        routes.MapLaravelApi().MapGet("/api/provider/city/{city_id}/districts", OfCity);

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/districts", Index);
        dashboard.MapPost("/api/dashboard/districts", Store);
        dashboard.MapGet("/api/dashboard/districts_without_pagination", WithoutPagination);
        dashboard.MapGet("/api/dashboard/districts/{district}", Show);
        dashboard.MapMethods("/api/dashboard/districts/{district}", ["PUT", "PATCH"], Update);
        dashboard.MapDelete("/api/dashboard/districts/{district}", Destroy);
        return routes;
    }

    /// <summary><c>Api/Provider/Help/DistrictResource</c>: <c>{id, name}</c> with <c>(string)</c> name.</summary>
    private static async Task<IResult> OfCity(string city_id, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var districts = await mediator.Send(new DistrictsOfCity(Id(city_id)), http.RequestAborted);
        return Collection(districts.Select(d => Php.Obj(("id", d.Id), ("name", d.Texts.GetValueOrDefault(locale.Value).Name ?? ""))));
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new DistrictPageQuery(input.GetString("keyword"), input.GetString("city_id"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(d => (object?)CountryResources.SimpleDistrict(d, locale.Value)).ToList(),
            page.Total, page.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> WithoutPagination(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var districts = await mediator.Send(new AllDistricts(), http.RequestAborted);
        return Collection(districts.Select(d => CountryResources.SimpleDistrict(d, locale.Value)));
    }

    private static async Task<IResult> Show(string district, HttpContext http, IMediator mediator, RequestLocale locale) =>
        Single(Full(await mediator.Send(new FindDistrict(Id(district)), http.RequestAborted), locale.Value), "");

    private static Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale) =>
        Save(null, "dashboard.messages.success_add", http, mediator, locale);

    private static Task<IResult> Update(string district, HttpContext http, IMediator mediator, RequestLocale locale) =>
        Save(Id(district), "dashboard.messages.success_update", http, mediator, locale);

    private static async Task<IResult> Save(long? id, string messageKey, HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var saved = await mediator.Send(new SaveDistrict(id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        return Single(Full(saved, locale.Value), LaravelTranslator.Default.Get(messageKey, locale.Value));
    }

    private static async Task<IResult> Destroy(string district, HttpContext http, IMediator mediator, RequestLocale locale) =>
        await mediator.Send(new DestroyDistrict(Id(district)), http.RequestAborted)
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))))
            : new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", locale.Value))), StatusCodes.Status422UnprocessableEntity);

    /// <summary><c>Api/Dashboard/District/DistrictResource</c>: fields, nested SimpleCityResource, then <c>{name, slug}</c> per locale.</summary>
    private static PhpMap Full(DistrictView district, string locale)
    {
        var resource = Php.Obj(
            ("id", district.Id),
            ("area", Php.List(district.Area.Select(p => (object?)Php.Obj(("lat", p.Lat), ("lng", p.Lng))))),
            ("city", CountryResources.SimpleCity(district.City, locale)),
            ("short_name", CountryResources.Nullable(district.ShortName)),
            ("postal_code", CountryResources.Nullable(district.PostalCode)),
            ("created_at", CountryResources.Date(district.CreatedAtUtc)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var (name, slug) = district.Texts.GetValueOrDefault(code);
            resource.Set(code, Php.Obj(("name", CountryResources.Nullable(name)), ("slug", CountryResources.Nullable(slug))));
        }

        return resource;
    }

    private static long Id(string value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    private static PhpJsonResult Collection(IEnumerable<PhpMap> items) =>
        new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", "")));

    private static PhpJsonResult Single(PhpMap item, string message) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)));
}
