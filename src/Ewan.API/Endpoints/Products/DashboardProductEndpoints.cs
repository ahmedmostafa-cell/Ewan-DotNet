using System.Text.Json;
using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.ColorsSizes;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Features;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.People;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Mediator;

namespace Ewan.API.Endpoints.Products;

/// <summary>
/// S-036/S-037: the dashboard product routes (<c>Dashboard/Product/ProductController</c> and its V2) and the provider show/store/update/products
/// routes (<c>Dashboard/Provider/ProviderController</c>), with Laravel's URIs, resources and envelopes.
/// </summary>
public static class DashboardProductEndpoints
{
    public static IEndpointRouteBuilder MapDashboardProducts(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var dashboard = routes.MapDashboard().RequireLaravelAuth();
        MapProducts(dashboard, "/api/dashboard", false);
        MapProducts(dashboard, "/api/v2/dashboard", true);
        ProductVerificationEndpoints.Map(dashboard);

        dashboard.MapGet("/api/dashboard/provider/{provider}", ProviderShow);
        dashboard.MapGet("/api/dashboard/provider_products/{id}", ProviderProducts);
        dashboard.MapPost("/api/dashboard/provider", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            SaveProvider(null, http, mediator, locale, disk, auth));
        dashboard.MapMethods("/api/dashboard/provider/{provider}", ["PUT", "PATCH"], (string provider, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            SaveProvider(provider, http, mediator, locale, disk, auth));
        return routes;
    }

    /// <summary>The product routes under <paramref name="prefix"/>; V2 (S-037) differs only in its index keyword and its save.</summary>
    private static void MapProducts(RouteGroupBuilder dashboard, string prefix, bool v2)
    {
        dashboard.MapGet(prefix + "/products", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Index(v2, http, mediator, locale, disk));
        dashboard.MapPost(prefix + "/products", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) => Save(null, v2, http, mediator, locale, disk));
        dashboard.MapGet(prefix + "/products_without_paginate", All);
        dashboard.MapGet(prefix + "/category/{id}/products", CategoryProducts);
        dashboard.MapGet(prefix + "/products/{product}", Show);
        dashboard.MapMethods(prefix + "/products/{product}", ["PUT", "PATCH"], (string product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
            Save(product, v2, http, mediator, locale, disk));
        dashboard.MapDelete(prefix + "/products/{product}", async (string product, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DeleteDashboardProduct(product), http.RequestAborted);
            return Deleted(locale);
        });
        dashboard.MapDelete(prefix + "/products/images/{image}", async (string image, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DeleteDashboardProductImage(image), http.RequestAborted);
            return Deleted(locale);
        });
        dashboard.MapDelete(prefix + "/products/{product}/details/{detail}", async (string product, string detail, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new DeleteDashboardVariant(product, detail), http.RequestAborted);
            return Deleted(locale);
        });
        dashboard.MapPatch(prefix + "/products/{product}/details/{detail}", async (string product, string detail, HttpContext http, IMediator mediator, RequestLocale locale) =>
        {
            await mediator.Send(new AddVariantQuantity(product, detail, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
            return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("message", LaravelTranslator.Default.Get("dashboard.update.success", locale.Value))));
        });
    }

    private static async Task<IResult> Index(bool v2, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new DashboardProductQuery(input.Get("keyword"), input.Get("provider_id"), input.Get("code"), input.Get("verification_status"),
            input.Get("needs_verification"), input.Get("category_id"), input.Get("sort"), input.Get("order"), LaravelPaginator.CurrentPage(input.Get("page")), v2),
            http.RequestAborted);
        var root = Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(p => (object?)SimpleProduct(page.Data, p, locale.Value, root, disk)).ToList(), page.Total, DashboardProductPage.PerPage, page.Page,
            PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> All(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        return List(await mediator.Send(new DashboardProductsAll(input.Get("name"), input.Get("code")), http.RequestAborted), http, locale, disk);
    }

    private static async Task<IResult> CategoryProducts(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk) =>
        List(await mediator.Send(new DashboardCategoryProducts(id), http.RequestAborted), http, locale, disk);

    private static async Task<IResult> Show(string product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var page = await mediator.Send(new FindDashboardProduct(product), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Product(page.Data, page.Items[0], locale.Value, Root(http), disk)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Save(string? product, bool v2, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var saved = await mediator.Send(new SaveDashboardProduct(product, new LaravelValidationData(http.LaravelInput()), locale.Value, v2), http.RequestAborted);
        if (saved.Refusal is { } refusal)
        {
            return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(refusal, locale.Value))),
                StatusCodes.Status422UnprocessableEntity);
        }

        if (saved.Page is not { } page)
        {
            return Failed(locale, saved.Failure);
        }

        return new PhpJsonResult(Php.Obj(
            ("status", "success"),
            ("data", Product(page.Data, page.Items[0], locale.Value, Root(http), disk)),
            ("message", LaravelTranslator.Default.Get(product is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value))));
    }

    private static async Task<IResult> ProviderShow(string provider, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new FindDashboardProvider(provider, http.LaravelInput().Get("provider_id"), user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", await Provider(view, user.Id, http, mediator, locale, disk)), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> ProviderProducts(string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var page = await mediator.Send(new DashboardProviderProducts(id, input.Get("keyword"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        var root = Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(p => (object?)OwnProductEndpoints.SimpleProduct(page.Data, p, false, locale.Value, root, disk)).ToList(), page.Total,
            DashboardProviderHandlers.PerPage, page.Page, PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> SaveProvider(string? provider, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var view = await mediator.Send(new SaveDashboardProvider(provider, new LaravelValidationData(http.LaravelInput()), locale.Value, user.Id), http.RequestAborted);
        if (view is null)
        {
            return Failed(locale);
        }

        return new PhpJsonResult(Php.Obj(
            ("data", await Provider(view, user.Id, http, mediator, locale, disk)),
            ("status", "success"),
            ("message", LaravelTranslator.Default.Get(provider is null ? "dashboard.messages.success_add" : "dashboard.messages.success_update", locale.Value))));
    }

    /// <summary><c>Dashboard/Product/ProductResource</c>.</summary>
    internal static PhpMap Product(DashboardProductData data, DashboardProduct product, string locale, string root, IPublicDisk disk)
    {
        var view = product.View;
        var map = Php.Obj(
            ("id", view.Id),
            ("code", CountryResources.Nullable(view.Code)),
            ("size_guide", SizeGuide(view, root, disk)),
            ("size_guide_id", SizeGuideImage(view)?.Id),
            ("rate_avg", product.RateAvg),
            ("number_of_orders", (long)product.NumberOfOrders),
            ("is_active", product.IsActive),
            ("ordering", (long)product.Ordering),
            ("provider", ProviderRow(data, product, locale, root, disk)),
            ("categories", Categories(data, view, locale, root, disk)),
            ("product_details", Details(data, product, locale, root, disk)),
            ("media", ProviderProductEndpoints.Media(view.Images.Where(i => i.Option == "product"), root, disk)),
            ("created_at", CountryResources.Date(product.CreatedAt)),
            ("is_parent", view.RevisionOfProductId is null),
            ("is_child", view.RevisionOfProductId is not null));
        Review(map, product, locale);
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = view.Text(code);
            map.Set(code, Php.Obj(("name", CountryResources.Nullable(text.Name)), ("desc", CountryResources.Nullable(text.Desc))));
        }

        return map;
    }

    /// <summary><c>Dashboard/Product/SimpleProductResource</c>.</summary>
    internal static PhpMap SimpleProduct(DashboardProductData data, DashboardProduct product, string locale, string root, IPublicDisk disk)
    {
        var view = product.View;
        var text = view.Text(locale);
        var map = Php.Obj(
            ("id", view.Id),
            ("name", CountryResources.Nullable(text.Name)),
            ("desc", CountryResources.Nullable(text.Desc)),
            ("code", CountryResources.Nullable(view.Code)),
            ("provider", ProviderRow(data, product, locale, root, disk)),
            ("size_guide", SizeGuide(view, root, disk)),
            ("size_guide_id", SizeGuideImage(view)?.Id),
            ("is_active", product.IsActive),
            ("ordering", (long)product.Ordering),
            ("media", ProviderProductEndpoints.Media(view.Images.Where(i => i.Option == "product"), root, disk)),
            ("categories", Categories(data, view, locale, root, disk)),
            ("product_details", Details(data, product, locale, root, disk)),
            ("is_verified", product.VerificationStatus == "verified"),
            ("verification_date", view.Review.ReviewedAt is { } reviewed ? CountryResources.Date(reviewed) : null),
            ("verification_status", product.VerificationStatus),
            ("verification_comment", view.Review.Comment),
            ("has_pending_update", view.PendingChildId is not null),
            ("is_child", view.RevisionOfProductId is not null),
            ("is_parent", view.RevisionOfProductId is null));
        if (view.Review.Parent is { } parent)
        {
            map.Set("parent", Parent(parent, locale));
        }

        map.Set("pending_child_id", view.PendingChildId);
        map.Set("created_at", CountryResources.Date(product.CreatedAt));
        return map;
    }

    /// <summary>ProductResource's verification block: status, date, comment, pending update, the original (revisions only), pending child.</summary>
    private static void Review(PhpMap map, DashboardProduct product, string locale)
    {
        var view = product.View;
        map.Set("verification_status", product.VerificationStatus);
        map.Set("verification_date", view.Review.ReviewedAt is { } reviewed ? CountryResources.Date(reviewed) : null);
        map.Set("verification_comment", view.Review.Comment);
        map.Set("has_pending_update", view.PendingChildId is not null);
        if (view.Review.Parent is { } parent)
        {
            map.Set("parent", Parent(parent, locale));
        }

        map.Set("pending_child_id", view.PendingChildId);
    }

    private static PhpMap Parent(ParentProductView parent, string locale) =>
        Php.Obj(("id", parent.Id), ("name", parent.Text(locale).Name), ("code", parent.Code), ("verification_status", parent.Status));

    /// <summary>The product's size guide image row (<c>option = size_guide</c>), else null.</summary>
    private static ProductImageView? SizeGuideImage(ProductView view) => view.Images.FirstOrDefault(i => i.Option == "size_guide");

    /// <summary><c>getSizeGuideAttribute</c>: the size guide image's URL, else null.</summary>
    private static string? SizeGuide(ProductView view, string root, IPublicDisk disk) =>
        SizeGuideImage(view) is { } guide
            ? disk.Url(ProviderListingHandlers.ImagePath(guide.ProductId, null, guide.File), root)
            : null;

    /// <summary>SimpleProviderResource of <c>User::where('id', $this-&gt;provider_id)-&gt;first()</c> (null without one).</summary>
    private static PhpMap? ProviderRow(DashboardProductData data, DashboardProduct product, string locale, string root, IPublicDisk disk) =>
        product.ProviderUserId is { } id && data.Users.TryGetValue(id, out var user) ? CategoryEndpoints.SimpleUser(user, locale, root, disk) : null;

    private static PhpMap Categories(DashboardProductData data, ProductView view, string locale, string root, IPublicDisk disk) =>
        Php.List(view.CategoryIds.Select(id => data.Catalog.Catalog.Find(id)).OfType<CategoryNode>()
            .Select(node => (object?)CategoryEndpoints.Simple(data.Catalog.Catalog, node, locale, root, disk)));

    /// <summary>
    /// <c>Dashboard/Product/ProductDetailResource</c> of each live variant (<c>provider</c> is always null: details have no provider);
    /// G-03 (B6) adds the catalogue variant's <c>price</c> and <c>offer_price</c>.
    /// </summary>
    private static PhpMap Details(DashboardProductData data, DashboardProduct product, string locale, string root, IPublicDisk disk) =>
        Php.List(product.View.Variants.Select(v => (object?)Php.Obj(
            ("id", v.Id),
            ("color", v.ColorId is { } color && data.Catalog.Colors.TryGetValue(color, out var c) ? ColorSizeResources.SimpleColor(c, locale, root, disk) : null),
            ("size", v.SizeId is { } size && data.Sizes.TryGetValue(size, out var s) ? ColorSizeResources.SimpleSize(data.Catalog.Catalog, s, locale, root, disk) : null),
            ("features", Features(data, product.Features.GetValueOrDefault(v.Id), locale)),
            ("provider", null),
            ("quantity", (long)v.Quantity),
            ("limit_num", (long)(v.LimitNum ?? 0)),
            ("price", (double)v.Price),
            ("offer_price", v.OfferPrice is { } offer ? (double)offer : null),
            ("rate_avg", 0.0),
            ("media", ProviderProductEndpoints.Media(v.Images, root, disk)))));

    /// <summary>
    /// FeatureResource of each <c>features</c> entry: the feature, the chosen value and the feature's values. An entry
    /// that is not a <c>{feature_id, value_id}</c> object prints nulls (S-036 decision 4: Laravel failed with a 500).
    /// </summary>
    internal static PhpMap? Features(DashboardProductData data, string? json, string locale)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        var entries = document.RootElement.ValueKind switch
        {
            JsonValueKind.Array => document.RootElement.EnumerateArray().ToList(),
            JsonValueKind.Object => document.RootElement.EnumerateObject().Select(p => p.Value).ToList(),
            _ => [],
        };
        if (entries.Count == 0)
        {
            return null;
        }

        var values = data.Features.Values.SelectMany(f => f.Values).ToDictionary(v => v.Id);
        return Php.List(entries.Select(entry =>
        {
            var feature = Id(entry, "feature_id") is { } featureId ? data.Features.GetValueOrDefault(featureId) : null;
            var value = Id(entry, "value_id") is { } valueId ? values.GetValueOrDefault(valueId) : null;
            return (object?)Php.Obj(
                ("feature", feature is null ? null : Php.Obj(("id", feature.Id), ("name", feature.Names.GetValueOrDefault(locale)))),
                ("value", value is null ? null : Php.Obj(("id", value.Id), ("value", value.Values.GetValueOrDefault(locale)))),
                ("values", Php.List((feature?.Values ?? []).Select(v => (object?)FeatureEndpoints.Value(v, locale)))));
        }));
    }

    private static long? Id(JsonElement entry, string key) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(key, out var value)
            ? value.ValueKind == JsonValueKind.Number ? value.GetInt64() : ClientAuthInputId(value.ToString())
            : null;

    private static long? ClientAuthInputId(string text) => Ewan.Application.Features.Auth.ClientAuthInput.CountryId(text);

    /// <summary><c>Dashboard/Provider/ProviderResource</c>.</summary>
    private static async Task<PhpMap> Provider(DashboardProviderView view, long authUserId, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var root = Root(http);
        var user = view.User;
        return Php.Obj(
            ("id", user.Id),
            ("full_name", user.FullName),
            ("email", CountryResources.Nullable(user.Email)),
            ("phone_code", CountryResources.Nullable(user.PhoneCode)),
            ("phone", CountryResources.Nullable(user.Phone)),
            ("avatar", user.AvatarFile is { } avatar ? disk.Url("images/user/" + avatar, root) : root + "/dashboardAssets/images/backgrounds/avatar.jpg"),
            ("is_active", user.IsActive),
            ("country", user.Country is { } country ? CountryResources.Simple(country, locale.Value, root, disk) : null),
            ("store_data", view.Store is { } store ? await StoreData(view, store, authUserId, http, mediator, locale, disk) : Php.List([])),
            ("products", Php.List(view.Products.Items.Select(p => (object?)OwnProductEndpoints.SimpleProduct(view.Products.Data, p, false, locale.Value, root, disk)))),
            ("categories", Php.List(view.Categories.Select(node => (object?)ProviderCategory(view.Products.Data.Catalog, node, locale.Value, root, disk)))));
    }

    /// <summary><c>StoreDataResource</c>: its <c>categories</c> are the authenticated user's <c>provider_categories</c> (Laravel's choice).</summary>
    private static async Task<PhpMap> StoreData(DashboardProviderView view, Ewan.Domain.Model.Provider store, long authUserId, HttpContext http, IMediator mediator,
        RequestLocale locale, IPublicDisk disk)
    {
        var root = Root(http);
        return Php.Obj(
            ("id", store.Id),
            ("store_name", CountryResources.Nullable(store.StoreName)),
            ("image", ClientCatalogEndpoints.StoreImage(store, root, disk)),
            ("email", CountryResources.Nullable(store.Email)),
            ("phone_code", CountryResources.Nullable(store.PhoneCode)),
            ("phone", CountryResources.Nullable(store.Phone)),
            ("country", view.StoreCountry is { } country ? CountryResources.Simple(country, locale.Value, root, disk) : Php.List([])),
            ("city", view.City is { } city ? CountryResources.SimpleCity(city, locale.Value) : Php.List([])),
            ("district", view.District is { } district ? CountryResources.SimpleDistrict(district, locale.Value) : Php.List([])),
            ("location_instruction", store.LocationInstruction),
            ("lat", (double?)store.Lat),
            ("lng", (double?)store.Lng),
            ("location_description", CountryResources.Nullable(store.LocationDescription)),
            ("categories", await Auth.ProviderAuthEndpoints.Categories(authUserId, http, mediator, locale, disk)),
            ("is_open", store.IsOpen));
    }

    /// <summary>Dashboard <c>ProviderCategoryResource</c>: id, name, image, then <c>name_{locale}</c>.</summary>
    private static PhpMap ProviderCategory(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk)
    {
        var map = Php.Obj(("id", node.Id), ("name", CountryResources.Nullable(node.Text(locale).Name)), ("image", CategoryEndpoints.Image(node, root, disk)));
        foreach (var code in CountryCommandHandlers.Locales)
        {
            map.Set("name_" + code, CountryResources.Nullable(node.Text(code).Name));
        }

        return map;
    }

    private static PhpJsonResult List(DashboardProductPage page, HttpContext http, RequestLocale locale, IPublicDisk disk)
    {
        var root = Root(http);
        return new PhpJsonResult(Php.Obj(("data", Php.List(page.Items.Select(p => (object?)SimpleProduct(page.Data, p, locale.Value, root, disk)))), ("status", "success"),
            ("message", "")));
    }

    private static PhpJsonResult Deleted(RequestLocale locale) =>
        new(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.deleted_successfully", locale.Value))));

    private static PhpJsonResult Failed(RequestLocale locale, string? key = null) =>
        new(Php.Obj(("status", "fail"), ("data", null),
                ("messages", LaravelTranslator.Default.Get(key ?? "dashboard.messages.something_went_wrong_please_try_again", locale.Value))),
            StatusCodes.Status422UnprocessableEntity);

    private static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
