using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary><c>own_products</c> index (v1, or v2 with the verification filter and originals only).</summary>
public sealed record OwnProductPage(long UserId, bool V2, object? Keyword, object? Code, object? CategoryIds, object? VerificationStatus, string? Sorted, int Page)
    : IRequest<ProductPage>;

/// <summary><c>own_products/{id}</c>: any live product (Laravel does not scope <c>show</c>).</summary>
public sealed record FindProduct(string Id) : IRequest<ProductPage>;

/// <summary>Store (<see cref="Id"/> null) or update one of the provider's own products.</summary>
public sealed record SaveOwnProduct(string? Id, long UserId, IValidationData Input, string Locale) : IRequest<OwnProductSaved>;

/// <summary><c>own_products/{id}</c> delete.</summary>
public sealed record DeleteOwnProduct(string Id, long UserId) : IRequest<Unit>;

public enum OwnProductOutcome
{
    /// <summary>Stored, or updated in place.</summary>
    Saved,

    /// <summary>A pending revision was created (<see cref="OwnProductSaved.Product"/> is the revision).</summary>
    Revision,

    /// <summary>The product already has a pending revision (v2's 422 <c>error</c> answer).</summary>
    PendingRevision,

    /// <summary>A FormRequest refusal: 422 <c>fail</c> with <see cref="OwnProductSaved.Message"/> (a translation key).</summary>
    Refused,

    /// <summary>Laravel's caught exception: 422 <c>fail</c> with the <c>messages</c> key.</summary>
    Failed,
}

/// <summary>A save's outcome and what its answer prints.</summary>
public sealed record OwnProductSaved(OwnProductOutcome Outcome, ProductPage? Page = null, string? Message = null, IReadOnlyList<ChangedGroup>? Changes = null);

/// <summary>One <c>changed_fields</c> entry: a <c>trackable_product_fields</c> category and its changed fields.</summary>
public sealed record ChangedGroup(string Key, string Label, IReadOnlyList<string> Fields);

/// <summary>
/// origin/release <c>Api/Provider/Product/OwnProductsController</c> and its V2 (S-035): products a provider creates
/// (<c>products.provider_id</c>), each sold through the provider's own listing. V2 sends changes to a verified product to
/// the dashboard as a pending revision (<c>ProductVerificationService</c>).
/// </summary>
public sealed class OwnProductHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<OwnProductPage, ProductPage>,
    IRequestHandler<FindProduct, ProductPage>,
    IRequestHandler<SaveOwnProduct, OwnProductSaved>,
    IRequestHandler<DeleteOwnProduct, Unit>
{
    /// <summary><c>paginate(16)</c>.</summary>
    public const int PerPage = 16;

    /// <summary><c>config('trackable_product_fields.categories')</c>.</summary>
    private static readonly (string Key, string Label, string[] Fields)[] Trackable =
    [
        ("basic_info", "Basic Information", ["ar.name", "en.name", "ar.desc", "en.desc", "code", "is_active"]),
        ("pricing", "Pricing Information", ["price", "offer_price", "percentage"]),
        ("inventory", "Inventory Management", ["quantity", "limit_num"]),
        ("categorization", "Category Assignment", ["category_ids"]),
        ("media", "Media Content", ["images", "size_guide"]),
    ];

    private static readonly string[] TextFields = ["name", "desc"];

    private static readonly string[] MediaFields = ["images", "size_guide"];

    private static readonly string[] DetailFields = ["price", "offer_price", "quantity", "limit_num"];

    /// <summary><c>OwnProductRequest</c>: required on store, optional on update.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("images", status + "|array"),
            new("images.*", status + "|image|mimes:jpg,jpeg,png"),
            new("category_ids", status + "|array|min:1"),
            new("category_ids.*", "nullable|exists:categories,id"),
            new("price", status + "|numeric|gt:0"),
            new("offer_price", "nullable|numeric|gt:0|lt:price"),
            new("quantity", status + "|numeric|gt:0"),
            new("limit_num", status + "|numeric|gt:0"),
            new("code", "nullable|string|min:3|max:1000|unique:products,code"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new(locale + ".name", status + "|string|between:2,255"));
            rules.Add(new(locale + ".desc", status + "|string|between:2,500"));
        }

        return rules;
    }

    public async ValueTask<ProductPage> Handle(OwnProductPage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var query = db.Products.AsNoTracking().Where(p => p.OwnerProviderUserId == request.UserId);

        // Laravel chains the keyword's orWhere without a group, so names of other providers' products matched too; the
        // group keeps the list to the provider's own products (S-035 decision 1, S-030 decision 3 pattern).
        if (PhpInput.Truthy(request.Keyword))
        {
            var keyword = PhpInput.Text(request.Keyword);
            var pattern = "%" + keyword + "%";
            query = query.Where(p => p.Code == keyword
                || p.Translations.Any(t => EF.Functions.Like(t.Name!, pattern) || EF.Functions.Like(t.Desc!, pattern)));
        }

        if (PhpInput.Truthy(request.Code))
        {
            var code = PhpInput.Text(request.Code);
            query = query.Where(p => p.Code == code);
        }

        // Category::whereIn('id', category_ids)->pluck('id'): unknown ids drop out, and an empty result filters nothing.
        if (!ProviderListingHandlers.LooseNull(request.CategoryIds))
        {
            var wanted = Elements(request.CategoryIds).Select(id => PhpInput.IntVal(id)).ToList();
            var categories = wanted.Where(id => data.Catalog.Find(id) is not null).ToList();
            if (categories.Count > 0)
            {
                query = query.Where(p => db.ProductCategories.Any(pc => pc.ProductId == p.Id && categories.Contains(pc.CategoryId)));
            }
        }

        if (request.V2)
        {
            query = Verification(query, request.VerificationStatus);
        }

        // The order lines of every listing of the product (order_items joined through provider_products).
        Expression<Func<Product, bool>> ordered = p => db.OrderItems.Any(i => db.ProviderListingVariants.Any(v => v.Id == i.ProviderListingVariantId
            && db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == p.Id)));
        Expression<Func<Product, int>> lines = p => db.OrderItems.Count(i => db.ProviderListingVariants.Any(v => v.Id == i.ProviderListingVariantId
            && db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == p.Id)));

        // Inner joins in Laravel: products never ordered drop out of the two popular sorts (S-035 decision 7).
        var sorted = request.Sorted switch
        {
            "most_popular" => query.Where(ordered).OrderByDescending(lines).ThenByDescending(p => p.CreatedAt),
            "least_popular" => query.Where(ordered).OrderBy(lines).ThenByDescending(p => p.CreatedAt),
            _ => query.OrderByDescending(p => p.CreatedAt),
        };
        sorted = sorted.ThenByDescending(p => p.Id);
        var total = await sorted.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await sorted.Select(p => p.Id).Skip((request.Page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductLoader.ProductsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        return new ProductPage(data, ids.Select(id => products[id]).ToList(), total, request.Page);
    }

    public async ValueTask<ProductPage> Handle(FindProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = ProviderListingHandlers.RouteId(request.Id);
        if (!await db.Products.AnyAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        return await PageAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<OwnProductSaved> Handle(SaveOwnProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var update = request.Id is not null;
        Product? product = null;
        if (update)
        {
            // Laravel finds any product; only the provider's own products here (S-035 decision 2).
            var id = ProviderListingHandlers.RouteId(request.Id);
            product = await db.Products.Include(p => p.Translations).Include(p => p.Variants).Include(p => p.Images)
                .SingleOrDefaultAsync(p => p.Id == id && p.OwnerProviderUserId == request.UserId, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }

        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        if (await RefusalAsync(input, catalog, update, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return new OwnProductSaved(OwnProductOutcome.Refused, Message: refusal);
        }

        var related = product is null ? [] : await RelatedIdsAsync(product, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input, Rules(update), request.Locale, cancellationToken,
            unique: (_, value, _, ct) => Free(PhpInput.Text(value), related, ct),
            exists: (_, value, _, ct) => db.Categories.IgnoreQueryFilters().AnyAsync(c => c.Id == ClientAuthInput.CountryId(value), ct)).ConfigureAwait(false);

        if (product is null)
        {
            return await StoreAsync(request.UserId, input, cancellationToken).ConfigureAwait(false);
        }

        // V2 (and V1, S-035 decision 5): a revision is edited in place; one pending revision at a time; a verified
        // product's tracked changes become a pending revision; anything else is edited in place.
        if (product.RevisionOfProductId is null)
        {
            if (await db.Products.AnyAsync(c => c.RevisionOfProductId == product.Id && c.VerificationStatus == "pending", cancellationToken).ConfigureAwait(false))
            {
                return new OwnProductSaved(OwnProductOutcome.PendingRevision);
            }

            if (product.VerificationStatus == "verified" && await TrackedChangesAsync(product, input, cancellationToken).ConfigureAwait(false))
            {
                return await ReviseAsync(product, input, cancellationToken).ConfigureAwait(false);
            }
        }

        return await UpdateAsync(product, input, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Unit> Handle(DeleteOwnProduct request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = ProviderListingHandlers.RouteId(request.Id);
        var product = await db.Products.Include(p => p.Images).SingleOrDefaultAsync(p => p.Id == id && p.OwnerProviderUserId == request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();

        // The product and its revisions are soft-deleted (V2; V1 left the revisions, S-035 decision 5) and their
        // product images and size guides deleted (ProductObserver::deleted).
        var now = DateTime.UtcNow;
        product.DeletedAt = now;
        RemoveImages(product, product.Images.Where(i => i.Option is "product" or "size_guide").ToList());
        foreach (var revision in await db.Products.Where(p => p.RevisionOfProductId == product.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            revision.DeletedAt = now;
        }

        // The provider's listings of it are deleted with their cart lines and favourites; a listing whose variants were
        // ordered or rated is history and is deactivated instead (S-035 decision 4).
        var listings = await db.ProviderListings.Include(l => l.Variants).Where(l => l.ProductId == product.Id && l.ProviderUserId == request.UserId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var listing in listings)
        {
            var variants = listing.Variants.Select(v => v.Id).ToList();
            await db.CartItems.Where(i => variants.Contains(i.ProviderListingVariantId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await db.Favourites.Where(f => variants.Contains(f.ProviderListingVariantId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            if (await db.OrderItems.AnyAsync(i => variants.Contains(i.ProviderListingVariantId), cancellationToken).ConfigureAwait(false)
                || await db.Ratings.AnyAsync(r => variants.Contains(r.ProviderListingVariantId), cancellationToken).ConfigureAwait(false))
            {
                listing.IsActive = false;
                continue;
            }

            db.ProviderListingVariants.RemoveRange(listing.Variants);
            db.ProviderListings.Remove(listing);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary>V2: <c>verification_status</c> (accepted → verified, refused → rejected); originals only unless pending or refused are asked for.</summary>
    private static IQueryable<Product> Verification(IQueryable<Product> query, object? status)
    {
        var asked = PhpInput.Truthy(status) ? PhpInput.Text(status) : null;
        if (asked is not null)
        {
            var stored = asked switch
            {
                "accepted" => "verified",
                "refused" => "rejected",
                _ => asked,
            };
            query = query.Where(p => p.VerificationStatus == stored);
        }

        return asked is "pending" or "refused" or "rejected" ? query : query.Where(p => p.RevisionOfProductId == null);
    }

    /// <summary>
    /// <c>OwnProductRequest::rules()</c>'s checks before validation: features, pictures, colour/size per category root, and
    /// one main category. A refusal is a translation key; an unknown first category fails like Laravel (500).
    /// </summary>
    private async Task<string?> RefusalAsync(IValidationData input, CategoryCatalog catalog, bool update, CancellationToken cancellationToken)
    {
        var categoryIds = input.Value("category_ids");
        if (input.Value("product_details") is IDictionary details)
        {
            foreach (var entry in details.Values)
            {
                var detail = entry as IDictionary;
                if (detail?["features"] is IDictionary features)
                {
                    foreach (var feature in features.Values.OfType<IDictionary>())
                    {
                        var featureId = PhpInput.IntVal(feature["feature_id"]);
                        var valueId = PhpInput.IntVal(feature["value_id"]);
                        if (!await db.FeatureValues.AnyAsync(v => v.Id == valueId && v.FeatureId == featureId, cancellationToken).ConfigureAwait(false))
                        {
                            return "dashboard.error.value_id_not_true";
                        }
                    }
                }

                var media = detail?["media"] is not null;
                var productsImage = input.Value("products_image") is not null;
                if (media && productsImage)
                {
                    return "dashboard.error.add_picture_details_or_product";
                }

                if (!update && !media && !productsImage)
                {
                    return "dashboard.error.image_required";
                }

                foreach (var categoryId in Elements(categoryIds))
                {
                    var root = Root(catalog, categoryId);
                    if (detail?["color_id"] is not null && !root.HaveColor)
                    {
                        return "dashboard.error.you_cant_add_color_in_this_category";
                    }

                    if (detail?["size_id"] is not null && !root.HaveSize)
                    {
                        return "dashboard.error.you_cant_add_size_in_this_category";
                    }
                }
            }
        }

        if (Truthy(categoryIds))
        {
            var ids = Elements(categoryIds).ToList();
            var rootId = Root(catalog, ids.FirstOrDefault()).Id;
            foreach (var id in ids)
            {
                // Category::findOrFail: an unknown category answers 404.
                var category = catalog.Find(PhpInput.IntVal(id)) ?? throw new ModelNotFoundException();
                if (catalog.Root(category).Id != rootId)
                {
                    return "dashboard.error.root_not_true";
                }
            }
        }

        return null;
    }

    /// <summary><c>root(Category::find($id))</c>: an unknown category is a PHP error (500).</summary>
    private static CategoryNode Root(CategoryCatalog catalog, object? id) =>
        catalog.Find(PhpInput.IntVal(id)) is { } node ? catalog.Root(node) : throw new InvalidOperationException("root() of a missing category.");

    /// <summary><c>getRelatedProductIds</c>: the product, its revisions, its original and the original's revisions, deleted ones included.</summary>
    private async Task<List<long>> RelatedIdsAsync(Product product, CancellationToken cancellationToken)
    {
        var original = product.RevisionOfProductId;
        return await db.Products.IgnoreQueryFilters()
            .Where(p => p.Id == product.Id || p.RevisionOfProductId == product.Id || (original != null && (p.Id == original || p.RevisionOfProductId == original)))
            .Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>Rule::unique('products', 'code')-&gt;whereNotIn('id', $related)</c> (deleted products count).</summary>
    private async Task<bool> Free(string code, List<long> related, CancellationToken cancellationToken) =>
        !await db.Products.IgnoreQueryFilters().AnyAsync(p => p.Code == code && !related.Contains(p.Id), cancellationToken).ConfigureAwait(false);

    private async Task<OwnProductSaved> StoreAsync(long userId, IValidationData input, CancellationToken cancellationToken)
    {
        // OwnProductRequest's checks already answered 404 for a null or unknown category id.
        var categories = Elements(input.Value("category_ids")).ToList();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var product = new Product { OwnerProviderUserId = userId, Code = input.Value("code") is { } code ? PhpInput.Text(code) : null };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            product.Translations.Add(new ProductTranslation { Locale = locale, Name = Text(input.Value(locale + ".name")), Desc = Text(input.Value(locale + ".desc")) });
        }

        var offer = input.Value("offer_price");
        var price = Money(input.Value("price"));

        // V1 left limit_num off the product detail; both versions store it (the listing variant always had it).
        var variant = new ProductVariant
        {
            Price = price,
            OfferPrice = offer is null ? null : Money(offer),
            Quantity = Whole(input.Value("quantity"))!.Value,
            LimitNum = Whole(input.Value("limit_num")),
        };
        product.Variants.Add(variant);
        db.Products.Add(product);

        // product_detail_id => null in Laravel; the listing variant sells the new product variant here (S-034 decision 1).
        var listing = new ProviderListing { ProviderUserId = userId, IsActive = true };
        listing.Variants.Add(new ProviderListingVariant
        {
            Quantity = variant.Quantity,
            LimitNum = variant.LimitNum,
            Price = price,
            PriceAfter = variant.OfferPrice,
            IsOffer = PhpInput.Truthy(offer),
            Percentage = PhpInput.Truthy(offer) ? (price - variant.OfferPrice!.Value) / price * 100 : null,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        listing.ProductId = product.Id;
        listing.Variants[0].ProductVariantId = variant.Id;
        db.ProviderListings.Add(listing);
        foreach (var category in categories.Select(id => PhpInput.IntVal(id)).Distinct())
        {
            db.ProductCategories.Add(new ProductCategory { ProductId = product.Id, CategoryId = category });
        }

        Upload(product, input, product.Id);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new OwnProductSaved(OwnProductOutcome.Saved, await PageAsync(product.Id, cancellationToken).ConfigureAwait(false));
    }

    /// <summary><c>updateProductDirectly</c>: texts, code, every variant's numbers, the first listing variant, categories, images.</summary>
    private async Task<OwnProductSaved> UpdateAsync(Product product, IValidationData input, CancellationToken cancellationToken)
    {
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var translation = product.Translations.SingleOrDefault(t => t.Locale == locale);
            foreach (var attribute in TextFields.Where(a => input.Has(locale + "." + a)))
            {
                if (translation is null)
                {
                    translation = new ProductTranslation { Locale = locale };
                    product.Translations.Add(translation);
                }

                var value = Text(input.Value(locale + "." + attribute));
                if (attribute == "name")
                {
                    translation.Name = value;
                }
                else
                {
                    translation.Desc = value;
                }
            }
        }

        // V2 never wrote the sent code (S-035 decision 6).
        if (input.Has("code"))
        {
            product.Code = input.Value("code") is { } code ? PhpInput.Text(code) : null;
        }

        // first()->update() on no listing variant is a PHP Error, which Laravel's catch (\Exception) does not catch (500).
        var listed = await FirstListedAsync(product.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The product has no listing variant.");
        if ((input.Has("price") && input.Value("price") is null) || (input.Has("quantity") && input.Value("quantity") is null))
        {
            // A null written into a NOT NULL column: Laravel's caught 422 (V1 dumped it as a 500, S-035 decision 5).
            return new OwnProductSaved(OwnProductOutcome.Failed);
        }

        var offer = input.Value("offer_price");
        foreach (var variant in product.Variants)
        {
            Numbers(input, variant);
            if (offer is null)
            {
                variant.OfferPrice = null;
            }
        }

        if (input.Has("price"))
        {
            listed.Price = Money(input.Value("price"));
        }

        if (input.Has("quantity"))
        {
            listed.Quantity = Whole(input.Value("quantity"))!.Value;
        }

        if (input.Has("limit_num"))
        {
            listed.LimitNum = Whole(input.Value("limit_num"));
        }

        // Laravel wrote offer_price into provider_product_details (no such column): every offer update failed. The offer
        // is applied as intended, with its percentage of the price (S-035 decision 3).
        listed.IsOffer = offer is not null;
        listed.PriceAfter = offer is null ? null : Money(offer);
        listed.Percentage = offer is null ? null : (listed.Price - listed.PriceAfter!.Value) / listed.Price * 100;

        if (Truthy(input.Value("category_ids")))
        {
            await SyncCategoriesAsync(product.Id, Elements(input.Value("category_ids")).ToList(), cancellationToken).ConfigureAwait(false);
        }

        if (product.VerificationStatus == "rejected")
        {
            product.VerificationStatus = "pending";
        }

        Upload(product, input, product.Id);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new OwnProductSaved(OwnProductOutcome.Saved, await PageAsync(product.Id, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// <c>createChildProduct</c>: a pending copy of the product with the sent changes — texts, the first variant, the first
    /// listing and its first variant, categories, and the images (copied unless new ones are sent).
    /// </summary>
    private async Task<OwnProductSaved> ReviseAsync(Product product, IValidationData input, CancellationToken cancellationToken)
    {
        var changes = await ChangesAsync(product, input, cancellationToken).ConfigureAwait(false);
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var revision = new Product
        {
            OwnerProviderUserId = product.OwnerProviderUserId,
            RevisionOfProductId = product.Id,
            VerificationStatus = "pending",
            RejectedReason = product.RejectedReason,
            ReviewedAt = product.ReviewedAt,
            IsActive = product.IsActive,
            Code = input.Has("code") && input.Value("code") is { } code ? PhpInput.Text(code) : product.Code,
        };
        foreach (var translation in product.Translations)
        {
            revision.Translations.Add(new ProductTranslation { Locale = translation.Locale, Name = translation.Name, Desc = translation.Desc, Slug = translation.Slug });
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            foreach (var attribute in TextFields)
            {
                if (input.Value(locale + "." + attribute) is not { } sent)
                {
                    continue;
                }

                var translation = revision.Translations.SingleOrDefault(t => t.Locale == locale);
                if (translation is null)
                {
                    translation = new ProductTranslation { Locale = locale };
                    revision.Translations.Add(translation);
                }

                if (attribute == "name")
                {
                    translation.Name = PhpInput.Text(sent);
                }
                else
                {
                    translation.Desc = PhpInput.Text(sent);
                }
            }
        }

        // Only the sent, non-null numbers change the copy.
        var original = product.Variants.Where(v => v.DeletedAt is null).OrderBy(v => v.Id).FirstOrDefault();
        ProductVariant? copy = null;
        if (original is not null)
        {
            copy = new ProductVariant
            {
                ColorId = original.ColorId,
                SizeId = original.SizeId,
                Features = original.Features,
                Quantity = input.Value("quantity") is { } quantity ? Whole(quantity)!.Value : original.Quantity,
                LimitNum = input.Value("limit_num") is { } limit ? Whole(limit) : original.LimitNum,
                Price = input.Value("price") is { } price ? Money(price) : original.Price,
                OfferPrice = input.Value("offer_price") is { } offerPrice ? Money(offerPrice) : original.OfferPrice,
                Code = original.Code,
            };
            revision.Variants.Add(copy);
        }

        db.Products.Add(revision);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var listing = await db.ProviderListings.AsNoTracking().Where(l => l.ProductId == product.Id).OrderBy(l => l.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (listing is not null)
        {
            var listingCopy = new ProviderListing { ProviderUserId = listing.ProviderUserId, ProductId = revision.Id, IsActive = listing.IsActive, Ordering = listing.Ordering };
            var listed = copy is null ? null : await FirstListedAsync(product.Id, cancellationToken).ConfigureAwait(false);
            if (listed is not null)
            {
                // Laravel copied the original's product_detail_id; the copy sells the revision's own variant.
                var offer = input.Value("offer_price");
                var sentPrice = input.Value("price");
                listingCopy.Variants.Add(new ProviderListingVariant
                {
                    ProductVariantId = copy!.Id,
                    Quantity = input.Value("quantity") is { } quantity ? Whole(quantity)!.Value : listed.Quantity,
                    LimitNum = input.Value("limit_num") is { } limit ? Whole(limit) : listed.LimitNum,
                    Price = sentPrice is null ? listed.Price : Money(sentPrice),
                    IsOffer = offer is not null || (!input.Has("offer_price") && listed.IsOffer),
                    PriceAfter = offer is not null ? Money(offer) : input.Has("offer_price") ? null : listed.PriceAfter,
                    // offer_price lt:price: an offer always comes with a price.
                    Percentage = offer is not null
                        ? (Money(sentPrice) - Money(offer)) / Money(sentPrice) * 100
                        : input.Has("offer_price") ? null : listed.Percentage,
                    Code = listed.Code,
                });
            }

            db.ProviderListings.Add(listingCopy);
        }

        var categories = input.Has("category_ids")
            ? Elements(input.Value("category_ids")).ToList()
            : (await db.ProductCategories.Where(pc => pc.ProductId == product.Id).Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false)).Cast<object?>().ToList();
        await SyncCategoriesAsync(revision.Id, categories, cancellationToken).ConfigureAwait(false);

        // The sent images (Laravel uploaded them twice: the observer ran on create and on the translation save), else
        // copies of the original's product images and size guide (a sent size guide replaces the copied one).
        if (input.Value("images") is not IDictionary { Count: > 0 })
        {
            var sizeGuide = input.Value("size_guide") is UploadedFileContent;
            foreach (var image in product.Images.Where(i => i.ProductVariantId is null && !(sizeGuide && i.Option == "size_guide")).OrderBy(i => i.Id))
            {
                if (disk.Read(ProviderListingHandlers.ImagePath(product.Id, null, image.File)) is { } bytes)
                {
                    disk.Put(ProviderListingHandlers.ImagePath(revision.Id, null, image.File), bytes);
                }

                revision.Images.Add(new ProductImage { Option = image.Option, File = image.File });
            }
        }

        Upload(revision, input, revision.Id);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new OwnProductSaved(OwnProductOutcome.Revision, await PageAsync(revision.Id, cancellationToken).ConfigureAwait(false), Changes: changes);
    }

    /// <summary><c>hasTrackableFieldChanges</c>: texts, code / is_active, the first variant's numbers, categories, uploads.</summary>
    private async Task<bool> TrackedChangesAsync(Product product, IValidationData input, CancellationToken cancellationToken)
    {
        if (CountryCommandHandlers.Locales.Any(locale => TextChanged(product, input, locale, "name") || TextChanged(product, input, locale, "desc"))
            || ModelChanged(product, input, "code") || ModelChanged(product, input, "is_active"))
        {
            return true;
        }

        var variant = product.Variants.Where(v => v.DeletedAt is null).OrderBy(v => v.Id).FirstOrDefault();
        if (variant is not null && DetailFields.Any(field => DetailChanged(variant, input, field)))
        {
            return true;
        }

        return await CategoriesChangedAsync(product, input, cancellationToken).ConfigureAwait(false) || Uploaded(input, "images") || Uploaded(input, "size_guide");
    }

    /// <summary><c>getChangedFields</c>: the tracked fields the request changes, by <c>trackable_product_fields</c> category.</summary>
    private async Task<List<ChangedGroup>> ChangesAsync(Product product, IValidationData input, CancellationToken cancellationToken)
    {
        var variant = product.Variants.Where(v => v.DeletedAt is null).OrderBy(v => v.Id).FirstOrDefault();
        var categories = await CategoriesChangedAsync(product, input, cancellationToken).ConfigureAwait(false);
        var groups = new List<ChangedGroup>();
        foreach (var (key, label, fields) in Trackable)
        {
            var changed = new List<string>();
            foreach (var field in fields)
            {
                bool hit;
                if (field.Contains('.', StringComparison.Ordinal))
                {
                    hit = TextChanged(product, input, field[..2], field[3..]);
                }
                else if (field == "category_ids")
                {
                    hit = categories;
                }
                else if (MediaFields.Contains(field))
                {
                    hit = Uploaded(input, field);
                }
                else if (DetailFields.Contains(field))
                {
                    hit = variant is not null && DetailChanged(variant, input, field);
                }
                else
                {
                    hit = ModelChanged(product, input, field);
                }

                if (hit)
                {
                    changed.Add(field);
                }
            }

            if (changed.Count > 0)
            {
                groups.Add(new ChangedGroup(key, label, changed));
            }
        }

        return groups;
    }

    /// <summary>A sent, non-null text that differs from the stored one once both are trimmed.</summary>
    private static bool TextChanged(Product product, IValidationData input, string locale, string attribute)
    {
        if (input.Value(locale + "." + attribute) is not { } sent)
        {
            return false;
        }

        var translation = product.Translations.SingleOrDefault(t => t.Locale == locale);
        var stored = attribute == "name" ? translation?.Name : translation?.Desc;
        return (stored ?? "").Trim() != PhpInput.Text(sent).Trim();
    }

    /// <summary><c>$request-&gt;has($field) &amp;&amp; $product-&gt;$field != $request-&gt;input($field)</c> (PHP 8 loose comparison).</summary>
    private static bool ModelChanged(Product product, IValidationData input, string field)
    {
        if (!input.Has(field))
        {
            return false;
        }

        var sent = input.Value(field);
        return field switch
        {
            "is_active" => product.IsActive != PhpInput.Truthy(sent),

            // A string column against a validated string: null equals only "", else numerically or byte-equal.
            "code" => product.Code is null || sent is null
                ? !(ProviderListingHandlers.LooseNull(product.Code) && ProviderListingHandlers.LooseNull(sent))
                : !ClientAuthInput.LooseEquals(product.Code, PhpInput.Text(sent)),

            // percentage: products have no such column, so it is compared with null.
            _ => !ProviderListingHandlers.LooseNull(sent),
        };
    }

    /// <summary>A sent number that differs from the first variant's (null against a value counts; both null do not).</summary>
    private static bool DetailChanged(ProductVariant variant, IValidationData input, string field)
    {
        if (!input.Has(field))
        {
            return false;
        }

        decimal? stored = field switch
        {
            "price" => variant.Price,
            "offer_price" => variant.OfferPrice,
            "quantity" => variant.Quantity,
            _ => variant.LimitNum,
        };
        var sent = input.Value(field);
        if (stored is null || sent is null)
        {
            return (stored is null) != (sent is null);
        }

        return (double)stored.Value != PhpInput.Number(sent);
    }

    /// <summary>The sent <c>category_ids</c> (as integers, sorted) differ from the product's.</summary>
    private async Task<bool> CategoriesChangedAsync(Product product, IValidationData input, CancellationToken cancellationToken)
    {
        if (!input.Has("category_ids"))
        {
            return false;
        }

        var current = await db.ProductCategories.Where(pc => pc.ProductId == product.Id).Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return !current.Order().SequenceEqual(Elements(input.Value("category_ids")).Select(id => PhpInput.IntVal(id)).Order());
    }

    private static bool Uploaded(IValidationData input, string field) => field == "images"
        ? input.Value("images") is IDictionary images && images.Values.OfType<UploadedFileContent>().Any()
        : input.Value(field) is UploadedFileContent;

    /// <summary><c>categories()-&gt;sync($ids)</c> (the request's ids were checked by OwnProductRequest).</summary>
    private async Task SyncCategoriesAsync(long productId, List<object?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Select(id => PhpInput.IntVal(id)).Distinct().ToList();
        await db.ProductCategories.Where(pc => pc.ProductId == productId && !wanted.Contains(pc.CategoryId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var kept = await db.ProductCategories.Where(pc => pc.ProductId == productId).Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in wanted.Except(kept))
        {
            db.ProductCategories.Add(new ProductCategory { ProductId = productId, CategoryId = id });
        }
    }

    /// <summary>The first variant (by id) of the product's first listing: <c>providerProductDetails()-&gt;first()</c>.</summary>
    private Task<ProviderListingVariant?> FirstListedAsync(long productId, CancellationToken cancellationToken) =>
        db.ProviderListingVariants.Where(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProductId == productId))
            .OrderBy(v => v.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary><c>ProductObserver::saved</c>: a sent size guide replaces the old one; sent images are added.</summary>
    private void Upload(Product product, IValidationData input, long productId)
    {
        var folder = "products/" + productId.ToString(CultureInfo.InvariantCulture);
        if (input.Value("size_guide") is UploadedFileContent guide)
        {
            RemoveImages(product, product.Images.Where(i => i.Option == "size_guide").ToList());
            product.Images.Add(new ProductImage { ProductId = productId, Option = "size_guide", File = uploads.UploadImage(guide, folder) });
        }

        if (input.Value("images") is IDictionary images)
        {
            foreach (var file in images.Values.OfType<UploadedFileContent>())
            {
                product.Images.Add(new ProductImage { ProductId = productId, Option = "product", File = uploads.UploadImage(file, folder) });
            }
        }
    }

    private void RemoveImages(Product product, List<ProductImage> images)
    {
        foreach (var image in images)
        {
            product.Images.Remove(image);
            db.ProductImages.Remove(image);
            disk.Delete(ProviderListingHandlers.ImagePath(image.ProductId, null, image.File));
        }
    }

    private static void Numbers(IValidationData input, ProductVariant variant)
    {
        if (input.Has("price"))
        {
            variant.Price = Money(input.Value("price"));
        }

        if (input.Has("offer_price"))
        {
            variant.OfferPrice = input.Value("offer_price") is { } offer ? Money(offer) : null;
        }

        if (input.Has("quantity"))
        {
            variant.Quantity = Whole(input.Value("quantity"))!.Value;
        }

        if (input.Has("limit_num"))
        {
            variant.LimitNum = Whole(input.Value("limit_num"));
        }
    }

    private async Task<ProductPage> PageAsync(long id, CancellationToken cancellationToken)
    {
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var products = await ProductLoader.ProductsAsync(db, [id], cancellationToken).ConfigureAwait(false);
        return new ProductPage(data, [products[id]], 1, 1);
    }

    /// <summary>The values of a request array (an <see cref="IDictionary"/> view); a scalar is one value.</summary>
    private static IEnumerable<object?> Elements(object? value) => value switch
    {
        IDictionary map => map.Values.Cast<object?>(),
        null => [],
        _ => [value],
    };

    /// <summary>PHP truthiness of a request value: an array when it is not empty.</summary>
    private static bool Truthy(object? value) => value is IDictionary map ? map.Count > 0 : PhpInput.Truthy(value);

    private static string? Text(object? value) => value is null ? null : PhpInput.Text(value);

    private static decimal Money(object? value) => (decimal)PhpInput.Number(value);

    /// <summary>A numeric request value in an integer column (truncated, as S-034 stores quantities).</summary>
    private static int? Whole(object? value) => value is null ? null : (int)PhpInput.Number(value);
}
