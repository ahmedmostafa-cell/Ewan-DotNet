using System.Collections;
using System.Globalization;
using System.Text.Json;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Features.People;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>Index filters of <c>Dashboard/Product/ProductController@index</c>; <see cref="V2"/>'s keyword also matches the code.</summary>
public sealed record DashboardProductQuery(
    object? Keyword, object? ProviderId, object? Code, object? VerificationStatus, object? NeedsVerification, object? CategoryId, object? Sort, object? Order, int Page,
    bool V2 = false)
    : IRequest<DashboardProductPage>;

/// <summary><c>productsWithoutPaginate</c>: name and code filters, every product.</summary>
public sealed record DashboardProductsAll(object? Name, object? Code) : IRequest<DashboardProductPage>;

/// <summary><c>category/{id}/products</c>: the products of the category's leaves (or the leaf itself), newest first.</summary>
public sealed record DashboardCategoryProducts(string Id) : IRequest<DashboardProductPage>;

public sealed record FindDashboardProduct(string Id) : IRequest<DashboardProductPage>;

/// <summary><c>Product::whereIn('id', $ids)-&gt;get()</c> (S-021 slider products): the live ones among the ids, by id.</summary>
public sealed record DashboardProductsByIds(IReadOnlyList<long> Ids) : IRequest<DashboardProductPage>;

/// <summary>Store (<see cref="Id"/> null) or update; <see cref="V2"/> is <c>V2/Dashboard/Product/ProductController</c> (S-037).</summary>
public sealed record SaveDashboardProduct(string? Id, IValidationData Input, string Locale, bool V2 = false) : IRequest<DashboardProductSaved>;

/// <summary>
/// A saved product (<see cref="Page"/>), a refusal of <c>rules()</c> (<see cref="Refusal"/>, a translation key) or, both null,
/// a 422 <c>fail</c> whose <c>messages</c> is <see cref="Failure"/> (a translation key; null is Laravel's caught exception).
/// </summary>
public sealed record DashboardProductSaved(DashboardProductPage? Page, string? Refusal, string? Failure = null);

public sealed record DeleteDashboardProduct(string Id) : IRequest<Unit>;

public sealed record DeleteDashboardProductImage(string Id) : IRequest<Unit>;

public sealed record DeleteDashboardVariant(string ProductId, string VariantId) : IRequest<Unit>;

/// <summary><c>updateQuantity</c>: the variant's stock grows by <c>quantity</c>.</summary>
public sealed record AddVariantQuantity(string ProductId, string VariantId, IValidationData Input, string Locale) : IRequest<Unit>;

/// <summary>
/// A product as the dashboard resources read it. <see cref="Features"/> is each variant's raw <c>features</c> JSON;
/// <see cref="VerificationStatus"/> is null in a store response (Laravel prints the in-memory model).
/// </summary>
public sealed record DashboardProduct(
    ProductView View, long? ProviderUserId, bool IsActive, int Ordering, string? VerificationStatus, DateTime CreatedAt, double RateAvg, int NumberOfOrders,
    IReadOnlyDictionary<long, string?> Features);

/// <summary>What the dashboard product resources nest: catalog, sizes with their categories, features, provider rows.</summary>
public sealed record DashboardProductData(
    CatalogData Catalog, IReadOnlyDictionary<long, SizeDetail> Sizes, IReadOnlyDictionary<long, FeatureDetail> Features, IReadOnlyDictionary<long, ClientView> Users);

public sealed record DashboardProductPage(DashboardProductData Data, IReadOnlyList<DashboardProduct> Items, long Total, int Page)
{
    /// <summary><c>paginate(16)</c>.</summary>
    public const int PerPage = 16;
}

/// <summary>origin/release <c>Api/Dashboard/Product/ProductController</c> (S-036) and its V2 (S-037).</summary>
public sealed class DashboardProductHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<DashboardProductQuery, DashboardProductPage>,
    IRequestHandler<DashboardProductsAll, DashboardProductPage>,
    IRequestHandler<DashboardCategoryProducts, DashboardProductPage>,
    IRequestHandler<FindDashboardProduct, DashboardProductPage>,
    IRequestHandler<DashboardProductsByIds, DashboardProductPage>,
    IRequestHandler<SaveDashboardProduct, DashboardProductSaved>,
    IRequestHandler<DeleteDashboardProduct, Unit>,
    IRequestHandler<DeleteDashboardProductImage, Unit>,
    IRequestHandler<DeleteDashboardVariant, Unit>,
    IRequestHandler<AddVariantQuantity, Unit>
{
    /// <summary>The columns the index may sort by (S-036 decision 2: Laravel ordered by any sent column, a 500 for an unknown one).</summary>
    private static readonly string[] SortColumns = ["id", "created_at", "code", "ordering", "is_active", "verification_status"];

    private static readonly string[] VariantFields = ["color_id", "size_id", "quantity", "limit_num", "price", "offer_price", "code"];

    /// <summary><c>Dashboard/Product/ProductRequest</c> (V2: its own variant rules): required on store, optional on update.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update, bool v2 = false)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("is_active", "nullable|in:0,1"),
            new("size_guide", "nullable|image|mimes:jpg,jpeg,png"),
            new("ordering", "nullable|numeric"),
            new("code", "nullable|string|min:3|max:1000|unique:products,code"),
            new("category_ids", status + "|array|min:1"),
            new("category_ids.*", "nullable|exists:categories,id"),
            new("product_details", "nullable|array"),
            new("product_details.*.product_detail_id", "nullable|exists:product_details,id"),
            new("product_details.*.color_id", "nullable|exists:colors,id"),
            new("product_details.*.size_id", "nullable|exists:sizes,id"),
        };
        if (v2)
        {
            rules.Add(new("product_details.*.limit_num", "nullable|numeric|gt:0"));
            rules.Add(new("product_details.*.quantity", "nullable|numeric|gt:0"));
            rules.Add(new("product_details.*.price", "nullable|numeric|gt:0"));
            rules.Add(new("product_details.*.offer_price", "nullable|numeric|gt:0"));
        }
        else
        {
            rules.Add(new("product_details.*.limit_num", "nullable|exists:sizes,id"));
        }

        rules.AddRange(
        [
            new("provider_id", "required"),
            new("product_details.*.features", "nullable|array|min:1"),
            new("product_details.*.features.*.feature_id", "nullable|exists:features,id"),
            new("product_details.*.features.*.value_id", "nullable|exists:feature_values,id"),
            new("product_details.*.media", "nullable|array"),
            new("product_details.*.media.*.image_id", "nullable|exists:product_media,id"),
            new("product_details.*.media.*.image", "nullable|file"),
            new("products_image.*", "nullable|array"),
            new("products_image.*.image_id", "nullable|exists:product_media,id"),
            new("products_image.*.image", "nullable|file"),
        ]);
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new(locale + ".name", status + "|string|between:2,255"));
            rules.Add(new(locale + ".desc", "nullable|string|between:2,500"));
        }

        return rules;
    }

    public async ValueTask<DashboardProductPage> Handle(DashboardProductQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Products.AsNoTracking();
        if (PhpInput.Truthy(request.Keyword))
        {
            // S-036 decision 1: grouped (Laravel's orWhere escaped the other filters).
            var keyword = PhpInput.Text(request.Keyword);
            var code = request.V2 ? keyword : null;
            query = query.Where(p => p.Translations.Any(t => (t.Name != null && t.Name.Contains(keyword)) || (t.Desc != null && t.Desc.Contains(keyword)))
                                     || (code != null && p.Code == code));
        }

        if (PhpInput.Truthy(request.ProviderId))
        {
            var provider = PhpInput.IntVal(request.ProviderId);
            query = query.Where(p => p.OwnerProviderUserId == provider);
        }

        if (PhpInput.Truthy(request.Code))
        {
            var code = PhpInput.Text(request.Code);
            query = query.Where(p => p.Code == code);
        }

        if (PhpInput.Truthy(request.VerificationStatus))
        {
            var status = PhpInput.Text(request.VerificationStatus);
            query = query.Where(p => p.VerificationStatus == status);
        }

        if (NeedsVerification(request.NeedsVerification))
        {
            // Pending products, and originals with a pending revision.
            query = query.Where(p => p.VerificationStatus == "pending"
                                     || (p.RevisionOfProductId == null && db.Products.Any(c => c.RevisionOfProductId == p.Id && c.VerificationStatus == "pending")));
        }

        var catalog = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        if (request.CategoryId is not null && catalog.Catalog.Find(PhpInput.IntVal(request.CategoryId)) is { IsActive: true } category)
        {
            var ids = CategoryIds(catalog.Catalog, category);
            query = query.Where(p => db.ProductCategories.Any(pc => pc.ProductId == p.Id && ids.Contains(pc.CategoryId)));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids2 = await Sorted(query, request.Sort, request.Order).Select(p => p.Id).Skip((request.Page - 1) * DashboardProductPage.PerPage)
            .Take(DashboardProductPage.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await PageAsync(catalog, ids2, total, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardProductPage> Handle(DashboardProductsAll request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Products.AsNoTracking();
        if (PhpInput.Truthy(request.Name))
        {
            var name = PhpInput.Text(request.Name);
            query = query.Where(p => p.Translations.Any(t => t.Name != null && t.Name.Contains(name)));
        }

        if (PhpInput.Truthy(request.Code))
        {
            var code = PhpInput.Text(request.Code);
            query = query.Where(p => p.Code == code);
        }

        var ids = await query.OrderBy(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var catalog = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        return await PageAsync(catalog, ids, ids.Count, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardProductPage> Handle(DashboardCategoryProducts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);

        // S-036 decision 3: an unknown category lists nothing (Laravel: lastLevel(null), a 500).
        List<long> ids = [];
        if (catalog.Catalog.Find(ProviderListingHandlers.RouteId(request.Id)) is { } category)
        {
            var categories = CategoryIds(catalog.Catalog, category);
            ids = await db.Products.AsNoTracking().Where(p => db.ProductCategories.Any(pc => pc.ProductId == p.Id && categories.Contains(pc.CategoryId)))
                .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        return await PageAsync(catalog, ids, ids.Count, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardProductPage> Handle(FindDashboardProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = ProviderListingHandlers.RouteId(request.Id);
        if (!await db.Products.AnyAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        return await OneAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardProductPage> Handle(DashboardProductsByIds request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ids = await db.Products.AsNoTracking().Where(p => request.Ids.Contains(p.Id)).OrderBy(p => p.Id).Select(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var catalog = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        return await PageAsync(catalog, ids, ids.Count, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardProductSaved> Handle(SaveDashboardProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var update = request.Id is not null;
        var routeId = update ? ProviderListingHandlers.RouteId(request.Id) : (long?)null;

        // V2's rules() opens with findOrFail and the ids its code may share: the product, its original and their revisions.
        IReadOnlyList<long> own = request.V2 && update
            ? await FamilyAsync(routeId!.Value, cancellationToken).ConfigureAwait(false)
            : routeId is { } single ? [single] : [];

        // ProductRequest: rules()'s checks, then validation, then findOrFail.
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        if (await ProductRequestChecks.RefusalAsync(db, input, catalog, update, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return new DashboardProductSaved(null, refusal);
        }

        await LaravelValidator.ValidateAsync(input, Rules(update, request.V2), request.Locale, cancellationToken,
            // unique:products,code,<product> (deleted products count).
            unique: (_, value, _, ct) => FreeAsync(PhpInput.Text(value), own, ct),
            exists: (_, value, parameters, ct) => ExistsAsync(parameters[0], value, routeId, ct)).ConfigureAwait(false);

        Product product;
        if (update)
        {
            product = await db.Products.Include(p => p.Translations).Include(p => p.Variants).Include(p => p.Images)
                .SingleOrDefaultAsync(p => p.Id == routeId, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        }
        else
        {
            // V2 stores products verified (an admin's own product needs no review).
            product = new Product { VerificationStatus = request.V2 ? "verified" : "pending" };
            db.Products.Add(product);
        }

        // V2: a revision is verified and applied to its original; a verified original with a live revision cannot be edited.
        var revision = request.V2 && product.RevisionOfProductId is not null;
        if (request.V2 && update && !revision && product.VerificationStatus == "verified"
            && await db.Products.AnyAsync(c => c.RevisionOfProductId == product.Id, cancellationToken).ConfigureAwait(false))
        {
            return new DashboardProductSaved(null, null, "dashboard.messages.cannot_edit_verified_product_with_children");
        }

        long? applied = null;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Apply(product, input, update);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (!update || ProductRequestChecks.Truthy(input.Value("category_ids")))
            {
                await SyncCategoriesAsync(product.Id, ProductRequestChecks.Elements(input.Value("category_ids")), cancellationToken).ConfigureAwait(false);
            }

            var variants = await DetailsAsync(product, input.Value("product_details"), cancellationToken).ConfigureAwait(false);
            ProductImages(product, input.Value("products_image"));
            SizeGuide(product, input.Value("size_guide"));
            if (request.V2)
            {
                await ListingAsync(product.Id, PhpInput.IntVal(input.Value("provider_id")), variants, update, cancellationToken).ConfigureAwait(false);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (revision)
            {
                product.VerificationStatus = "verified";
                applied = await RevisionMerge.ApplyAsync(db, disk, product, cancellationToken).ConfigureAwait(false);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Laravel's catch: an unknown provider id (or any refused write) answers the 422 fail body.
            return new DashboardProductSaved(null, null);
        }

        // An applied revision answers with its original (Laravel's $childProduct->parent).
        var page = await OneAsync(applied ?? product.Id, cancellationToken).ConfigureAwait(false);
        if (!update)
        {
            // Laravel prints the in-memory model after create(): unsent columns read null.
            var stored = page.Items[0] with
            {
                IsActive = PhpInput.Truthy(input.Value("is_active")),
                Ordering = input.Value("ordering") is { } ordering ? (int)PhpInput.Number(ordering) : 0,
                VerificationStatus = request.V2 ? "verified" : null,
            };
            page = page with { Items = [stored] };
        }

        return new DashboardProductSaved(page, null);
    }

    public async ValueTask<Unit> Handle(DeleteDashboardProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = ProviderListingHandlers.RouteId(request.Id);
        var product = await db.Products.Include(p => p.Images).SingleOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();

        // media()->delete() and the product's image folder; the product is soft-deleted (its listings stay, as in Laravel).
        RemoveImages(product.Images.ToList());
        product.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(DeleteDashboardProductImage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = ProviderListingHandlers.RouteId(request.Id);
        var image = await db.ProductImages.SingleOrDefaultAsync(i => i.Id == id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        RemoveImages([image]);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(DeleteDashboardVariant request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var variant = await VariantAsync(request.ProductId, request.VariantId, cancellationToken).ConfigureAwait(false);
        RemoveImages(await db.ProductImages.Where(i => i.ProductVariantId == variant.Id).ToListAsync(cancellationToken).ConfigureAwait(false));
        variant.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(AddVariantQuantity request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input, [new("quantity", "required|numeric|min:1")], request.Locale, cancellationToken).ConfigureAwait(false);
        var variant = await VariantAsync(request.ProductId, request.VariantId, cancellationToken).ConfigureAwait(false);
        variant.Quantity += (int)PhpInput.Number(request.Input.Value("quantity"));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary><c>$request->needs_verification == 1 || == 'true'</c> (PHP 8 loose comparison of a query string; absent reads "").</summary>
    private static bool NeedsVerification(object? value) =>
        PhpInput.Text(value) is var text && (text == "true" || (PhpInput.IsNumeric(text) && PhpInput.Number(text) == 1));

    /// <summary><c>lastLevel()</c>'s leaves; a leaf filters by itself (S-036 decision 3: Laravel's empty leaf list matched nothing).</summary>
    private static List<long> CategoryIds(CategoryCatalog catalog, CategoryNode category)
    {
        var leaves = catalog.LastLevel(category).Select(l => l.Id).ToList();
        return leaves.Count == 0 ? [category.Id] : leaves;
    }

    /// <summary><c>orderBy($request->sort ?? 'id', $request->order ?? 'desc')</c> over the allowed columns (S-036 decision 2).</summary>
    private static IOrderedQueryable<Product> Sorted(IQueryable<Product> query, object? sort, object? order)
    {
        var column = sort is null ? "id" : PhpInput.Text(sort);
        column = SortColumns.Contains(column) ? column : "id";
        var ascending = order is not null && string.Equals(PhpInput.Text(order), "asc", StringComparison.OrdinalIgnoreCase);
        IOrderedQueryable<Product> sorted = column switch
        {
            "created_at" => ascending ? query.OrderBy(p => p.CreatedAt) : query.OrderByDescending(p => p.CreatedAt),
            "code" => ascending ? query.OrderBy(p => p.Code) : query.OrderByDescending(p => p.Code),
            "ordering" => ascending ? query.OrderBy(p => p.Ordering) : query.OrderByDescending(p => p.Ordering),
            "is_active" => ascending ? query.OrderBy(p => p.IsActive) : query.OrderByDescending(p => p.IsActive),
            "verification_status" => ascending ? query.OrderBy(p => p.VerificationStatus) : query.OrderByDescending(p => p.VerificationStatus),
            _ => ascending ? query.OrderBy(p => p.Id) : query.OrderByDescending(p => p.Id),
        };
        return ascending ? sorted.ThenBy(p => p.Id) : sorted.ThenByDescending(p => p.Id);
    }

    private async Task<bool> FreeAsync(string code, IReadOnlyList<long> own, CancellationToken cancellationToken) =>
        !await db.Products.IgnoreQueryFilters().AnyAsync(p => p.Code == code && !own.Contains(p.Id), cancellationToken).ConfigureAwait(false);

    /// <summary>V2 <c>getRelatedProductIds</c>: the product, its revisions, its original and the original's revisions (deleted ones too).</summary>
    private async Task<IReadOnlyList<long>> FamilyAsync(long id, CancellationToken cancellationToken)
    {
        var original = await db.Products.Where(p => p.Id == id).Select(p => new { p.RevisionOfProductId }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        List<long> roots = original.RevisionOfProductId is { } parent ? [id, parent] : [id];
        var revisions = await db.Products.IgnoreQueryFilters().Where(p => p.RevisionOfProductId != null && roots.Contains(p.RevisionOfProductId.Value)).Select(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. roots, .. revisions];
    }

    /// <summary>
    /// V2's <c>ProviderProduct</c> (created on store, <c>firstOrCreate</c> on update) and a <c>ProviderProductDetail</c> per sent
    /// detail, priced from the saved variant (S-037 decision 6).
    /// </summary>
    private async Task ListingAsync(long productId, long providerId, IReadOnlyList<ProductVariant> variants, bool update, CancellationToken cancellationToken)
    {
        var listing = update
            ? await db.ProviderListings.Include(l => l.Variants).FirstOrDefaultAsync(l => l.ProductId == productId && l.ProviderUserId == providerId, cancellationToken)
                .ConfigureAwait(false)
            : null;
        if (listing is null)
        {
            listing = new ProviderListing { ProviderUserId = providerId, ProductId = productId };
            db.ProviderListings.Add(listing);
        }

        foreach (var variant in variants)
        {
            var listed = listing.Variants.FirstOrDefault(v => v.ProductVariantId == variant.Id);
            if (listed is null)
            {
                listed = new ProviderListingVariant { ProductVariantId = variant.Id };
                listing.Variants.Add(listed);
            }

            (listed.Quantity, listed.LimitNum, listed.Price, listed.PriceAfter) = (variant.Quantity, variant.LimitNum, variant.Price, variant.OfferPrice);
            listed.IsOffer = variant.OfferPrice is { } offer && offer != 0;
            listed.Percentage = listed.IsOffer && variant.Price != 0 ? (variant.Price - variant.OfferPrice!.Value) / variant.Price * 100 : null;
        }
    }

    /// <summary>The request's <c>exists</c> rules by table; <c>product_details</c> is scoped to the routed product (none on store).</summary>
    private Task<bool> ExistsAsync(string table, object? value, long? productId, CancellationToken cancellationToken)
    {
        var id = ClientAuthInput.CountryId(value);
        return table switch
        {
            "categories" => db.Categories.IgnoreQueryFilters().AnyAsync(c => c.Id == id, cancellationToken),
            "product_details" => db.ProductVariants.AnyAsync(v => v.Id == id && v.ProductId == productId, cancellationToken),
            "colors" => db.Colors.AnyAsync(c => c.Id == id, cancellationToken),
            "sizes" => db.Sizes.AnyAsync(s => s.Id == id, cancellationToken),
            "features" => db.Features.IgnoreQueryFilters().AnyAsync(f => f.Id == id, cancellationToken),
            "feature_values" => db.FeatureValues.AnyAsync(v => v.Id == id, cancellationToken),
            _ => db.ProductImages.AnyAsync(i => i.Id == id, cancellationToken),
        };
    }

    /// <summary><c>create</c>/<c>update(array_except($validated, ['product_details']))</c>: the sent columns and translations.</summary>
    private static void Apply(Product product, IValidationData input, bool update)
    {
        product.OwnerProviderUserId = PhpInput.IntVal(input.Value("provider_id"));
        if (input.Value("is_active") is { } active)
        {
            product.IsActive = PhpInput.Truthy(active);
        }

        if (input.Has("ordering"))
        {
            product.Ordering = input.Value("ordering") is { } ordering ? (int)PhpInput.Number(ordering) : null;
        }

        if (input.Has("code"))
        {
            product.Code = input.Value("code") is { } code ? PhpInput.Text(code) : null;
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var translation = product.Translations.FirstOrDefault(t => t.Locale == locale);
            if (input.Value(locale) is not IDictionary)
            {
                continue;
            }

            if (translation is null)
            {
                translation = new ProductTranslation { Locale = locale };
                product.Translations.Add(translation);
            }

            if (!update || input.Has(locale + ".name"))
            {
                translation.Name = Text(input.Value(locale + ".name"));
            }

            if (!update || input.Has(locale + ".desc"))
            {
                translation.Desc = Text(input.Value(locale + ".desc"));
            }
        }
    }

    private async Task SyncCategoriesAsync(long productId, IEnumerable<object?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Select(id => PhpInput.IntVal(id)).Distinct().ToList();
        await db.ProductCategories.Where(pc => pc.ProductId == productId && !wanted.Contains(pc.CategoryId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var kept = await db.ProductCategories.Where(pc => pc.ProductId == productId).Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in wanted.Except(kept))
        {
            db.ProductCategories.Add(new ProductCategory { ProductId = productId, CategoryId = id });
        }
    }

    /// <summary>
    /// <c>product_details</c>: a detail naming <c>product_detail_id</c> updates that variant (S-036 decision 5: Laravel's
    /// updateOrCreate wrote the id into an unknown column, a 422), any other creates one; each detail's media are added or,
    /// with <c>image_id</c>, replace that image of the product.
    /// </summary>
    private async Task<List<ProductVariant>> DetailsAsync(Product product, object? details, CancellationToken cancellationToken)
    {
        var saved = new List<ProductVariant>();
        foreach (var detail in ProductRequestChecks.Elements(details).OfType<IDictionary>())
        {
            var variant = detail["product_detail_id"] is { } existing
                ? product.Variants.Single(v => v.Id == PhpInput.IntVal(existing))
                : null;
            if (variant is null)
            {
                variant = new ProductVariant { ProductId = product.Id };
                product.Variants.Add(variant);
            }

            foreach (var field in VariantFields.Where(f => detail.Contains(f)))
            {
                SetVariant(variant, field, detail[field]);
            }

            variant.Features = detail["features"] is IDictionary features ? FeaturesJson(features) : null;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            foreach (var media in ProductRequestChecks.Elements(detail["media"]).OfType<IDictionary>())
            {
                if (media["image"] is UploadedFileContent file)
                {
                    Replace(product, media["image_id"], variant.Id, "product_detail", file);
                }
            }

            saved.Add(variant);
        }

        return saved;
    }

    private static void SetVariant(ProductVariant variant, string field, object? value)
    {
        switch (field)
        {
            case "color_id":
                variant.ColorId = value is null ? null : PhpInput.IntVal(value);
                break;
            case "size_id":
                variant.SizeId = value is null ? null : PhpInput.IntVal(value);
                break;
            case "quantity":
                variant.Quantity = value is null ? 0 : (int)PhpInput.Number(value);
                break;
            case "limit_num":
                variant.LimitNum = value is null ? null : (int)PhpInput.Number(value);
                break;
            case "price":
                variant.Price = value is null ? 0 : (decimal)PhpInput.Number(value);
                break;
            case "offer_price":
                variant.OfferPrice = value is null ? null : (decimal)PhpInput.Number(value);
                break;
            default:
                variant.Code = value is null ? null : PhpInput.Text(value);
                break;
        }
    }

    /// <summary>The <c>features</c> cast: the sent entries as a JSON list.</summary>
    private static string FeaturesJson(IDictionary features) => JsonSerializer.Serialize(features.Values.Cast<object?>().Select(Plain));

    private static object? Plain(object? value) => value switch
    {
        IDictionary map => map.Keys.Cast<object>().ToDictionary(k => Convert.ToString(k, CultureInfo.InvariantCulture)!, k => Plain(map[k])),
        null => null,
        _ => PhpInput.Text(value),
    };

    /// <summary><c>products_image</c>: an entry with a file is added, or replaces the product image named by <c>image_id</c>.</summary>
    private void ProductImages(Product product, object? images)
    {
        foreach (var entry in ProductRequestChecks.Elements(images).OfType<IDictionary>())
        {
            if (entry["image"] is UploadedFileContent file)
            {
                Replace(product, entry["image_id"], null, "product", file);
            }
        }
    }

    /// <summary>ProductObserver::saved: a sent size guide replaces the old one.</summary>
    private void SizeGuide(Product product, object? guide)
    {
        if (guide is UploadedFileContent file)
        {
            RemoveImages(product.Images.Where(i => i.Option == "size_guide").ToList());
            Replace(product, null, null, "size_guide", file);
        }
    }

    /// <summary>
    /// Uploads into <c>products/{product}[/{variant}]</c>: a new image, or a new file for the product's image
    /// <paramref name="imageId"/> (S-036 decision 5: another product's image is a 404).
    /// </summary>
    private void Replace(Product product, object? imageId, long? variantId, string option, UploadedFileContent file)
    {
        var folder = "products/" + product.Id.ToString(CultureInfo.InvariantCulture)
                     + (variantId is { } v ? "/" + v.ToString(CultureInfo.InvariantCulture) : "");
        if (imageId is null)
        {
            product.Images.Add(new ProductImage { ProductId = product.Id, ProductVariantId = variantId, Option = option, File = uploads.UploadImage(file, folder) });
            return;
        }

        var image = product.Images.SingleOrDefault(i => i.Id == PhpInput.IntVal(imageId)) ?? throw new ModelNotFoundException();
        disk.Delete(ProviderListingHandlers.ImagePath(image.ProductId, image.ProductVariantId, image.File));
        image.File = uploads.UploadImage(file, folder);
    }

    private void RemoveImages(List<ProductImage> images)
    {
        foreach (var image in images)
        {
            db.ProductImages.Remove(image);
            disk.Delete(ProviderListingHandlers.ImagePath(image.ProductId, image.ProductVariantId, image.File));
        }
    }

    /// <summary><c>ProductDetail::where('product_id', $product)-&gt;findOrFail($detail)</c>.</summary>
    private async Task<ProductVariant> VariantAsync(string productId, string variantId, CancellationToken cancellationToken)
    {
        var product = ProviderListingHandlers.RouteId(productId);
        var id = ProviderListingHandlers.RouteId(variantId);
        return await db.ProductVariants.SingleOrDefaultAsync(v => v.Id == id && v.ProductId == product, cancellationToken).ConfigureAwait(false)
               ?? throw new ModelNotFoundException();
    }

    private async Task<DashboardProductPage> OneAsync(long id, CancellationToken cancellationToken)
    {
        var catalog = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        return await PageAsync(catalog, [id], 1, 1, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DashboardProductPage> PageAsync(CatalogData catalog, List<long> ids, long total, int page, CancellationToken cancellationToken)
    {
        var views = await ProductLoader.ProductsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        var rows = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.OwnerProviderUserId, p.IsActive, p.Ordering, p.VerificationStatus, p.CreatedAt }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var features = await db.ProductVariants.AsNoTracking().Where(v => ids.Contains(v.ProductId)).Select(v => new { v.Id, v.Features })
            .ToDictionaryAsync(v => v.Id, v => v.Features, cancellationToken).ConfigureAwait(false);

        // rate_avg: providerProductDetails()->avg('rate_avg'); number_of_orders: order lines of those listing variants.
        var listed = await (from v in db.ProviderListingVariants
                            join l in db.ProviderListings on v.ProviderListingId equals l.Id
                            where ids.Contains(l.ProductId)
                            select new { l.ProductId, v.Id, v.RateAvg }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var listedIds = listed.Select(l => l.Id).ToList();
        var orders = await db.OrderItems.AsNoTracking().Where(i => listedIds.Contains(i.ProviderListingVariantId)).GroupBy(i => i.ProviderListingVariantId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken).ConfigureAwait(false);

        var providerIds = rows.Select(r => r.OwnerProviderUserId).OfType<long>().Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => providerIds.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var data = new DashboardProductData(
            catalog,
            await SizesAsync(catalog, cancellationToken).ConfigureAwait(false),
            await FeaturesAsync(cancellationToken).ConfigureAwait(false),
            (await PeopleViews.LoadAsync(db, users, cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Id));

        var items = ids.Where(id => views.ContainsKey(id)).Select(id =>
        {
            var row = rows.Single(r => r.Id == id);
            var rates = listed.Where(l => l.ProductId == id).ToList();
            return new DashboardProduct(
                views[id], row.OwnerProviderUserId, row.IsActive, row.Ordering ?? 0, row.VerificationStatus, row.CreatedAt,
                rates.Count == 0 ? 0 : (double)rates.Average(r => r.RateAvg), rates.Sum(r => orders.GetValueOrDefault(r.Id)),
                views[id].Variants.ToDictionary(v => v.Id, v => features.GetValueOrDefault(v.Id)));
        }).ToList();
        return new DashboardProductPage(data, items, total, page);
    }

    /// <summary>SimpleSizeResource nests the size's categories.</summary>
    private async Task<IReadOnlyDictionary<long, SizeDetail>> SizesAsync(CatalogData catalog, CancellationToken cancellationToken)
    {
        var links = await db.CategorySizes.AsNoTracking().Select(cs => new { cs.SizeId, cs.CategoryId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return catalog.Sizes.Values.ToDictionary(s => s.Id, s => s with { CategoryIds = links.Where(l => l.SizeId == s.Id).Select(l => l.CategoryId).Order().ToList() });
    }

    private async Task<IReadOnlyDictionary<long, FeatureDetail>> FeaturesAsync(CancellationToken cancellationToken)
    {
        var features = await db.Features.AsNoTracking().Include(f => f.Translations).Include(f => f.Values).ThenInclude(v => v.Translations)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return features.ToDictionary(f => f.Id, f => new FeatureDetail(
            f.Id, f.IsActive, f.Ordering,
            f.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal),
            f.Values.OrderBy(v => v.Id).Select(v => new FeatureValueDetail(v.Id, v.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal))).ToList(),
            []));
    }

    private static string? Text(object? value) => value is null ? null : PhpInput.Text(value);
}
