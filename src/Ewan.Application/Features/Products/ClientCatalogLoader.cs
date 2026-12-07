using System.Globalization;
using System.Text.Json;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>
/// Who is browsing: the token's user (<c>auth('api')</c>) or else the request's <c>guest_token</c>. Laravel's
/// <c>$request-&gt;guest_token != null</c> treats an empty token as absent; so does <see cref="Token"/>.
/// </summary>
public sealed record CatalogViewer(long? UserId, string? GuestToken)
{
    public string? Token => string.IsNullOrEmpty(GuestToken) ? null : GuestToken;
}

/// <summary>A <c>provider_product_rates</c> row as ProviderProductRateResource prints it (the reviewer is null when gone).</summary>
public sealed record ReviewView(long Id, User? User, long? RateTitleId, IReadOnlyDictionary<string, string?>? RateTitle, decimal Rate, string? Review, int? Emoji,
    IReadOnlyList<RatingImage> Images, DateTime CreatedAt);

/// <summary>
/// A <c>provider_product_details</c> row with what the client resources read around it: its live product variant
/// (<c>productDetail</c>; null when gone), whether the viewer favourited it, and its reviews (count and latest five).
/// </summary>
public sealed record ClientVariantView(long Id, int Quantity, decimal Price, bool IsOffer, decimal? Percentage, decimal? PriceAfter, decimal RateAvg, bool IsFav,
    VariantView? Variant, int ReviewCount, IReadOnlyList<ReviewView> Reviews);

/// <summary>A listing (<c>provider_products</c>); <see cref="Product"/> is null when the product is gone.</summary>
public sealed record ClientListingView(long Id, long ProviderUserId, DateTime CreatedAt, ProductView? Product, IReadOnlyList<ClientVariantView> Variants);

/// <summary>A product with every listing variant that sells it (<c>Product::providerProductDetails</c>).</summary>
public sealed record ClientProductView(ProductView Product, long OwnerUserId, IReadOnlyList<ClientVariantView> Variants);

/// <summary>The provider user (SimpleProviderResource) and their store (SimpleStoreResource); either is null when missing.</summary>
public sealed record SellerView(User? User, Provider? Store);

/// <summary>Feature and feature-value names by id, for FeatureResource.</summary>
public sealed record FeatureNames(
    IReadOnlyDictionary<long, IReadOnlyDictionary<string, string?>> Features,
    IReadOnlyDictionary<long, IReadOnlyDictionary<string, string?>> Values);

/// <summary>What the client product resources need besides the listings themselves.</summary>
public sealed record ClientCatalog(CatalogData Data, FeatureNames Names, IReadOnlyDictionary<long, SellerView> Sellers)
{
    /// <summary>A loaded seller (every listing's and owner's id is loaded; a missing user or store reads null).</summary>
    public SellerView Seller(long userId) => Sellers[userId];
}

public sealed record ClientListingPage(ClientCatalog Catalog, IReadOnlyList<ClientListingView> Items, long Total, int Page)
{
    /// <summary><c>paginate(16)</c>.</summary>
    public const int PerPage = 16;
}

/// <summary>Loads the client catalogue views in a fixed number of queries.</summary>
public static class ClientCatalogLoader
{
    public static async Task<(IReadOnlyList<ClientListingView> Listings, ClientCatalog Catalog)> ListingsAsync(
        IAppDb db, IReadOnlyList<long> ids, CatalogViewer viewer, bool reviews, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var listings = await db.ProviderListings.AsNoTracking().Include(l => l.Variants).Where(l => ids.Contains(l.Id))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductLoader.ProductsAsync(db, listings.Select(l => l.ProductId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var rows = listings.SelectMany(l => l.Variants).ToList();
        var extras = await ExtrasAsync(db, rows.Select(v => v.Id).ToList(), viewer, reviews, cancellationToken).ConfigureAwait(false);
        var catalog = await CatalogAsync(db, listings.Select(l => l.ProviderUserId), cancellationToken).ConfigureAwait(false);
        return (ids.Select(id => listings.Single(l => l.Id == id)).Select(l =>
        {
            var product = products.GetValueOrDefault(l.ProductId);
            return new ClientListingView(l.Id, l.ProviderUserId, l.CreatedAt, product,
                l.Variants.OrderBy(v => v.Id).Select(v => Variant(v, product, extras)).ToList());
        }).ToList(), catalog);
    }

    /// <summary>Products with all their listing variants (reviews included), for the product branch of ProductResource.</summary>
    public static async Task<(IReadOnlyList<ClientProductView> Products, ClientCatalog Catalog)> ProductsAsync(
        IAppDb db, IReadOnlyList<long> ids, CatalogViewer viewer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var products = await ProductLoader.ProductsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        var owners = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.OwnerProviderUserId })
            .ToDictionaryAsync(p => p.Id, p => p.OwnerProviderUserId, cancellationToken).ConfigureAwait(false);
        var rows = await (from v in db.ProviderListingVariants.AsNoTracking()
                          join l in db.ProviderListings on v.ProviderListingId equals l.Id
                          where ids.Contains(l.ProductId)
                          select new { l.ProductId, Variant = v }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var extras = await ExtrasAsync(db, rows.Select(r => r.Variant.Id).ToList(), viewer, true, cancellationToken).ConfigureAwait(false);
        var catalog = await CatalogAsync(db, owners.Values.OfType<long>(), cancellationToken).ConfigureAwait(false);
        return (ids.Select(id => products[id]).Select(p => new ClientProductView(p, owners[p.Id].GetValueOrDefault(),
            rows.Where(r => r.ProductId == p.Id).Select(r => r.Variant).OrderBy(v => v.Id).Select(v => Variant(v, p, extras)).ToList())).ToList(), catalog);
    }

    public static async Task<ClientCatalog> CatalogAsync(IAppDb db, IEnumerable<long> sellerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var features = await db.Features.AsNoTracking().Include(f => f.Translations).ToListAsync(cancellationToken).ConfigureAwait(false);
        var values = await db.FeatureValues.AsNoTracking().Include(v => v.Translations).ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = sellerIds.Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var stores = await db.Providers.AsNoTracking().Where(p => ids.Contains(p.UserId)).OrderBy(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ClientCatalog(
            data,
            new FeatureNames(
                features.ToDictionary(f => f.Id, f => (IReadOnlyDictionary<string, string?>)f.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal)),
                values.ToDictionary(v => v.Id, v => (IReadOnlyDictionary<string, string?>)v.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal))),
            ids.ToDictionary(id => id, id => new SellerView(users.FirstOrDefault(u => u.Id == id), stores.FirstOrDefault(p => p.UserId == id))));
    }

    /// <summary>
    /// The <c>{feature_id, value_id}</c> entries of a variant's <c>features</c> JSON (anything else in it is skipped); an
    /// absent or unreadable column has none.
    /// </summary>
    public static IReadOnlyList<(string? FeatureId, string? ValueId)> FeatureEntries(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var entries = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : [];
            return entries.Where(e => e.ValueKind == JsonValueKind.Object).Select(e => (Key(e, "feature_id"), Key(e, "value_id"))).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? Key(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Number or JsonValueKind.String
            ? value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.GetString()
            : null;

    private sealed record Extras(IReadOnlySet<long> Favourites, IReadOnlyDictionary<long, int> Counts, ILookup<long, ReviewView> Latest);

    private static ClientVariantView Variant(ProviderListingVariant v, ProductView? product, Extras extras) => new(
        v.Id, v.Quantity, v.Price, v.IsOffer, v.Percentage, v.PriceAfter, v.RateAvg, extras.Favourites.Contains(v.Id),
        product?.Variants.FirstOrDefault(pv => pv.Id == v.ProductVariantId),
        extras.Counts.GetValueOrDefault(v.Id), extras.Latest[v.Id].ToList());

    private static async Task<Extras> ExtrasAsync(IAppDb db, List<long> variantIds, CatalogViewer viewer, bool reviews, CancellationToken cancellationToken)
    {
        var favourites = db.Favourites.AsNoTracking().Where(f => variantIds.Contains(f.ProviderListingVariantId));
        var token = viewer.Token;
        favourites = viewer.UserId is { } userId
            ? favourites.Where(f => f.UserId == userId && f.GuestToken == null)
            : favourites.Where(f => token != null && f.GuestToken == token && f.UserId == null);
        var favs = (await favourites.Select(f => f.ProviderListingVariantId).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();

        List<Rating> ratings = reviews
            ? await db.Ratings.AsNoTracking().Include(r => r.Images).Where(r => variantIds.Contains(r.ProviderListingVariantId))
                .ToListAsync(cancellationToken).ConfigureAwait(false)
            : [];

        // rates()->take(5)->latest(): the five newest of each variant.
        var latest = ratings.GroupBy(r => r.ProviderListingVariantId)
            .SelectMany(g => g.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Take(5)).ToList();
        var userIds = latest.Select(r => r.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var titleIds = latest.Select(r => r.RateTitleId).OfType<long>().Distinct().ToList();
        var titles = await db.RateTitles.AsNoTracking().Include(t => t.Translations).Where(t => titleIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, cancellationToken).ConfigureAwait(false);
        return new Extras(
            favs,
            ratings.GroupBy(r => r.ProviderListingVariantId).ToDictionary(g => g.Key, g => g.Count()),
            latest.ToLookup(r => r.ProviderListingVariantId, r => new ReviewView(
                r.Id,
                users.FirstOrDefault(u => u.Id == r.UserId),
                r.RateTitleId,
                titles.Where(t => t.Key == r.RateTitleId).Select(t => (IReadOnlyDictionary<string, string?>)t.Value.Translations
                    .ToDictionary(x => x.Locale, x => x.Name, StringComparer.Ordinal)).FirstOrDefault(),
                r.Rate,
                r.Review,
                r.Emoji,
                r.Images.OrderBy(i => i.Id).ToList(),
                r.CreatedAt)));
    }

    /// <summary>Loose PHP equality of a feature filter id with a stored one (<c>"1"</c> and <c>1</c> match).</summary>
    internal static bool SameId(string? stored, string? wanted) => Normal(stored) == Normal(wanted);

    private static string? Normal(string? id) =>
        decimal.TryParse(id, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number.ToString(CultureInfo.InvariantCulture) : id;
}
