using System.Collections;
using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary><c>products</c> index: the catalogue products the provider sells (<c>category_id</c> narrows them).</summary>
public sealed record ProviderProductPage(long UserId, object? CategoryId, int Page) : IRequest<ProductPage>;

/// <summary>
/// <c>products/{id}</c>: the provider's own listing of product <see cref="Id"/>. Laravel read the id as any store's listing
/// id, but the portal links the page with a product id (Q-02, QC F214).
/// </summary>
public sealed record FindListing(string Id, long UserId) : IRequest<ListingView>;

/// <summary>Store (<see cref="Id"/> null) or update a listing; null when the save fails (Laravel's caught 422).</summary>
public sealed record SaveListing(string? Id, long UserId, IValidationData Input, string Locale) : IRequest<ListingView?>;

/// <summary><c>products/{id}</c> delete; null when the listing cannot be deleted (Laravel's caught 422).</summary>
public sealed record DeleteListing(string Id, long UserId, object? CategoryId, int Page) : IRequest<ListingPage?>;

/// <summary><c>product_detail/{id}</c> delete; null when the variant cannot be deleted (Laravel's caught 422).</summary>
public sealed record DeleteListingVariant(string Id, long UserId, object? CategoryId, int Page) : IRequest<ListingPage?>;

/// <summary>
/// <c>products/images/{image}</c>: an image of one of the provider's own products; false when it is the product's last
/// <c>product</c> image, which is kept (G-01, ticket A2).
/// </summary>
public sealed record DeleteProductImage(string Id, long UserId) : IRequest<bool>;

/// <summary>
/// origin/release <c>Api/Provider/Product/ProductController</c> (S-034): the provider's listings of catalogue products —
/// a listing (<c>provider_products</c>) and its priced variants (<c>provider_product_details</c>).
/// </summary>
public sealed class ProviderListingHandlers(IAppDb db, IPublicDisk disk) :
    IRequestHandler<ProviderProductPage, ProductPage>,
    IRequestHandler<FindListing, ListingView>,
    IRequestHandler<SaveListing, ListingView?>,
    IRequestHandler<DeleteListing, ListingPage?>,
    IRequestHandler<DeleteListingVariant, ListingPage?>,
    IRequestHandler<DeleteProductImage, bool>
{
    public const int PerPage = 20;

    /// <summary><c>ProductRequest</c>: product and variant fields are required on store, optional on update.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update, object? productId)
    {
        var status = update ? "nullable" : "required";
        return
        [
            new("is_active", "nullable|in:0,1"),
            new("ordering", "nullable|numeric"),
            new("product_id", status + "|exists:products,id"),
            new("product_details.*", "nullable|array|min:1"),
            new("product_details.*.provider_product_detail_id", "nullable|exists:provider_product_details,id"),
            new("product_details.*.product_detail_id", "nullable|exists:product_details,id,product_id," + PhpInput.Text(productId)),
            new("product_details.*.quantity", status + "|numeric|min:1"),
            new("product_details.*.price", status + "|numeric|min:1"),
            new("product_details.*.is_offer", status + "|in:0,1"),
            new("product_details.*.percentage", "nullable|numeric|min:1"),
        ];
    }

    public async ValueTask<ProductPage> Handle(ProviderProductPage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var query = db.Products.AsNoTracking().Where(p => db.ProviderListings.Any(l => l.ProductId == p.Id && l.ProviderUserId == request.UserId));
        if (PhpInput.Truthy(request.CategoryId))
        {
            var category = PhpInput.IntVal(request.CategoryId);
            query = query.Where(p => db.ProductCategories.Any(pc => pc.ProductId == p.Id && pc.CategoryId == category));
        }

        query = query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.Select(p => p.Id).Skip((request.Page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductLoader.ProductsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        return new ProductPage(data, ids.Select(id => products[id]).ToList(), total, request.Page);
    }

    public async ValueTask<ListingView> Handle(FindListing request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var productId = RouteId(request.Id);
        var userId = request.UserId;
        var id = await db.ProviderListings.Where(l => l.ProductId == productId && l.ProviderUserId == userId).OrderBy(l => l.Id).Select(l => (long?)l.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return (await ProductLoader.ListingsAsync(db, [id], cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<ListingView?> Handle(SaveListing request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var update = request.Id is not null;
        await LaravelValidator.ValidateAsync(input, Rules(update, input.Value("product_id")), request.Locale, cancellationToken,
            exists: (attribute, value, parameters, ct) => Exists(attribute, value, parameters, ct)).ConfigureAwait(false);

        ProviderListing listing;
        if (update)
        {
            var id = RouteId(request.Id);
            listing = await db.ProviderListings.Include(l => l.Variants).SingleOrDefaultAsync(l => l.Id == id && l.ProviderUserId == request.UserId, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
            if (!LooseNull(input.Value("is_active")))
            {
                listing.IsActive = PhpInput.Truthy(input.Value("is_active"));
            }

            if (!LooseNull(input.Value("ordering")))
            {
                listing.Ordering = Ordering(input.Value("ordering")!);
            }
        }
        else
        {
            var productId = PhpInput.IntVal(input.Value("product_id"));
            listing = await db.ProviderListings.Include(l => l.Variants).SingleOrDefaultAsync(l => l.ProviderUserId == request.UserId && l.ProductId == productId, cancellationToken).ConfigureAwait(false)
                ?? db.ProviderListings.Add(new ProviderListing { ProviderUserId = request.UserId, ProductId = productId }).Entity;

            // 'is_active' => $request->is_active: a NOT NULL column, so a store without it fails (Laravel's caught 422).
            if (input.Value("is_active") is not { } active)
            {
                return null;
            }

            listing.IsActive = PhpInput.Truthy(active);
            listing.Ordering = input.Value("ordering") is { } ordering ? Ordering(ordering) : null;
        }

        var details = input.Value("product_details");
        // Store: if ($request->product_details); update: if ($request->product_details != null).
        if (!LooseNull(details))
        {
            foreach (var path in input.Expand("product_details.*"))
            {
                if (!Apply(listing, input, path, update))
                {
                    return null;
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            return null;
        }

        return (await ProductLoader.ListingsAsync(db, [listing.Id], cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<ListingPage?> Handle(DeleteListing request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = RouteId(request.Id);
        var listing = await db.ProviderListings.Include(l => l.Variants).SingleOrDefaultAsync(l => l.Id == id && l.ProviderUserId == request.UserId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return await RemoveAsync(listing, listing.Variants.ToList(), true, request.UserId, request.CategoryId, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ListingPage?> Handle(DeleteListingVariant request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = RouteId(request.Id);
        var listing = await db.ProviderListings.Include(l => l.Variants)
            .SingleOrDefaultAsync(l => l.ProviderUserId == request.UserId && l.Variants.Any(v => v.Id == id), cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();

        // The last variant takes its listing with it.
        var whole = listing.Variants.Count <= 1;
        return await RemoveAsync(listing, whole ? listing.Variants.ToList() : [listing.Variants.Single(v => v.Id == id)], whole, request.UserId, request.CategoryId, request.Page, cancellationToken)
            .ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(DeleteProductImage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = RouteId(request.Id);

        // Laravel deletes any image of any product; only the images of the provider's own products here (S-034 decision 4).
        var image = await db.ProductImages.SingleOrDefaultAsync(i => i.Id == id && db.Products.Any(p => p.Id == i.ProductId && p.OwnerProviderUserId == request.UserId), cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelNotFoundException();

        // G-01 (A2): a product keeps at least one photo; size guides and the other photos go without review.
        if (await LastPhotoAsync(image, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var removed = new List<ProductImage> { image };

        // G-01 (A1): the pending revision's copy goes too, else approving the revision would bring the photo back.
        var copy = await db.ProductImages.Where(i => i.Option == image.Option && i.File == image.File
                && db.Products.Any(p => p.Id == i.ProductId && p.RevisionOfProductId == image.ProductId && p.VerificationStatus == "pending"))
            .OrderBy(i => i.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (copy is not null && !await LastPhotoAsync(copy, cancellationToken).ConfigureAwait(false))
        {
            removed.Add(copy);
        }

        db.ProductImages.RemoveRange(removed);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var gone in removed)
        {
            disk.Delete(ImagePath(gone.ProductId, gone.Option == "product" ? null : gone.ProductVariantId, gone.File));
        }

        return true;
    }

    /// <summary>Whether <paramref name="image"/> is its product's only <c>product</c> image.</summary>
    private async Task<bool> LastPhotoAsync(ProductImage image, CancellationToken cancellationToken) =>
        image.Option == "product"
        && !await db.ProductImages.AnyAsync(i => i.ProductId == image.ProductId && i.Option == "product" && i.Id != image.Id, cancellationToken).ConfigureAwait(false);

    /// <summary><c>product_media</c> storage path: product images under the product, variant images under the variant.</summary>
    public static string ImagePath(long productId, long? variantId, string file) =>
        "images/products/" + productId.ToString(CultureInfo.InvariantCulture) + "/" + (variantId is { } variant ? variant.ToString(CultureInfo.InvariantCulture) + "/" : "") + file;

    /// <summary>
    /// Deletes the variants (and their cart lines and favourites, as Laravel's cascades do) and, when <paramref name="whole"/>,
    /// the listing; then lists the provider's listings like Laravel. A variant that was ordered or rated is history and is
    /// never deleted (R-01 §2): the delete fails with Laravel's caught 422 (S-034 decision 3).
    /// </summary>
    private async Task<ListingPage?> RemoveAsync(ProviderListing listing, List<ProviderListingVariant> variants, bool whole, long userId, object? categoryId, int page, CancellationToken cancellationToken)
    {
        var ids = variants.Select(v => v.Id).ToList();
        if (await db.OrderItems.AnyAsync(i => ids.Contains(i.ProviderListingVariantId), cancellationToken).ConfigureAwait(false)
            || await db.Ratings.AnyAsync(r => ids.Contains(r.ProviderListingVariantId), cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        await db.CartItems.Where(i => ids.Contains(i.ProviderListingVariantId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Favourites.Where(f => ids.Contains(f.ProviderListingVariantId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        db.ProviderListingVariants.RemoveRange(variants);
        if (whole)
        {
            db.ProviderListings.Remove(listing);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ListingsPageAsync(userId, categoryId, page, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The list a delete answers with: the provider's listings in <c>category_id</c>, else in the first category holding
    /// one of the provider's products, newest first.
    /// </summary>
    private async Task<ListingPage> ListingsPageAsync(long userId, object? categoryId, int page, CancellationToken cancellationToken)
    {
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        long? category = LooseNull(categoryId) ? null : PhpInput.IntVal(categoryId);
        if (category is null)
        {
            var held = await db.ProductCategories.AsNoTracking()
                .Where(pc => db.Products.Any(p => p.Id == pc.ProductId && db.ProviderListings.Any(l => l.ProductId == p.Id && l.ProviderUserId == userId)))
                .Select(pc => pc.CategoryId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
            category = held.Where(c => data.Catalog.Find(c) is not null).Order().Select(c => (long?)c).FirstOrDefault();
        }

        var query = db.ProviderListings.AsNoTracking().Where(l => l.ProviderUserId == userId);
        if (category is { } inCategory)
        {
            query = query.Where(l => db.Products.Any(p => p.Id == l.ProductId && db.ProductCategories.Any(pc => pc.ProductId == p.Id && pc.CategoryId == inCategory)));
        }

        query = query.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.Select(l => l.Id).Skip((page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ListingPage(data, await ProductLoader.ListingsAsync(db, ids, cancellationToken).ConfigureAwait(false), total, page);
    }

    /// <summary>
    /// One <c>product_details</c> entry: <c>updateOrCreate</c> keyed by the variant (store) or by the listing variant id and the
    /// variant (update). False when Laravel's insert/update would throw: a missing or null <c>is_offer</c>, quantity or price,
    /// an offer without <c>percentage</c>, or no <c>product_detail_id</c> — every listing variant sells a
    /// product variant in the new schema (S-034 decision 1).
    /// </summary>
    private static bool Apply(ProviderListing listing, IValidationData input, string path, bool update)
    {
        // Validated in:0,1 when given; a null is_offer or quantity is written into a NOT NULL column.
        if (!input.Has(path + ".price") || input.Value(path + ".is_offer") is not { } isOffer || input.Value(path + ".quantity") is null)
        {
            return false;
        }

        var offer = PhpInput.Number(isOffer) == 1;
        if (offer && !input.Has(path + ".percentage"))
        {
            return false;
        }

        if (input.Value(path + ".product_detail_id") is not { } variantValue || input.Value(path + ".price") is null)
        {
            return false;
        }

        var variantId = PhpInput.IntVal(variantValue);
        var price = (decimal)PhpInput.Number(input.Value(path + ".price"));
        var percentage = input.Value(path + ".percentage") is { } given ? (decimal?)PhpInput.Number(given) : null;
        var listed = update
            ? (input.Value(path + ".provider_product_detail_id") is { } listedId
                ? listing.Variants.SingleOrDefault(v => v.Id == PhpInput.IntVal(listedId) && v.ProductVariantId == variantId)
                : null)
            : listing.Variants.SingleOrDefault(v => v.ProductVariantId == variantId);
        if (listed is null)
        {
            listed = new ProviderListingVariant { ProductVariantId = variantId };
            listing.Variants.Add(listed);
        }

        listed.Quantity = (int)PhpInput.Number(input.Value(path + ".quantity"));
        listed.Price = price;
        listed.PriceAfter = offer ? price - (price * (percentage ?? 0) / 100) : price;
        listed.IsOffer = PhpInput.Truthy(isOffer);
        listed.Percentage = percentage;
        return true;
    }

    private Task<bool> Exists(string attribute, object? value, IReadOnlyList<string> parameters, CancellationToken cancellationToken)
    {
        var id = ClientAuthInput.CountryId(value);
        if (attribute == "product_id")
        {
            return db.Products.IgnoreQueryFilters().AnyAsync(p => p.Id == id, cancellationToken);
        }

        if (attribute.EndsWith(".provider_product_detail_id", StringComparison.Ordinal))
        {
            return db.ProviderListingVariants.AnyAsync(v => v.Id == id, cancellationToken);
        }

        // exists:product_details,id,product_id,<request product_id>: '' (no product_id) matches no row.
        var product = long.TryParse(parameters[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var productId) ? productId : (long?)null;
        return db.ProductVariants.IgnoreQueryFilters().AnyAsync(v => v.Id == id && v.ProductId == product, cancellationToken);
    }

    /// <summary>PHP <c>$value == null</c>: null, false, 0, "" and an empty array.</summary>
    internal static bool LooseNull(object? value)
    {
        if (value is null or false)
        {
            return true;
        }

        if (value is string text)
        {
            return text.Length == 0;
        }

        if (value is long whole)
        {
            return whole == 0;
        }

        if (value is double number)
        {
            return number == 0;
        }

        return value is ICollection collection && collection.Count == 0;
    }

    /// <summary>A numeric <c>ordering</c> stored in an integer column (MySQL rounds a fraction).</summary>
    private static int Ordering(object value) => (int)Math.Round(PhpInput.Number(value), MidpointRounding.AwayFromZero);

    internal static long RouteId(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : -1;
}
