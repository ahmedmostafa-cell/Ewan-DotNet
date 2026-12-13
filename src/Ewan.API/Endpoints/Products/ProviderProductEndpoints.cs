using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.ColorsSizes;
using Ewan.API.Endpoints.Countries;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Products;

/// <summary>
/// S-034: the provider app's product routes — the catalogue to pick from (<c>category/{id}/products</c>, filters, tree,
/// search and its history) and the provider's listings (<c>products</c> CRUD, variant and image deletes).
/// </summary>
public static class ProviderProductEndpoints
{
    public static IEndpointRouteBuilder MapProviderProducts(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var open = routes.MapLaravelApi();
        open.MapGet("/api/provider/category/{category_id}/products", CategoryProducts);
        open.MapGet("/api/provider/category/{category_id}/filter", Filter);

        var api = routes.MapLaravelApi().RequireLaravelAuth();
        api.MapGet("/api/provider/category_tree", CategoryEndpoints.Tree);
        api.MapGet("/api/provider/product_categories", ProductCategories);
        api.MapGet("/api/provider/search", Search);
        api.MapGet("/api/provider/get_search_history", History);
        api.MapGet("/api/provider/clear_search_history", ClearHistory);
        api.MapGet("/api/provider/products", Index);
        api.MapPost("/api/provider/products", (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            Save(null, http, mediator, locale, disk, auth));
        api.MapGet("/api/provider/products/{product}", Show);
        api.MapMethods("/api/provider/products/{product}", ["PUT", "PATCH"], (string product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            Save(product, http, mediator, locale, disk, auth));
        api.MapDelete("/api/provider/products/{product}", (string product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            Remove((user, input) => new DeleteListing(product, user, input.Get("category_id"), LaravelPaginator.CurrentPage(input.Get("page"))), http, mediator, locale, disk, auth));
        api.MapDelete("/api/provider/product_detail/{id}", (string id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
            Remove((user, input) => new DeleteListingVariant(id, user, input.Get("category_id"), LaravelPaginator.CurrentPage(input.Get("page"))), http, mediator, locale, disk, auth));
        api.MapDelete("/api/provider/products/images/{image}", DeleteImage);
        return routes;
    }

    private static async Task<IResult> CategoryProducts(string category_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var input = http.LaravelInput();
        var arrays = new LaravelValidationData(input); // PHP arrays as IDictionary views
        var page = await mediator.Send(new CategoryProductsQuery(category_id, input.Get("category_id"), input.GetString("sorted"), arrays.Value("color_ids"), arrays.Value("size_ids"),
            arrays.Value("features"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return ProductCollection(page, page.Items.Select(p => (object?)CatalogProduct(page.Data, p, locale.Value, Root(http), disk)), http, locale, "");
    }

    private static async Task<IResult> Filter(string category_id, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk)
    {
        var node = (await mediator.Send(new FindCategory(Id(category_id)), http.RequestAborted)).Items[0];
        var bundle = await mediator.Send(new CategoriesFeatures([node.Id]), http.RequestAborted);
        var root = bundle.Catalog.Root(node);
        var code = locale.Value;
        var host = Root(http);

        // CategoryFilterResource: sizes and (sic) colours only when the root category has sizes.
        return new PhpJsonResult(Php.Obj(
            ("data", Php.Obj(
                ("sizes", Php.List(root.HaveSize ? bundle.Sizes.Select(s => (object?)Size(s, code)) : [])),
                ("features", Php.List(bundle.Features.Select(f => (object?)Php.Obj(
                    ("id", f.Id), ("name", CountryResources.Nullable(f.Names.GetValueOrDefault(code))),
                    ("values", Php.List(f.Values.Select(v => (object?)Php.Obj(("id", v.Id), ("value", CountryResources.Nullable(v.Names.GetValueOrDefault(code))))))))))),
                ("colors", Php.List(root.HaveSize ? bundle.Colors.Select(c => (object?)Color(c, code, host, disk)) : [])),
                ("sort", Php.List([
                    Php.Obj(("key", "new_arrival"), ("value", LaravelTranslator.Default.Get("api.sort.new_arrival", code))),
                    Php.Obj(("key", "recommended"), ("value", LaravelTranslator.Default.Get("api.sort.recommended", code)))])))),
            ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> ProductCategories(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var selection = await mediator.Send(new ProviderProductCategories(user.Id), http.RequestAborted);
        return Collection(selection.Items.Select(n => (object?)HelpCategory(selection.Catalog, n, locale.Value, Root(http), disk)), "");
    }

    private static async Task<IResult> Search(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        var page = await mediator.Send(new ProviderProductSearch(user.Id, input.GetString("name"), input.Get("category_id"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return ProductCollection(page, page.Items.Select(p => (object?)CatalogProduct(page.Data, p, locale.Value, Root(http), disk)), http, locale, "");
    }

    private static async Task<IResult> History(HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var history = await mediator.Send(new SearchHistoryQuery(user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(
            ("data", Php.List(history.Mine.Select(s => (object?)Php.Obj(("id", s.Id), ("name", CountryResources.Nullable(s.Name)))))),
            ("popular", Php.List(history.Popular.Select(n => (object?)Php.Obj(("name", n))))),
            ("status", "success"),
            ("message", "")));
    }

    private static async Task<IResult> ClearHistory(HttpContext http, IMediator mediator, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new ClearSearchHistory(user.Id, http.LaravelInput().Get("search_id")), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", Php.List([])), ("status", "success"), ("message", "")));
    }

    private static async Task<IResult> Index(HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        var page = await mediator.Send(new ProviderProductPage(user.Id, input.Get("category_id"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        return ProductCollection(page, page.Items.Select(p => (object?)ProductDetail(page.Data, p, locale.Value, Root(http), disk)), http, locale, "");
    }

    private static async Task<IResult> Show(string product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var listing = await mediator.Send(new FindListing(product, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", ProviderProduct(listing, locale.Value, Root(http), disk)), ("message", "")));
    }

    private static async Task<IResult> Save(string? product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var listing = await mediator.Send(new SaveListing(product, user.Id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        if (listing is null)
        {
            return Failed(locale.Value);
        }

        var data = ProviderProduct(listing, locale.Value, Root(http), disk);
        return product is null
            ? new PhpJsonResult(Php.Obj(("status", "success"), ("data", data), ("message", LaravelTranslator.Default.Get("api.messages.added_successfully", locale.Value))))
            : new PhpJsonResult(Php.Obj(("data", data), ("status", "success"), ("message", LaravelTranslator.Default.Get("api.messages.edited_successfully", locale.Value))));
    }

    private static async Task<IResult> Remove(Func<long, LaravelInput, IRequest<ListingPage?>> command, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var page = await mediator.Send(command(user.Id, http.LaravelInput()), http.RequestAborted);
        if (page is null)
        {
            return Failed(locale.Value);
        }

        var root = Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(l => (object?)SimpleProduct(l, locale.Value, root, disk)).ToList(), page.Total, ProviderListingHandlers.PerPage, page.Page,
            PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", LaravelTranslator.Default.Get("api.messages.deleted_successfully", locale.Value)))));
    }

    private static async Task<IResult> DeleteImage(string image, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        if (!await mediator.Send(new DeleteProductImage(image, user.Id), http.RequestAborted))
        {
            return Failed(locale.Value, "api.messages.cannot_delete_last_product_image");
        }

        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", null), ("messages", LaravelTranslator.Default.Get("api.messages.deleted_successfully", locale.Value))));
    }

    /// <summary>Provider <c>Help/ProductResource</c>: the catalogue product with its variants and revision state.</summary>
    internal static PhpMap CatalogProduct(CatalogData data, ProductView product, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", product.Id),
        ("name_ar", product.Text("ar").Name ?? ""),
        ("name_en", product.Text("en").Name ?? ""),
        ("desc_ar", product.Text("ar").Desc ?? ""),
        ("desc_en", product.Text("en").Desc ?? ""),
        ("code", product.Code ?? ""),
        ("media", Media(product.Images, root, disk)),
        ("categories", Php.List(product.CategoryIds.Select(data.Catalog.Find).OfType<CategoryNode>().Select(n => (object?)CategoryEndpoints.Simple(data.Catalog, n, locale, root, disk)))),
        ("product_details", HelpDetails(data, product, locale, root, disk)),
        ("has_pending_update", product.PendingChildId is not null),
        ("pending_child_id", product.PendingChildId),
        ("is_parent", product.RevisionOfProductId is null));

    /// <summary>Provider <c>Help/ProductDetailResource</c> of each live variant.</summary>
    internal static PhpMap HelpDetails(CatalogData data, ProductView product, string locale, string root, IPublicDisk disk) =>
        Php.List(product.Variants.Select(v => (object?)Php.Obj(
            ("id", v.Id),
            ("price", (double)v.Price),
            ("offer_price", (long)(v.OfferPrice ?? 0)),
            ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)),
            ("quantity", (long)v.Quantity),
            ("color", v.ColorId is { } color && data.Colors.TryGetValue(color, out var c) ? Color(c, locale, root, disk) : null),
            ("size", v.SizeId is { } size && data.Sizes.TryGetValue(size, out var s) ? Size(s, locale) : null),
            ("limit_num", v.LimitNum is { } limit ? (long)limit : null),
            ("media", Media(v.Images, root, disk)))));

    /// <summary>
    /// <c>ProviderProductDetailResource</c> on a product (the <c>products</c> index): the first variant's catalogue numbers,
    /// the offer flag of the product's first listing variant, and Product/CategoryResource categories.
    /// </summary>
    internal static PhpMap ProductDetail(CatalogData data, ProductView product, string locale, string root, IPublicDisk disk)
    {
        var first = product.Variants.Count > 0 ? product.Variants[0] : null;
        var map = Php.Obj(
            ("id", product.Id),
            ("product_detail_id", null),
            ("limit_num", first is null ? 0d : (long)(first.LimitNum ?? 0)),
            ("quantity", (double)(first?.Quantity ?? 0)),
            ("price", (double)(first?.Price ?? 0)),
            ("offer_price", (double)(first?.OfferPrice ?? 0)),
            ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)),
            ("is_offer", product.FirstListingOffer ?? false),
            ("percentage", first is null ? 0L : (long)first.Percentage),
            ("price_after", 0d),
            ("media", Media(product.Images, root, disk)));
        Texts(map, product);
        map.Set("categories", Php.List(product.CategoryIds.Select(data.Catalog.Find).OfType<CategoryNode>().Select(n => (object?)ParentCategory(data.Catalog, n, locale, root, disk))));
        return map;
    }

    /// <summary>
    /// <c>ProviderProductDetailResource</c> on a listing variant: the provider's quantity, price and percentage; Laravel
    /// reads no offer price or offer flag from the row (always 0 / false) and has no categories (null).
    /// </summary>
    internal static PhpMap ListingDetail(ListingVariantView variant, ProductView? product, string root, IPublicDisk disk, string locale)
    {
        var map = Php.Obj(
            ("id", variant.Id),
            ("product_detail_id", variant.ProductVariantId),
            ("limit_num", (long)(variant.LimitNum ?? 0)),
            ("quantity", (double)variant.Quantity),
            ("price", (double)variant.Price),
            ("offer_price", 0d),
            ("currency", LaravelTranslator.Default.Get("api.messages.EGP", locale)),
            ("is_offer", false),
            ("percentage", (long)(variant.Percentage ?? 0)),
            ("price_after", 0d),
            ("media", product is null ? Php.List([]) : Media(product.Images, root, disk)));
        Texts(map, product);
        map.Set("categories", null);
        return map;
    }

    /// <summary><c>ProviderProductResource</c>: the listing, its product's first product image and its variants.</summary>
    internal static PhpMap ProviderProduct(ListingView listing, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", listing.Id),
        ("product_id", listing.ProductId),
        ("name", listing.Product is { } product ? product.Text(locale).Name ?? "" : null),
        ("media", listing.Product is { } owner ? Media(owner.Images.Where(i => i.Option == "product").Take(1), root, disk) : Php.List([])),
        ("product_details", Php.List(listing.Variants.Select(v => (object?)ListingDetail(v, listing.Product, root, disk, locale)))));

    /// <summary><c>SimpleProductResource</c> on a listing (the product's branch, else the bare listing's).</summary>
    internal static PhpMap SimpleProduct(ListingView listing, string locale, string root, IPublicDisk disk) => listing.Product is { } product
        ? Php.Obj(
            ("id", listing.Id),
            ("name", product.Text(locale).Name),
            ("media", Media(product.Images, root, disk)),
            ("product_details", Php.List(listing.Variants.Select(v => (object?)ListingDetail(v, product, root, disk, locale)))))
        : Php.Obj(("id", listing.Id), ("name", null), ("code", null), ("media", Php.List([])), ("product_details", Php.List([])));

    /// <summary>Provider <c>Help/CategoryResource</c>: the category and all its children.</summary>
    internal static PhpMap HelpCategory(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", node.Id),
        ("name", node.Text(locale).Name ?? ""),
        ("image", CategoryEndpoints.Image(node, root, disk)),
        ("count_of_children", (long)catalog.CountOfChildren(node)),
        ("sub_categories", Php.List(catalog.Children(node).Select(c => (object?)HelpCategory(catalog, c, locale, root, disk)))));

    /// <summary><c>Product/CategoryResource</c>: the parent's fields around the category itself.</summary>
    private static PhpMap ParentCategory(CategoryCatalog catalog, CategoryNode node, string locale, string root, IPublicDisk disk)
    {
        var parent = catalog.Parent(node);
        return Php.Obj(
            ("id", parent?.Id),
            ("name", parent is null ? null : parent.Text(locale).Name ?? ""),
            ("image", parent is null ? null : CategoryEndpoints.Image(parent, root, disk)),
            ("count_of_children", parent is null ? null : (long)catalog.CountOfChildren(parent)),
            ("sub_categories", Php.List([HelpCategory(catalog, node, locale, root, disk)])));
    }

    /// <summary>Provider <c>Help/ColorResource</c>.</summary>
    internal static PhpMap Color(ColorDetail color, string locale, string root, IPublicDisk disk) => Php.Obj(
        ("id", color.Id), ("name", color.Names.GetValueOrDefault(locale) ?? ""), ("hex", CountryResources.Nullable(color.Hex)), ("image", ColorSizeResources.Image(color, root, disk)));

    /// <summary>Provider <c>Help/SizeResource</c>.</summary>
    internal static PhpMap Size(SizeDetail size, string locale)
    {
        var text = size.Texts.GetValueOrDefault(locale) ?? new SizeText(null, null, null);
        return Php.Obj(("id", size.Id), ("name", CountryResources.Nullable(text.Name)), ("tag", CountryResources.Nullable(text.Tag)));
    }

    /// <summary><c>ProductMediaResource</c> (and ProductDetailMediaResource): product images under the product, variant images under the variant.</summary>
    internal static PhpMap Media(IEnumerable<ProductImageView> images, string root, IPublicDisk disk) => Php.List(images.Select(i => (object?)Php.Obj(
        ("id", i.Id),
        ("image", disk.Url(ProviderListingHandlers.ImagePath(i.ProductId, i.Option == "product" ? null : i.VariantId, i.File), root)))));

    /// <summary>The <c>{locale: {name, desc}}</c> blocks of the product's translations.</summary>
    private static void Texts(PhpMap map, ProductView? product)
    {
        foreach (var code in CountryCommandHandlers.Locales)
        {
            var text = product?.Text(code) ?? new ProductText(null, null);
            map.Set(code, Php.Obj(("name", text.Name), ("desc", text.Desc)));
        }
    }

    private static PhpJsonResult ProductCollection(ProductPage page, IEnumerable<object?> items, HttpContext http, RequestLocale locale, string message) =>
        new(LaravelPaginator.ResourceCollection(items.ToList(), page.Total, ProductPage.PerPage, page.Page, PageUrl.Of(http), locale.Value,
            Php.Obj(("status", "success"), ("message", message))));

    private static PhpJsonResult Collection(IEnumerable<object?> items, string message) =>
        new(Php.Obj(("data", Php.List(items)), ("status", "success"), ("message", message)));

    private static PhpJsonResult Failed(string locale, string key = "api.messages.something_went_wrong_please_try_again") => new(
        Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(key, locale))),
        StatusCodes.Status422UnprocessableEntity);

    private static long Id(string? value) =>
        long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1;

    internal static string Root(HttpContext http) => http.Request.Scheme + "://" + http.Request.Host.ToUriComponent();
}
