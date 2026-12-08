using System.Security.Cryptography;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Home;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Home;

/// <summary>S-053: the dashboard statistics, the provider's home and the provider's reject reasons.</summary>
public static class HomeEndpoints
{
    public static IEndpointRouteBuilder MapHome(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        routes.MapDashboard().RequireLaravelAuth().MapGet("/api/dashboard/statistics", Statistics);
        routes.MapLaravelApi().RequireLaravelAuth().MapGet("/api/provider/home", ProviderHomeAsync);

        // Laravel declares it outside the provider's auth group: no login, like the client's.
        routes.MapLaravelApi().MapGet("/api/provider/reject_reasons", ClientCatalogEndpoints.RejectReasons);
        return routes;
    }

    /// <summary>StatisticsResource collection: <c>id</c> is Laravel's <c>rand(0, 999)</c>; counts are ints, earnings numbers or null.</summary>
    private static async Task<IResult> Statistics(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var rows = await mediator.Send(new DashboardStatistics(), http.RequestAborted);
        var data = rows.Select(r => (object?)Php.Obj(
            ("id", (long)RandomNumberGenerator.GetInt32(1000)),
            ("title", LaravelTranslator.Default.Get("dashboard.statistics." + r.Key, locale.Value)),
            ("count", r.Route is null ? (double?)r.Value : (long)r.Value!.Value),
            ("route", r.Route),
            ("is_active", 1L)));
        return new PhpJsonResult(Php.Obj(("data", Php.List(data)), ("status", "success"), ("message", "")));
    }

    /// <summary>
    /// Laravel <c>Provider/Home/HomeController@index</c>. An account without a store (a client's token) fails as Laravel's
    /// <c>SimpleProviderResource(null)</c> does inside <c>response()-&gt;json</c>: 500.
    /// </summary>
    private static async Task<IResult> ProviderHomeAsync(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var store = await mediator.Send(new FindProviderStore(user.Id), http.RequestAborted);
        if (store is null)
        {
            return LaravelErrors.ServerError();
        }

        var paying = await mediator.Send(new ProviderArrears(user.Id), http.RequestAborted);
        var home = await mediator.Send(new ProviderHome(user.Id), http.RequestAborted);
        var root = http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
        var p = store.Provider;
        var provider = Php.Obj(
            ("id", p.Id),
            ("store_name", CountryResources.Nullable(p.StoreName)),
            ("image", ClientCatalogEndpoints.StoreImage(p, root, disk)),
            ("location_instruction", CountryResources.Nullable(p.LocationInstruction)),
            ("lat", (double?)p.Lat),
            ("lng", (double?)p.Lng),
            ("location_description", CountryResources.Nullable(p.LocationDescription)),
            ("is_open", p.IsOpen),
            ("is_pay_his_arrears", paying));

        // Provider/Home/ProductMediaResource: product images under the product, variant images under the variant.
        var images = home.Images.Select(i => (object?)Php.Obj(
            ("id", i.Id),
            ("image", disk.Url(ProviderListingHandlers.ImagePath(i.ProductId, i.Option == "product" ? null : i.ProductVariantId, i.File), root))));
        string T(string key) => LaravelTranslator.Default.Get(key, locale.Value);
        var data = Php.List(
        [
            Php.Obj(("type", "provider_data"), ("text", null), ("data", provider)),

            // Laravel: listed variants less the images shown (it can go negative), or 0 without listings.
            Php.Obj(("type", "products"), ("text", T("api.messages.products")), ("data", Php.List(images)),
                ("count", home.ListedVariants > 0 ? (long)(home.ListedVariants - home.Images.Count) : 0L)),
            Php.Obj(("type", "balance"), ("text", T("api.messages.balance")), ("data", null), ("wallet", (double)(home.Balance ?? 0m)),
                ("currency", T("api.messages.EGP"))),
            Php.Obj(("type", "finance_request"), ("text", T("api.messages.finance_request")), ("data", null)),
        ]);
        return new PhpJsonResult(Php.Obj(("data", data), ("status", "success"), ("message", "")));
    }
}
