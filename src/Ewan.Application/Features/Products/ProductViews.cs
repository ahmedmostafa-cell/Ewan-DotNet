using Ewan.Application.Features.Categories;
using Ewan.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>One locale's translated product fields.</summary>
public sealed record ProductText(string? Name, string? Desc);

/// <summary>A <c>product_media</c> row: <see cref="VariantId"/> is <c>product_details_id</c>.</summary>
public sealed record ProductImageView(long Id, long ProductId, long? VariantId, string Option, string File);

/// <summary>A live product variant (<c>product_details</c>) with its own images (<c>option = product_detail</c>) and its raw <c>features</c> JSON.</summary>
public sealed record VariantView(long Id, long? ColorId, long? SizeId, int Quantity, int? LimitNum, decimal Price, decimal? OfferPrice, IReadOnlyList<ProductImageView> Images, string? Features = null)
{
    /// <summary>
    /// <c>ProductDetail::getPercentageAttribute</c>: the offer price as a share of the price. Laravel divides by zero (500) for
    /// a zero price; it is 0 here.
    /// </summary>
    public double Percentage => Price == 0 ? 0 : (double)(OfferPrice > 0 ? OfferPrice.Value : 0) / (double)Price * 100;
}

/// <summary>
/// A live product with what the provider resources print: translations, variants and images in id order, its category
/// ids, its first pending revision (<c>getPendingChildId</c>) and the offer flag of the first provider listing variant
/// of the product (<c>$this-&gt;providerProductDetails-&gt;first()-&gt;is_offer</c>).
/// </summary>
public sealed record ProductView(
    long Id,
    long? RevisionOfProductId,
    string? Code,
    IReadOnlyDictionary<string, ProductText> Texts,
    IReadOnlyList<ProductImageView> Images,
    IReadOnlyList<VariantView> Variants,
    IReadOnlyList<long> CategoryIds,
    long? PendingChildId,
    bool? FirstListingOffer,
    ProductReview Review)
{
    public ProductText Text(string locale) => Texts.GetValueOrDefault(locale) ?? new ProductText(null, null);
}

/// <summary>
/// The verification columns (<c>verification_status</c>, <c>verification_date</c>, <c>verification_comment</c>) and, for a
/// revision, its live original (<c>$this-&gt;parent</c>; null when it is gone).
/// </summary>
public sealed record ProductReview(string Status, DateTime? ReviewedAt, string? Comment, ParentProductView? Parent);

/// <summary>The original of a revision as the V2 resources print it.</summary>
public sealed record ParentProductView(long Id, string? Code, string Status, IReadOnlyDictionary<string, ProductText> Texts)
{
    public ProductText Text(string locale) => Texts.GetValueOrDefault(locale) ?? new ProductText(null, null);
}

/// <summary>A <c>provider_product_details</c> row.</summary>
public sealed record ListingVariantView(long Id, long ProductVariantId, int Quantity, decimal Price, bool IsOffer, decimal? Percentage, int? LimitNum);

/// <summary>A <c>provider_products</c> row; <see cref="Product"/> is null when the product is gone (soft-deleted).</summary>
public sealed record ListingView(long Id, long ProductId, ProductView? Product, IReadOnlyList<ListingVariantView> Variants);

/// <summary>What the product resources need besides the products: categories, colours and sizes.</summary>
public sealed record CatalogData(CategoryCatalog Catalog, IReadOnlyDictionary<long, ColorDetail> Colors, IReadOnlyDictionary<long, SizeDetail> Sizes)
{
    public static async Task<CatalogData> LoadAsync(IAppDb db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var colors = await db.Colors.AsNoTracking().Include(c => c.Translations).ToListAsync(cancellationToken).ConfigureAwait(false);
        var sizes = await db.Sizes.AsNoTracking().Include(s => s.Translations).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CatalogData(
            catalog,
            colors.ToDictionary(c => c.Id, c => new ColorDetail(c.Id, c.Hex, c.ImageFile, c.Ordering, c.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal))),
            sizes.ToDictionary(s => s.Id, s => new SizeDetail(s.Id, s.Ordering,
                s.Translations.ToDictionary(t => t.Locale, t => new SizeText(t.Name, t.Tag, t.Desc), StringComparer.Ordinal), [])));
    }
}

public sealed record ProductPage(CatalogData Data, IReadOnlyList<ProductView> Items, long Total, int Page)
{
    /// <summary><c>paginate(20)</c>.</summary>
    public const int PerPage = 20;
}

public sealed record ListingPage(CatalogData Data, IReadOnlyList<ListingView> Items, long Total, int Page);

/// <summary>Loads <see cref="ProductView"/>s and <see cref="ListingView"/>s in a fixed number of queries.</summary>
public static class ProductLoader
{
    public static async Task<IReadOnlyDictionary<long, ProductView>> ProductsAsync(IAppDb db, IReadOnlyCollection<long> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<long, ProductView>();
        }

        var products = await db.Products.AsNoTracking()
            .Include(p => p.Translations).Include(p => p.Variants).Include(p => p.Images)
            .Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var links = await db.ProductCategories.AsNoTracking().Where(pc => ids.Contains(pc.ProductId))
            .Select(pc => new { pc.ProductId, pc.CategoryId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var pending = await db.Products.AsNoTracking()
            .Where(c => c.RevisionOfProductId != null && ids.Contains(c.RevisionOfProductId.Value) && c.VerificationStatus == "pending")
            .Select(c => new { Parent = c.RevisionOfProductId!.Value, c.Id }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var parentIds = products.Where(p => p.RevisionOfProductId is not null).Select(p => p.RevisionOfProductId!.Value).Distinct().ToList();
        List<Ewan.Domain.Model.Product> parents = parentIds.Count == 0
            ? []
            : await db.Products.AsNoTracking().Include(p => p.Translations).Where(p => parentIds.Contains(p.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var offers = await (from v in db.ProviderListingVariants
                            join l in db.ProviderListings on v.ProviderListingId equals l.Id
                            where ids.Contains(l.ProductId)
                            select new { l.ProductId, v.Id, v.IsOffer }).ToListAsync(cancellationToken).ConfigureAwait(false);

        return products.ToDictionary(p => p.Id, p =>
        {
            var images = p.Images.OrderBy(i => i.Id).Select(i => new ProductImageView(i.Id, i.ProductId, i.ProductVariantId, i.Option, i.File)).ToList();
            return new ProductView(
                p.Id,
                p.RevisionOfProductId,
                p.Code,
                p.Translations.ToDictionary(t => t.Locale, t => new ProductText(t.Name, t.Desc), StringComparer.Ordinal),
                images,
                p.Variants.OrderBy(v => v.Id).Select(v => new VariantView(v.Id, v.ColorId, v.SizeId, v.Quantity, v.LimitNum, v.Price, v.OfferPrice,
                    images.Where(i => i.VariantId == v.Id && i.Option == "product_detail").ToList(), v.Features)).ToList(),
                links.Where(l => l.ProductId == p.Id).Select(l => l.CategoryId).Order().ToList(),
                pending.Where(c => c.Parent == p.Id).Select(c => (long?)c.Id).Min(),
                offers.Where(o => o.ProductId == p.Id).OrderBy(o => o.Id).Select(o => (bool?)o.IsOffer).FirstOrDefault(),
                new ProductReview(p.VerificationStatus, p.ReviewedAt, p.RejectedReason, parents.Where(o => o.Id == p.RevisionOfProductId).Select(o => new ParentProductView(
                    o.Id, o.Code, o.VerificationStatus, o.Translations.ToDictionary(t => t.Locale, t => new ProductText(t.Name, t.Desc), StringComparer.Ordinal))).FirstOrDefault()));
        });
    }

    public static async Task<IReadOnlyList<ListingView>> ListingsAsync(IAppDb db, IReadOnlyList<long> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ids);
        var listings = await db.ProviderListings.AsNoTracking().Include(l => l.Variants).Where(l => ids.Contains(l.Id))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductsAsync(db, listings.Select(l => l.ProductId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        return ids.Select(id => listings.Single(l => l.Id == id)).Select(l => new ListingView(
            l.Id,
            l.ProductId,
            products.GetValueOrDefault(l.ProductId),
            l.Variants.OrderBy(v => v.Id).Select(v => new ListingVariantView(v.Id, v.ProductVariantId, v.Quantity, v.Price, v.IsOffer, v.Percentage, v.LimitNum)).ToList()))
            .ToList();
    }
}
