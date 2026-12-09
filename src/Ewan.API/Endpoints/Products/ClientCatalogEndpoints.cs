using System.Globalization;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Auth;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Mediator;

namespace Ewan.API.Endpoints.Products;

/// <summary>
/// S-039: the client app's public catalogue — home, stores, categories, filters, product lists, the product page,
/// search and the guest search history.
/// </summary>
public static class ClientCatalogEndpoints
{
    private const string Avatar = "/dashboardAssets/images/backgrounds/avatar.jpg";

    private static readonly string[] SortKeys = ["top_rate", "price_low_to_high", "price_high_to_low", "new_arrival", "most_popular", "recommended"];

    public static IEndpointRouteBuilder MapClientCatalog(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi();
        api.MapGet("/api/client/home", Home);
        api.MapGet("/api/client/providers", Providers);
        api.MapGet("/api/client/providers/{user}", ProviderDetails);
        api.MapGet("/api/client/categories/{id}", SubCategories);
        api.MapGet("/api/client/get_categories", MainCategories);
        api.MapGet("/api/client/rate_titles", RateTitles);
        api.MapGet("/api/client/reject_reasons", RejectReasons);
        api.MapGet("/api/client/category/{category_id}/filter", Filter);
        api.MapGet("/api/client/category/{id}/products", CategoryProducts);
        api.MapGet("/api/client/products/search", Search);
        api.MapGet("/api/client/products/{id}", Show);

        // Approved addition (D23, analysis 10 FN-1/R-46): Flutter release builds open product details here; no Laravel
        // branch defined it (404). Same handler, same payload as v1. Owner S-039; served from S-055, which found it missing.
        api.MapGet("/api/v2/client/products/{id}", Show);
        api.MapGet("/api/client/get_search_history", History);
        api.MapGet("/api/client/clear_search_history", ClearHistory);
        api.MapGet("/api/client/provider/{user}/category/{category}/products", ProviderCategoryProducts);
        api.MapGet("/api/client/favourites", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            Favourites(false, http, mediator, locale, disk, auth));
        api.MapGet("/api/v2/client/favourites", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            Favourites(true, http, mediator, locale, disk, auth));
        api.MapPost("/api/client/products/{provider_product_detail_id}/fav", (string provider_product_detail_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) =>
            Fav(provider_product_detail_id, false, http, mediator, locale, auth));
        api.MapPost("/api/v2/client/products/{provider_product_detail_id}/fav", (string provider_product_detail_id, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth) =>
            Fav(provider_product_detail_id, true, http, mediator, locale, auth));
        return routes;
    }

    private static async Task<IResult> Home(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var home = await mediator.Send(new ClientHome(await ViewerAsync(http, auth)), http.RequestAborted);
        var code = locale.Value;
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(Php.Obj(
            ("data", Php.List([
                Section("sliders", null, Php.List(home.Sliders.Select(s => (object?)Slider(s, code, root, disk)))),
                Section("sub_category", null, Php.List(home.SubCategories.Select(c => (object?)SubCategory(home.Catalog, c, code, root, disk)))),
                Section("slider", null, home.Second is { } second ? Slider(second, code, root, disk) : null),
                Section("products", LaravelTranslator.Default.Get("api.messages.most_orders", code),
                    Php.List(home.MostOrders.Select(l => (object?)SimpleProduct(home.Products, l, code, root, disk)))),
                Section("slider", null, home.Third is { } third ? Slider(third, code, root, disk) : null)])),
            ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> Providers(HttpContext http, IMediator mediator, IPublicDisk disk)
    {
        var providers = await mediator.Send(new ClientProviders(http.LaravelInput().Get("city_id")), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return Collection(providers.Select(p => (object?)Store(p, root, disk)), null);
    }

    private static async Task<IResult> ProviderDetails(string user, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var view = await mediator.Send(new ClientProviderDetails(user, await ViewerAsync(http, auth)), http.RequestAborted);
        var code = locale.Value;
        var root = ProviderProductEndpoints.Root(http);
        var catalog = view.Catalog.Data.Catalog;
        var products = new List<object?>();
        foreach (var product in view.Products)
        {
            products.Add(Php.Obj(
                ("id", product.Product.Id),
                ("provider", SimpleProvider(view.Catalog.Seller(product.OwnerUserId).User, root, disk)),
                ("name", product.Product.Text(code).Name),
                ("desc", null),
                ("code", CountryResources.Nullable(product.Product.Code)),
                ("media", ProviderProductEndpoints.Media(product.Product.Images, root, disk)),
                ("product_details", await DetailsAsync(view.Catalog, product.Variants, http, mediator, locale, disk))));
        }

        // DetailedProviderResource on the user: no store fields of its own (user_id 0, store_name null).
        return Single(Php.Obj(
            ("id", view.User.Id),
            ("user_id", 0L),
            ("store_name", null),
            ("image", UserAvatar(view.User, root, disk)),
            ("categories", Php.List(view.Mains.Select(m => (object?)ProviderCategory(catalog, m, view.Subs.Select(s => (object?)ProviderCategory(catalog, s,
                catalog.Children(s).Select(c => (object?)CategoryEndpoints.App(catalog, c, code, root, disk, null)), code, root, disk)), code, root, disk)))),
            ("products", Php.List(products))), null);
    }

    /// <summary>Client <c>Provider/ProviderCategoryResource</c> (and ProviderSubCategoryResouurce): the category's counts and the given sub-categories.</summary>
    private static PhpMap ProviderCategory(CategoryCatalog catalog, CategoryNode node, IEnumerable<object?> subs, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", node.Id),
        ("name", PhpInput.Text(node.Text(locale).Name)),
        ("image", CategoryEndpoints.Image(node, root, disk)),
        ("count_of_children", (long)catalog.CountOfChildren(node)),
        ("sub_categories", Php.List(subs)));

    private static async Task<IResult> SubCategories(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var selection = await mediator.Send(new ClientSubCategories(id), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return Collection(selection.Items.Select(c => (object?)CategoryEndpoints.App(selection.Catalog, c, locale.Value, root, disk, null)), null);
    }

    private static async Task<IResult> MainCategories(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var list = await mediator.Send(new ClientMainCategories(http.LaravelInput().Get("provider_id")), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return Collection(list.Items.Select(c => (object?)CategoryEndpoints.App(list.Catalog, c, locale.Value, root, disk, list.Only)), null);
    }

    private static async Task<IResult> RateTitles(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var titles = await mediator.Send(new ClientRateTitles(), http.RequestAborted);
        return Collection(titles.Select(t => (object?)Php.Obj(("id", t.Id), ("title", t.Names.GetValueOrDefault(locale.Value)))), "");
    }

    /// <summary>Help <c>RejectReasonResource</c> list (client and provider <c>reject_reasons</c>, no login).</summary>
    internal static async Task<IResult> RejectReasons(HttpContext http, IMediator mediator, RequestLocale locale)
    {
        var reasons = await mediator.Send(new ClientRejectReasons(http.LaravelInput().Get("type")), http.RequestAborted);
        return Collection(reasons.Select(r =>
        {
            var text = r.Texts.GetValueOrDefault(locale.Value);
            return (object?)Php.Obj(
                ("id", r.Id),
                ("name", PhpInput.Text(text.Name)),
                ("type", CountryResources.Nullable(r.Type)),
                ("desc", CountryResources.Nullable(text.Desc)),
                ("created_at", CountryResources.Date(r.CreatedAt)));
        }), "");
    }

    private static async Task<IResult> Filter(string category_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var node = (await mediator.Send(new FindCategory(Id(category_id)), http.RequestAborted)).Items[0];
        var bundle = await mediator.Send(new CategoriesFeatures([node.Id]), http.RequestAborted);
        var prices = await mediator.Send(new ClientPriceRange(node.Id), http.RequestAborted);
        var root = bundle.Catalog.Root(node);
        var code = locale.Value;
        var host = ProviderProductEndpoints.Root(http);

        // FeatureResource reads feature_id/value_id from the Feature model (Laravel: always nulls); the feature itself is
        // printed here and the value stays null (S-039 decision 2). The sort list is merged into data (additional()).
        return new PhpJsonResult(Php.Obj(
            ("data", Php.Obj(
                ("sizes", Php.List(root.HaveSize ? bundle.Sizes.Select(s => (object?)ProviderProductEndpoints.Size(s, code)) : [])),
                ("features", Php.List(bundle.Features.Select(f => (object?)Php.Obj(
                    ("feature", Php.Obj(("id", f.Id), ("name", PhpInput.Text(f.Names.GetValueOrDefault(code))))),
                    ("value", null))))),
                ("min_price", (double)(prices.Min ?? 0)),
                ("max_price", (double)(prices.Max ?? 0)),
                ("currency", LaravelTranslator.Default.Get("api.messages.EGP", code)),
                ("colors", Php.List(root.HaveColor ? bundle.Colors.Select(c => (object?)ProviderProductEndpoints.Color(c, code, host, disk)) : [])),
                ("sort", Php.List(SortKeys.Select(k => (object?)Php.Obj(("key", k), ("value", LaravelTranslator.Default.Get("api.sort." + k, code)))))))),
            ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> CategoryProducts(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var input = http.LaravelInput();
        var arrays = new LaravelValidationData(input);
        var filters = new ClientProductFilters(input.GetString("sorted"), input.Get("from_price"), input.Get("to_price"), input.Get("provider_id"),
            arrays.Value("color_ids"), arrays.Value("size_ids"), arrays.Value("features"));
        var page = await mediator.Send(new ClientCategoryProducts(id, filters, await ViewerAsync(http, auth), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return Page(page, http, locale, disk, null);
    }

    private static async Task<IResult> Show(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth, ISettings settings)
    {
        var detail = await mediator.Send(new ClientShowListing(id, await ViewerAsync(http, auth)), http.RequestAborted);
        var code = locale.Value;
        var root = ProviderProductEndpoints.Root(http);
        var listing = detail.Listing;
        var provider = SimpleProvider(detail.Catalog.Seller(listing.ProviderUserId).User, root, disk);
        var details = await DetailsAsync(detail.Catalog, listing.Variants, http, mediator, locale, disk);
        PhpMap data;
        if (listing.Product is { } product)
        {
            var colors = product.Variants.Select(v => v.ColorId).OfType<long>().Distinct().Order()
                .Select(c => detail.Catalog.Data.Colors.GetValueOrDefault(c)).OfType<ColorDetail>();
            data = Php.Obj(
                ("id", listing.Id),
                ("provider", provider),
                ("name", PhpInput.Text(product.Text(code).Name)),
                ("color", Php.List(colors.Select(c => (object?)ProviderProductEndpoints.Color(c, code, root, disk)))),
                ("desc", CountryResources.Nullable(product.Text(code).Desc)),
                ("code", null),
                ("media", ProviderProductEndpoints.Media(product.Images, root, disk)),
                ("return_policy", await settings.GetAsync("return_policy_" + code, root, http.RequestAborted)),
                ("product_details", details));
        }
        else
        {
            data = Php.Obj(("id", listing.Id), ("provider", provider), ("name", null), ("desc", null), ("code", null), ("media", Php.List([])), ("product_details", details));
        }

        return new PhpJsonResult(Php.Obj(
            ("data", data),
            ("status", "success"),
            ("message", ""),
            ("products", Php.List(detail.Related.Select(l => (object?)SimpleProduct(detail.RelatedCatalog, l, code, root, disk))))));
    }

    private static async Task<IResult> Search(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var input = http.LaravelInput();
        var name = input.GetString("name");
        var page = LaravelPaginator.CurrentPage(input.Get("page"));
        switch (input.GetString("type"))
        {
            case "product":
                return Page(await mediator.Send(new ClientProductSearch(name, await ViewerAsync(http, auth), page), http.RequestAborted), http, locale, disk, "");
            case "provider":
                var stores = await mediator.Send(new ClientProviderSearch(name, input.GetString("guest_token"), page), http.RequestAborted);
                var user = await auth.UserAsync(http.RequestAborted);
                var categories = user is null ? Php.List([]) : await ProviderAuthEndpoints.Categories(user.Id, http, mediator, locale, disk);
                var paying = await mediator.Send(new ProviderArrears(user?.Id), http.RequestAborted);
                return new PhpJsonResult(LaravelPaginator.ResourceCollection(
                    stores.Items.Select(s => (object?)ProviderAuthEndpoints.ProviderResource(s, categories, paying, http, locale, disk)).ToList(),
                    stores.Total, ClientListingPage.PerPage, stores.Page, LaravelAuth.RequestUrl(http.Request), locale.Value,
                    Php.Obj(("status", "success"), ("message", ""))));
            default:
                // The controller returns nothing for another type: an empty 200 (S-039 decision 8).
                return Results.Content("", "text/html; charset=UTF-8");
        }
    }

    private static async Task<IResult> History(HttpContext http, IMediator mediator)
    {
        var history = await mediator.Send(new ClientSearchHistory(http.LaravelInput().GetString("guest_token")), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(
            ("data", Php.List(history.Mine.Select(s => (object?)Php.Obj(("id", s.Id), ("name", CountryResources.Nullable(s.Name)))))),
            ("popular", Php.List(history.Popular.Select(n => (object?)Php.Obj(("name", n))))),
            ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> ClearHistory(HttpContext http, IMediator mediator)
    {
        var input = http.LaravelInput();
        await mediator.Send(new ClearClientSearchHistory(input.GetString("guest_token"), input.Get("search_id")), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.List([])), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> ProviderCategoryProducts(string user, string category, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var page = await mediator.Send(new ClientProviderCategoryProducts(user, category), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return Collection(page.Items.Select(p => (object?)ProviderProductEndpoints.CatalogProduct(page.Data, p, locale.Value, root, disk)), "");
    }

    /// <summary>S-040 <c>favourites</c>: FavouriteProductDetailResource of each favourite.</summary>
    private static async Task<IResult> Favourites(bool verifiedOnly, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var list = await mediator.Send(new ClientFavourites(await ViewerAsync(http, auth), verifiedOnly), http.RequestAborted);
        var code = locale.Value;
        var root = ProviderProductEndpoints.Root(http);
        return Collection(list.Items.Select(item =>
        {
            var v = item.Variant;
            var listing = item.Listing;
            var color = v.Variant?.ColorId is { } colorId ? list.Catalog.Data.Colors.GetValueOrDefault(colorId) : null;
            var size = v.Variant?.SizeId is { } sizeId ? list.Catalog.Data.Sizes.GetValueOrDefault(sizeId) : null;
            return (object?)Php.Obj(
                ("id", v.Id),
                ("quantity", (double)v.Quantity),
                ("price", (double)v.Price),
                ("is_offer", v.IsOffer),
                ("percentage", (double)(v.Percentage ?? 0)),
                ("price_after", (double)(v.PriceAfter ?? 0)),
                ("currency", LaravelTranslator.Default.Get("api.messages.EGP", code)),
                ("color", color is null ? null : ProviderProductEndpoints.Color(color, code, root, disk)),
                ("size", size is null ? null : ProviderProductEndpoints.Size(size, code)),
                ("features", Features(list.Catalog.Names, v.Variant?.Features, code)),
                ("media", VariantMedia(v, root, disk)),
                ("is_fav", v.IsFav),
                ("rate", (double)v.RateAvg),
                ("product", Php.Obj(
                    ("id", listing.Id),
                    ("provider", SimpleProvider(list.Catalog.Seller(listing.ProviderUserId).User, root, disk)),
                    ("name", listing.Product is { } product ? PhpInput.Text(product.Text(code).Name) : null),
                    ("media", ProviderProductEndpoints.Media(listing.Product?.Images ?? [], root, disk)))));
        }), "");
    }

    /// <summary>S-040 <c>products/{id}/fav</c>: toggles the favourite; V2 refuses unverified products (422).</summary>
    private static async Task<IResult> Fav(string id, bool v2, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.UserAsync(http.RequestAborted);
        var result = await mediator.Send(new ToggleFavourite(id, new LaravelValidationData(http.LaravelInput()), user?.Id, v2, locale.Value), http.RequestAborted);
        return result.Unavailable
            ? new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get("api.messages.product_not_available", locale.Value))),
                StatusCodes.Status422UnprocessableEntity)
            : new PhpJsonResult(Php.Obj(("data", Php.Obj(("is_fav", result.IsFav))), ("status", "success"),
                ("message", LaravelTranslator.Default.Get("api.messages.edited_successfully", locale.Value))));
    }

    private static async Task<CatalogViewer> ViewerAsync(HttpContext http, LaravelAuth auth) =>
        new((await auth.UserAsync(http.RequestAborted))?.Id, http.LaravelInput().GetString("guest_token"));

    private static PhpMap Section(string type, string? text, object? data) => Php.Obj(("type", type), ("text", text), ("data", data));

    /// <summary>Client <c>Home/SliderResource</c>.</summary>
    private static PhpMap Slider(SliderView slider, string locale, string root, IPublicDisk disk)
    {
        var text = slider.Texts.GetValueOrDefault(locale) ?? new SliderText(null, null);
        return Php.Obj(
            ("id", slider.Id),
            ("name", CountryResources.Nullable(text.Name)),
            ("image", text.ImageFile is { } file ? disk.Url("images/sliders/" + file, root) : root + "/dashboardAssets/global/images/cover/consult-cover2.jpg"),
            ("category_id", slider.Category?.Id),
            ("category_name", slider.Category?.Text(locale).Name),
            ("provider", slider.Store is { } store ? Store(store, root, disk) : null));
    }

    /// <summary>Client <c>Help/SubCategoryResource</c>: the first five children, recursively.</summary>
    private static PhpMap SubCategory(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", node.Id),
        ("name", CountryResources.Nullable(node.Text(locale).Name)),
        ("image", CategoryEndpoints.Image(node, root, disk)),
        ("sub_categories", Php.List(catalog.Children(node).Take(5).Select(c => (object?)SubCategory(catalog, c, locale, root, disk)))));

    /// <summary>Client <c>Provider/ProviderResource</c>.</summary>
    private static PhpMap Store(Provider store, string root, IPublicDisk disk) => Php.Obj(
        ("id", store.Id),
        ("user_id", store.UserId),
        ("store_name", CountryResources.Nullable(store.StoreName)),
        ("image", StoreImage(store, root, disk)));

    /// <summary>Client <c>SimpleProductResource</c> on a listing.</summary>
    private static PhpMap SimpleProduct(ClientCatalog catalog, ClientListingView listing, string locale, string root, IPublicDisk disk)
    {
        var seller = catalog.Seller(listing.ProviderUserId);
        var store = seller.Store;

        // The lists that print this resource only hold listings of live products (whereHas('product')).
        var product = listing.Product!;
        return Php.Obj(
            ("id", listing.Id),
            ("user_id", listing.ProviderUserId * Convert.ToInt32(seller.User is not null)),
            ("provider", SimpleProvider(seller.User, root, disk)),
            ("store", store is null ? null : Php.Obj(
                ("id", store.Id),
                ("store_name", PhpInput.Text(store.StoreName)),
                ("is_open", (long)Convert.ToInt32(store.IsOpen)),
                ("phone_code", CountryResources.Nullable(store.PhoneCode)),
                ("phone", CountryResources.Nullable(store.Phone)),
                ("image", StoreImage(store, root, disk)))),
            ("name", PhpInput.Text(product.Text(locale).Name)),
            ("media", ProviderProductEndpoints.Media(product.Images, root, disk)),
            ("product_details", Php.List(listing.Variants.Select(v => (object?)Php.Obj(
                ("id", v.Id),
                ("quantity", (double)v.Quantity),
                ("price", (double)v.Price),
                ("is_offer", v.IsOffer),
                ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)),
                ("percentage", (double)(v.Percentage ?? 0)),
                ("price_after", (double)(v.PriceAfter ?? 0)),
                ("media", VariantMedia(v, root, disk)),
                ("is_fav", v.IsFav),
                ("rate", (double)v.RateAvg))))));
    }

    /// <summary>Client <c>ProviderProductDetailResource</c> of each listing variant, with its latest reviews.</summary>
    private static async Task<PhpMap> DetailsAsync(ClientCatalog catalog, IReadOnlyList<ClientVariantView> variants, HttpContext http, IMediator mediator,
        RequestLocale locale, IPublicDisk disk)
    {
        var code = locale.Value;
        var root = ProviderProductEndpoints.Root(http);
        var list = new List<object?>();
        foreach (var v in variants)
        {
            var reviews = new List<object?>();
            foreach (var review in v.Reviews)
            {
                reviews.Add(Php.Obj(
                    ("id", review.Id),
                    ("user", review.User is { } user ? await ClientAuthEndpoints.SimpleUser(user, null, http, mediator, locale, disk) : null),
                    ("rate_title", review.RateTitle is { } title ? Php.Obj(("id", review.RateTitleId), ("title", title.GetValueOrDefault(code))) : null),
                    ("rate", (long)review.Rate),
                    ("review", review.Review),
                    ("emoji", review.Emoji?.ToString(CultureInfo.InvariantCulture)),
                    ("images", ReviewImages(review, root, disk)),
                    ("created_at", CountryResources.Date(review.CreatedAt))));
            }

            var size = v.Variant?.SizeId is { } sizeId ? catalog.Data.Sizes.GetValueOrDefault(sizeId) : null;
            list.Add(Php.Obj(
                ("id", v.Id),
                ("quantity", (double)v.Quantity),
                ("price", (double)v.Price),
                ("is_offer", v.IsOffer),
                ("percentage", (double)(v.Percentage ?? 0)),
                ("price_after", (double)(v.PriceAfter ?? 0)),
                ("currency", LaravelTranslator.Default.Get("api.messages.EGP", code)),
                ("size", size is null ? null : ProviderProductEndpoints.Size(size, code)),
                ("features", Features(catalog.Names, v.Variant?.Features, code)),
                ("media", VariantMedia(v, root, disk)),
                ("is_fav", v.IsFav),
                ("rate", (double)v.RateAvg),
                ("num_of_reviews", (long)v.ReviewCount),
                ("reviews", Php.List(reviews))));
        }

        return Php.List(list);
    }

    /// <summary>
    /// Client <c>Help/FeatureResource</c> of each <c>{feature_id, value_id}</c> entry. A variant without features prints
    /// an empty list (S-039 decision 1: Laravel's <c>FeatureResource::collection(null)</c> failed with a 500).
    /// </summary>
    private static PhpMap Features(FeatureNames names, string? json, string locale) =>
        Php.List(ClientCatalogLoader.FeatureEntries(json).Select(e =>
        {
            var feature = Lookup(names.Features, e.FeatureId);
            var value = Lookup(names.Values, e.ValueId);
            return (object?)Php.Obj(
                ("feature", feature is { } f ? Php.Obj(("id", f.Id), ("name", PhpInput.Text(f.Names.GetValueOrDefault(locale)))) : null),
                ("value", value is { } v ? Php.Obj(("id", v.Id), ("name", PhpInput.Text(v.Names.GetValueOrDefault(locale)))) : null));
        }));

    private static (long Id, IReadOnlyDictionary<string, string?> Names)? Lookup(IReadOnlyDictionary<long, IReadOnlyDictionary<string, string?>> table, string? id) =>
        long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var key) && table.TryGetValue(key, out var found) ? (key, found) : null;

    /// <summary><c>getImagesAttribute</c>: an array keyed from 1 (a JSON object), or an empty list.</summary>
    private static PhpMap ReviewImages(ReviewView review, string root, IPublicDisk disk) => RatingImages(review.Images, root, disk);

    /// <summary>A rating's <c>getImagesAttribute</c> (S-039, S-048).</summary>
    internal static PhpMap RatingImages(IReadOnlyList<RatingImage> images, string root, IPublicDisk disk)
    {
        if (images.Count == 0)
        {
            return Php.List([]);
        }

        var map = Php.Obj();
        var index = 0;
        foreach (var image in images)
        {
            map.Set((++index).ToString(CultureInfo.InvariantCulture), Php.Obj(
                ("id", image.Id), ("image", image.File), ("url", disk.Url("images/provider_product_rates/" + image.File, root))));
        }

        return map;
    }

    /// <summary>The variant's first own image (<c>productDetail-&gt;media()-&gt;take(1)</c>); none when the variant is gone.</summary>
    internal static PhpMap VariantMedia(ClientVariantView v, string root, IPublicDisk disk) =>
        ProviderProductEndpoints.Media((v.Variant?.Images ?? []).Take(1), root, disk);

    /// <summary>Client <c>User/SimpleProviderResource</c>; null for a missing user.</summary>
    internal static PhpMap? SimpleProvider(User? user, string root, IPublicDisk disk) => user is null ? null : Php.Obj(
        ("id", user.Id),
        ("user_id", user.Id),
        ("full_name", user.FullName),
        ("phone_code", CountryResources.Nullable(user.PhoneCode)),
        ("phone", CountryResources.Nullable(user.Phone)),
        ("avatar", UserAvatar(user, root, disk)));

    private static string UserAvatar(User user, string root, IPublicDisk disk) =>
        user.AvatarFile is { } avatar ? disk.Url("images/user/" + avatar, root) : root + Avatar;

    internal static string StoreImage(Provider store, string root, IPublicDisk disk) =>
        store.ImageFile is { } image ? disk.Url("images/providers/" + image, root) : root + Avatar;

    private static PhpJsonResult Page(ClientListingPage page, HttpContext http, RequestLocale locale, IPublicDisk disk, string? message)
    {
        var root = ProviderProductEndpoints.Root(http);
        return new(LaravelPaginator.ResourceCollection(
            page.Items.Select(l => (object?)SimpleProduct(page.Catalog, l, locale.Value, root, disk)).ToList(),
            page.Total, ClientListingPage.PerPage, page.Page, LaravelAuth.RequestUrl(http.Request), locale.Value,
            Php.Obj(("status", "success"), ("message", message))));
    }

    private static PhpJsonResult Collection(IEnumerable<object?> items, string? message) =>
        new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", message)));

    private static PhpJsonResult Single(PhpMap item, string? message) =>
        new(Php.Obj(("data", item), ("status", "success"), ("message", message)));

    private static long Id(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : -1;
}
