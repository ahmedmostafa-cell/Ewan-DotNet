using System.Globalization;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Auth;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Orders;
using Ewan.API.Endpoints.Products;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Products;
using Ewan.Application.Features.Ratings;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Ratings;

/// <summary>
/// S-048: client ratings (list per variant, rate, show, own), the provider's, the dashboard's. G-02: the store's list adds the
/// photos, the rater and the order (B3); the dashboard's a star filter and the window's summary (B4); a new rating notifies the store (B5).
/// </summary>
public static class RatingEndpoints
{
    public static IEndpointRouteBuilder MapRatings(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapGet("/api/client/rates/{provider_product_detail_id}", VariantIndex);
        api.MapPost("/api/client/rates", Store);
        api.MapGet("/api/client/rates/show/{rate_id}", Show);
        api.MapGet("/api/client/my_rates", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
            OwnAsync(false, http, mediator, locale, auth, disk));
        api.MapGet("/api/provider/my_rates", (HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk) =>
            OwnAsync(true, http, mediator, locale, auth, disk));

        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        dashboard.MapGet("/api/dashboard/rates", DashboardIndex);
        dashboard.MapGet("/api/dashboard/rates/{rate}", DashboardShow);
        dashboard.MapDelete("/api/dashboard/rates/{rate}", DashboardDestroy);
        return routes;
    }

    private static async Task<IResult> VariantIndex(string provider_product_detail_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth,
        IPublicDisk disk)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var found = await mediator.Send(new ListVariantRatings(provider_product_detail_id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var data = new List<object?>();
        foreach (var view in found.Ratings)
        {
            data.Add(await RateAsync(view, root, http, mediator, locale, disk));
        }

        // PHP divisions: an exact one is an integer, any other a float; no ratings print 0.
        var count = found.Rates.Count;
        object Share(int stars)
        {
            var hits = found.Rates.Count(r => r == stars);
            return count == 0 ? 0L : hits % count == 0 ? hits / count * 100L : (double)hits / count * 100;
        }

        return new PhpJsonResult(Php.Obj(
            ("data", Php.List(data)),
            ("status", "success"),
            ("message", ""),
            ("num_of_reviews", (long)count),
            ("avg_rate", count == 0 ? 0L : found.Rates.Sum(r => (double)r) / count),
            ("five_stars", Share(5)),
            ("four_stars", Share(4)),
            ("three_stars", Share(3)),
            ("two_stars", Share(2)),
            ("one_star", Share(1))));
    }

    private static async Task<IResult> Store(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk, INotificationWriter notifications,
        IPushNotifier push)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var stored = await mediator.Send(new StoreRating(new LaravelValidationData(http.LaravelInput()), user.Id, locale.Value), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);

        // G-02 decision 4: a new rating tells the store once; replacing it (S-048 decision 2) does not.
        if (stored.Created && stored.View.Provider is { } store)
        {
            await NotifyStoreAsync(stored.View, user, store, root, disk, notifications, push, http.RequestAborted);
        }

        return new PhpJsonResult(Php.Obj(("data", await RateAsync(stored.View, root, http, mediator, locale, disk)), ("status", "success"), ("message", "")));
    }

    /// <summary>
    /// G-02 decision 5: the store's database <c>Rate\NewRateNotification</c> (the client as <c>sender_data</c>, texts in both
    /// locales, <c>notify_id</c> = the rating) and its push in the store's locale. A whole rate prints without decimals.
    /// </summary>
    private static async Task NotifyStoreAsync(RatingView view, User client, User store, string root, IPublicDisk disk, INotificationWriter notifications,
        IPushNotifier push, CancellationToken cancellationToken)
    {
        var rating = view.Rating;
        var rate = rating.Rate.ToString("0.##", CultureInfo.InvariantCulture);
        string Text(string part, string locale) => LaravelTranslator.Default.Get("api.rates.notifications.new." + part, locale,
            new Dictionary<string, string> { ["product"] = view.Listing.Product?.Text(locale).Name ?? "", ["rate"] = rate });
        PhpMap Both(string part) => Php.Obj(("ar", Text(part, "ar")), ("en", Text(part, "en")));
        var data = Php.Obj(("sender_data", Php.Obj(("id", client.Id), ("full_name", client.FullName), ("avatar", ClientOrderEndpoints.Avatar(client, root, disk)))),
            ("title", Both("title")), ("body", Both("body")), ("notify_type", "new_rate"), ("notify_status", null), ("notify_id", rating.Id));
        await notifications.WriteAsync(@"App\Notifications\Rate\NewRateNotification", (ulong)store.Id, PhpJson.Serialize(data), cancellationToken);
        await push.PushAsync(Text("title", store.Locale), Text("body", store.Locale), [(ulong)store.Id], PushData.Of("new_rate", null, rating.Id), cancellationToken);
    }

    private static async Task<IResult> Show(string rate_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowRating(rate_id, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", await RateAsync(view, ProviderProductEndpoints.Root(http), http, mediator, locale, disk)), ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> OwnAsync(bool asProvider, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var views = await mediator.Send(new ListOwnRatings(user.Id, asProvider), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(Php.Obj(("data", Php.List(views.Select(v => (object?)MyRate(v, asProvider, root, locale.Value, disk)))), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> DashboardIndex(HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        string? Text(string key) => input.Get(key) is { } value ? PhpInput.Text(value) : null;
        var found = await mediator.Send(new ListDashboardRatings(Text("from_date"), Text("to_date"), LaravelPaginator.CurrentPage(input.Get("page")), Stars(input.Get("rate"))),
            http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        var data = new List<object?>();
        foreach (var view in found.Ratings)
        {
            data.Add(await DashboardRateAsync(view, root, http, mediator, locale, disk));
        }

        var summary = found.Summary;
        var counts = Php.Obj(Enumerable.Range(1, 5).Select(n => (n.ToString(CultureInfo.InvariantCulture), (object?)summary.Counts[n - 1])).ToArray());
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(data, found.Total, RatingHandlers.PerPage, found.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", ""),
                ("summary", Php.Obj(("total", summary.Total), ("average", (double)summary.Average), ("counts", counts))))));
    }

    /// <summary>
    /// G-02 decision 2: <c>rate</c> as one value or a list (<c>rate[]=</c>); whole stars 1–5 are kept, anything else is ignored
    /// (so a list of nothing valid matches nothing); absent or empty is no filter (null).
    /// </summary>
    private static List<int>? Stars(object? rate)
    {
        if (rate is not PhpMap && PhpInput.Text(rate).Length == 0)
        {
            return null;
        }

        var values = rate is PhpMap list ? list.Entries.Select(e => e.Value) : [rate];
        return values.Select(v => int.TryParse(PhpInput.Text(v), NumberStyles.None, CultureInfo.InvariantCulture, out var star) ? star : 0)
            .Where(star => star is >= 1 and <= 5).Distinct().ToList();
    }

    private static async Task<IResult> DashboardShow(string rate, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth, IPublicDisk disk)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new ShowDashboardRating(rate), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", await DashboardRateAsync(view, ProviderProductEndpoints.Root(http), http, mediator, locale, disk)), ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> DashboardDestroy(string rate, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new DeleteDashboardRating(rate), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null),
            ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));
    }

    /// <summary>Client <c>RateTitleResource</c>: the title in the request's locale.</summary>
    private static PhpMap? Title(RatingView view, string locale) => view.Title is { } title
        ? Php.Obj(("id", title.Id), ("title", title.Translations.FirstOrDefault(t => t.Locale == locale)?.Name))
        : null;

    /// <summary>Laravel keeps <c>emoji</c> in a string column: printed as a string.</summary>
    private static string? Emoji(RatingView view) => view.Rating.Emoji?.ToString(CultureInfo.InvariantCulture);

    /// <summary>Client <c>ProviderProductRateResource</c>: a deleted rater is a null resource (null).</summary>
    private static async Task<PhpMap> RateAsync(RatingView view, string root, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var r = view.Rating;
        return Php.Obj(
            ("id", r.Id),
            ("user", view.User is { } user ? await ClientAuthEndpoints.SimpleUser(user, null, http, mediator, locale, disk) : null),
            ("rate_title", Title(view, locale.Value)),
            ("rate", (long)r.Rate),
            ("review", r.Review),
            ("emoji", Emoji(view)),
            ("images", ClientCatalogEndpoints.RatingImages(r.Images, root, disk)),
            ("created_at", CountryResources.Date(r.CreatedAt)));
    }

    /// <summary>
    /// <c>MyRateResource</c>: the rated variant with its product's name and first image (<c>ProductMediaResource</c>, null without one).
    /// G-02 decision 1: the store's list adds the photos, the rater (<c>{id, full_name, avatar}</c>, null once deleted) and the order.
    /// </summary>
    private static PhpMap MyRate(RatingView view, bool asProvider, string root, string locale, IPublicDisk disk)
    {
        var r = view.Rating;
        var product = view.Listing.Product;
        var image = product is null || product.Images.Count == 0 ? null : product.Images[0];
        var item = Php.Obj(
            ("id", r.Id),
            ("provider_product", Php.Obj(
                ("id", r.ProviderListingVariantId),
                ("name", product is null ? null : product.Text(locale).Name ?? ""),
                ("media", image is null ? null : Php.Obj(
                    ("id", image.Id),
                    ("image", disk.Url(ProviderListingHandlers.ImagePath(image.ProductId, image.Option == "product" ? null : image.VariantId, image.File), root)))))),
            ("rate_title", Title(view, locale)),
            ("rate", (long)r.Rate),
            ("review", r.Review),
            ("created_at", CountryResources.Date(r.CreatedAt)));
        if (asProvider)
        {
            item.Set("images", ClientCatalogEndpoints.RatingImages(r.Images, root, disk));
            item.Set("user", view.User is { } user
                ? Php.Obj(("id", user.Id), ("full_name", user.FullName), ("avatar", ClientOrderEndpoints.Avatar(user, root, disk)))
                : null);
            item.Set("order", Php.Obj(("id", r.OrderId)));
        }

        return item;
    }

    /// <summary>
    /// Dashboard <c>ProviderProductRateResource</c>: the client <c>SimpleProviderResource</c> and <c>SimpleUserResource</c>, the client
    /// <c>SimpleOrderResource</c>, the provider <c>SimpleProductResource</c> of the listing; no <c>created_at</c>.
    /// </summary>
    private static async Task<PhpMap> DashboardRateAsync(RatingView view, string root, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var r = view.Rating;
        return Php.Obj(
            ("id", r.Id),
            ("provider", ClientCatalogEndpoints.SimpleProvider(view.Provider, root, disk)),
            ("user", view.User is { } user ? await ClientAuthEndpoints.SimpleUser(user, null, http, mediator, locale, disk) : null),
            ("order", ClientOrderEndpoints.SimpleOrder(view.Order!, root, locale.Value, disk)),
            ("provider_product", ProviderProductEndpoints.SimpleProduct(view.Listing, locale.Value, root, disk)),
            ("product_id", view.Listing.ProductId),
            ("rate_title", Title(view, locale.Value)),
            ("rate", (long)r.Rate),
            ("review", r.Review),
            ("emoji", Emoji(view)),
            ("images", ClientCatalogEndpoints.RatingImages(r.Images, root, disk)));
    }
}
