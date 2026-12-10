using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>A slider's per-locale name and image file.</summary>
public sealed record SliderText(string? Name, string? ImageFile);

/// <summary>A slider with its live category (null when gone) and the store of its live provider user.</summary>
public sealed record SliderView(long Id, IReadOnlyDictionary<string, SliderText> Texts, CategoryNode? Category, Provider? Store);

/// <summary>The client home page sections.</summary>
public sealed record ClientHomeView(
    CategoryCatalog Catalog,
    IReadOnlyList<SliderView> Sliders,
    SliderView? Second,
    SliderView? Third,
    IReadOnlyList<CategoryNode> SubCategories,
    ClientCatalog Products,
    IReadOnlyList<ClientListingView> MostOrders);

public sealed record ClientHome(CatalogViewer Viewer) : IRequest<ClientHomeView>;

/// <summary><c>providers</c>: every store, newest first, optionally in one city.</summary>
public sealed record ClientProviders(object? CityId) : IRequest<IReadOnlyList<Provider>>;

/// <summary>DetailedProviderResource on a user: their main categories, chosen sub-categories and owned products.</summary>
public sealed record ClientProviderDetailsView(User User, IReadOnlyList<CategoryNode> Mains, IReadOnlyList<CategoryNode> Subs, ClientCatalog Catalog,
    IReadOnlyList<ClientProductView> Products);

public sealed record ClientProviderDetails(string Id, CatalogViewer Viewer) : IRequest<ClientProviderDetailsView>;

/// <summary><c>categories/{id}</c>: the active children of the category.</summary>
public sealed record ClientSubCategories(string Id) : IRequest<CategorySelection>;

/// <summary>A category list; <see cref="Only"/> narrows each item's first level of sub-categories.</summary>
public sealed record ClientCategoryList(CategoryCatalog Catalog, IReadOnlyList<CategoryNode> Items, IReadOnlySet<long>? Only);

/// <summary><c>get_categories</c>: a provider's categories (<see cref="ProviderId"/> given), else the active middle levels.</summary>
public sealed record ClientMainCategories(object? ProviderId) : IRequest<ClientCategoryList>;

public sealed record NamedRow(long Id, IReadOnlyDictionary<string, string?> Names);

public sealed record ClientRateTitles : IRequest<IReadOnlyList<NamedRow>>;

public sealed record RejectReasonRow(long Id, string? Type, IReadOnlyDictionary<string, (string? Name, string? Desc)> Texts, DateTime CreatedAt);

public sealed record ClientRejectReasons(object? Type) : IRequest<IReadOnlyList<RejectReasonRow>>;

public sealed record PriceRange(decimal? Min, decimal? Max);

/// <summary>CategoryFilterResource's prices: the listing variants of the products in the category's leaves (or itself).</summary>
public sealed record ClientPriceRange(long CategoryId) : IRequest<PriceRange>;

public sealed record ClientProductFilters(string? Sorted, object? FromPrice, object? ToPrice, object? ProviderId, object? ColorIds, object? SizeIds, object? Features);

public sealed record ClientCategoryProducts(string CategoryId, ClientProductFilters Filters, CatalogViewer Viewer, int Page) : IRequest<ClientListingPage>;

/// <summary><c>products/{id}</c>: the listing (with reviews) and the six newest listings of its first category.</summary>
public sealed record ClientListingDetail(ClientCatalog Catalog, ClientListingView Listing, ClientCatalog RelatedCatalog, IReadOnlyList<ClientListingView> Related);

public sealed record ClientShowListing(string Id, CatalogViewer Viewer) : IRequest<ClientListingDetail>;

public sealed record ClientProductSearch(string? Name, CatalogViewer Viewer, int Page) : IRequest<ClientListingPage>;

public sealed record ProviderSearchPage(IReadOnlyList<ProviderStoreView> Items, long Total, int Page);

public sealed record ClientProviderSearch(string? Name, string? GuestToken, int Page) : IRequest<ProviderSearchPage>;

public sealed record ClientSearchHistory(string? GuestToken) : IRequest<SearchHistory>;

public sealed record ClearClientSearchHistory(string? GuestToken, object? SearchId) : IRequest<Unit>;

/// <summary><c>provider/{user}/category/{category}/products</c>: the user's own products in the category, newest first.</summary>
public sealed record ClientProviderCategoryProducts(string UserId, string CategoryId) : IRequest<ProductPage>;

/// <summary>
/// origin/release <c>Api/Client/Home/HomeController</c>, <c>Product/ProductController</c> and <c>Filter/FilterController</c>
/// (S-039): the public client catalogue.
/// </summary>
public sealed class ClientCatalogHandlers(IAppDb db) :
    IRequestHandler<ClientHome, ClientHomeView>,
    IRequestHandler<ClientProviders, IReadOnlyList<Provider>>,
    IRequestHandler<ClientProviderDetails, ClientProviderDetailsView>,
    IRequestHandler<ClientSubCategories, CategorySelection>,
    IRequestHandler<ClientMainCategories, ClientCategoryList>,
    IRequestHandler<ClientRateTitles, IReadOnlyList<NamedRow>>,
    IRequestHandler<ClientRejectReasons, IReadOnlyList<RejectReasonRow>>,
    IRequestHandler<ClientPriceRange, PriceRange>,
    IRequestHandler<ClientCategoryProducts, ClientListingPage>,
    IRequestHandler<ClientShowListing, ClientListingDetail>,
    IRequestHandler<ClientProductSearch, ClientListingPage>,
    IRequestHandler<ClientProviderSearch, ProviderSearchPage>,
    IRequestHandler<ClientSearchHistory, SearchHistory>,
    IRequestHandler<ClearClientSearchHistory, Unit>,
    IRequestHandler<ClientProviderCategoryProducts, ProductPage>
{
    public async ValueTask<ClientHomeView> Handle(ClientHome request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var sliders = await db.Sliders.AsNoTracking().Include(s => s.Translations).Where(s => s.IsActive).OrderBy(s => s.Ordering).ThenBy(s => s.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var userIds = sliders.Select(s => s.ProviderUserId).OfType<long>().Distinct().ToList();
        var stores = await db.Providers.AsNoTracking().Where(p => userIds.Contains(p.UserId) && db.Users.Any(u => u.Id == p.UserId)).OrderBy(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var views = sliders.Select(s => new SliderView(
            s.Id,
            s.Translations.ToDictionary(t => t.Locale, t => new SliderText(t.Title, t.ImageFile), StringComparer.Ordinal),
            s.CategoryId is { } category ? catalog.Find(category) : null,
            stores.FirstOrDefault(p => p.UserId == s.ProviderUserId))).ToList();

        // slider1..3 are the first three (by ordering); the list skips slider2 and slider3. Laravel compares with a missing
        // pick's null id (id != null, id not in (.., null)), which matches nothing: with fewer than three sliders the list is empty.
        var second = views.Skip(1).FirstOrDefault();
        var third = views.Skip(2).FirstOrDefault();
        var rest = views.Where((_, index) => index is 0 or > 2).Take(Convert.ToInt32(views.Count > 2) * views.Count).ToList();

        var subCategories = catalog.All.Where(c => c.IsActive && c.ParentId is null && catalog.CountOfChildren(c) > 0)
            .OrderBy(c => c.Ordering).ThenBy(c => c.Id).Take(5).ToList();
        var mostOrders = await db.ProviderListings.AsNoTracking().OnSale(db).Where(l => db.Products.Any(p => p.Id == l.ProductId))
            .OrderBy(l => EF.Functions.Random()).Select(l => l.Id).Take(5).ToListAsync(cancellationToken).ConfigureAwait(false);
        var (listings, products) = await ClientCatalogLoader.ListingsAsync(db, mostOrders, request.Viewer, false, cancellationToken).ConfigureAwait(false);
        return new ClientHomeView(catalog, rest, second, third, subCategories, products, listings);
    }

    public async ValueTask<IReadOnlyList<Provider>> Handle(ClientProviders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Q-02 (E6): a store awaiting approval, deactivated or banned is not listed.
        var query = db.Providers.AsNoTracking().Listed(db);
        if (PhpInput.Truthy(request.CityId))
        {
            var city = PhpInput.IntVal(request.CityId);
            query = query.Where(p => p.CityId == city);
        }

        return await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ClientProviderDetailsView> Handle(ClientProviderDetails request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = Number(request.Id);
        // Q-02 (E6): a store awaiting approval, deactivated or banned is not found.
        var user = await db.Users.AsNoTracking().Include(u => u.Provider).Where(AccountStanding.InGoodStanding).FirstOrDefaultAsync(u => u.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var productIds = await db.Products.AsNoTracking().Where(p => p.OwnerProviderUserId == user.Id).OrderBy(p => p.Id).Select(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var (products, catalog) = await ClientCatalogLoader.ProductsAsync(db, productIds, request.Viewer, cancellationToken).ConfigureAwait(false);
        var linked = (await db.ProviderCategories.AsNoTracking().Where(pc => pc.ProviderUserId == user.Id).Select(pc => pc.CategoryId)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Select(catalog.Data.Catalog.Find).OfType<CategoryNode>().OrderBy(n => n.Id).ToList();
        return new ClientProviderDetailsView(user, linked.Where(n => n.ParentId is null).ToList(), linked.Where(n => n.ParentId is not null).ToList(), catalog, products);
    }

    public async ValueTask<CategorySelection> Handle(ClientSubCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var parent = Number(request.Id);
        return new CategorySelection(catalog, catalog.All.Where(c => c.IsActive && c.ParentId == parent).OrderBy(c => c.Ordering).ThenBy(c => c.Id).ToList());
    }

    public async ValueTask<ClientCategoryList> Handle(ClientMainCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        if (request.ProviderId is null)
        {
            return new ClientCategoryList(catalog, catalog.All.Where(c => c.IsActive && c.ParentId is not null && catalog.CountOfChildren(c) > 0)
                .OrderBy(c => c.Ordering).ThenBy(c => c.Id).ToList(), null);
        }

        // Laravel reads ->id of User::find(provider_id) and fails (500) for an unknown user; it lists nothing here (decision 3).
        var id = Number(PhpInput.Text(request.ProviderId));
        var linked = (await db.ProviderCategories.AsNoTracking().Where(pc => pc.ProviderUserId == id && db.Users.Any(u => u.Id == pc.ProviderUserId))
            .Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(catalog.Find).OfType<CategoryNode>().ToList();
        var subs = linked.Where(n => n.ParentId is not null).Select(n => n.Id).ToHashSet();

        // Q-06 (QC F128): a main category the store has no sub-category in is left out (the app opened its first sub-category).
        return new ClientCategoryList(catalog, linked.Where(n => n.ParentId is null && catalog.Children(n).Any(c => subs.Contains(c.Id))).OrderBy(n => n.Id).ToList(), subs);
    }

    public async ValueTask<IReadOnlyList<NamedRow>> Handle(ClientRateTitles request, CancellationToken cancellationToken)
    {
        var titles = await db.RateTitles.AsNoTracking().Include(t => t.Translations).OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return titles.Select(t => new NamedRow(t.Id, t.Translations.ToDictionary(x => x.Locale, x => x.Name, StringComparer.Ordinal))).ToList();
    }

    public async ValueTask<IReadOnlyList<RejectReasonRow>> Handle(ClientRejectReasons request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.RejectReasons.AsNoTracking().Include(r => r.Translations).AsQueryable();
        if (PhpInput.Truthy(request.Type))
        {
            var type = PhpInput.Text(request.Type);
            query = query.Where(r => r.Type == type);
        }

        var reasons = await query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return reasons.Select(r => new RejectReasonRow(r.Id, r.Type, r.Translations.ToDictionary(t => t.Locale, t => (t.Name, t.Desc), StringComparer.Ordinal), r.CreatedAt))
            .ToList();
    }

    public async ValueTask<PriceRange> Handle(ClientPriceRange request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        // The endpoint found the category (findOrFail) before asking.
        var ids = InCategory(catalog, catalog.Find(request.CategoryId)!);
        var prices = db.ProviderListingVariants.AsNoTracking().OnSale(db)
            .Where(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId
                && db.Products.Any(p => p.Id == l.ProductId && db.ProductCategories.Any(pc => pc.ProductId == p.Id && ids.Contains(pc.CategoryId)))))
            .Select(v => (decimal?)v.Price);
        return new PriceRange(
            await prices.MinAsync(cancellationToken).ConfigureAwait(false),
            await prices.MaxAsync(cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<ClientListingPage> Handle(ClientCategoryProducts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var ids = InCategory(catalog, ProviderCatalogHandlers.Find(catalog, request.CategoryId));
        var f = request.Filters;

        var variants = db.ProviderListingVariants.AsNoTracking();
        if (PhpInput.Truthy(f.FromPrice))
        {
            var from = Price(f.FromPrice);
            variants = variants.Where(v => v.Price >= from);
        }

        if (PhpInput.Truthy(f.ToPrice))
        {
            var to = Price(f.ToPrice);
            variants = variants.Where(v => v.Price <= to);
        }

        if (PhpInput.Truthy(f.ProviderId))
        {
            var provider = PhpInput.IntVal(f.ProviderId);
            variants = variants.Where(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProviderUserId == provider));
        }

        var colors = PhpInput.Truthy(f.ColorIds) ? ProviderCatalogHandlers.Ids(f.ColorIds) : null;
        var sizes = PhpInput.Truthy(f.SizeIds) ? ProviderCatalogHandlers.Ids(f.SizeIds) : null;
        var wanted = PhpInput.Truthy(f.Features) ? WantedFeatures(f.Features) : null;
        if (colors is not null || sizes is not null || wanted is not null)
        {
            var productVariants = db.ProductVariants.AsNoTracking();
            if (colors is not null)
            {
                productVariants = productVariants.Where(pv => pv.ColorId != null && colors.Contains(pv.ColorId.Value));
            }

            if (sizes is not null)
            {
                productVariants = productVariants.Where(pv => pv.SizeId != null && sizes.Contains(pv.SizeId.Value));
            }

            if (wanted is { Count: > 0 })
            {
                var matching = await MatchingFeaturesAsync(wanted, cancellationToken).ConfigureAwait(false);
                productVariants = productVariants.Where(pv => matching.Contains(pv.Id));
            }

            variants = variants.Where(v => productVariants.Any(pv => pv.Id == v.ProductVariantId));
        }

        var listings = db.ProviderListings.AsNoTracking().OnSale(db)
            .Where(l => db.Products.Any(p => p.Id == l.ProductId && p.IsActive && p.VerificationStatus == "verified"
                && db.ProductCategories.Any(pc => pc.ProductId == p.Id && ids.Contains(pc.CategoryId))))
            .Where(l => variants.Any(v => v.ProviderListingId == l.Id));

        // Laravel joins every variant, groups by listing and orders by the column of the group's first row (S-039 decision 5).
        var all = db.ProviderListingVariants.AsNoTracking();
        var ordered = f.Sorted switch
        {
            "recommended" => listings.OrderBy(l => EF.Functions.Random()),
            "most_popular" => listings
                .Where(l => db.OrderItems.Any(o => all.Any(v => v.Id == o.ProviderListingVariantId && v.ProviderListingId == l.Id)))
                .OrderByDescending(l => db.OrderItems.Count(o => all.Any(v => v.Id == o.ProviderListingVariantId && v.ProviderListingId == l.Id)))
                .ThenByDescending(l => l.Id),
            "top_rate" => listings.OrderByDescending(l => all.Where(v => v.ProviderListingId == l.Id).OrderBy(v => v.Id).Select(v => v.RateAvg).FirstOrDefault()).ThenBy(l => l.Id),
            "price_low_to_high" => listings.OrderBy(l => all.Where(v => v.ProviderListingId == l.Id).OrderBy(v => v.Id).Select(v => v.PriceAfter).FirstOrDefault()).ThenBy(l => l.Id),
            "price_high_to_low" => listings.OrderByDescending(l => all.Where(v => v.ProviderListingId == l.Id).OrderBy(v => v.Id).Select(v => v.PriceAfter).FirstOrDefault()).ThenBy(l => l.Id),
            "new_arrival" => listings.OrderByDescending(l => all.Where(v => v.ProviderListingId == l.Id).OrderBy(v => v.Id).Select(v => v.CreatedAt).FirstOrDefault()).ThenBy(l => l.Id),
            _ => listings.OrderByDescending(l => all.Where(v => v.ProviderListingId == l.Id).OrderBy(v => v.Id).Select(v => v.Id).FirstOrDefault()),
        };
        return await PageAsync(ordered, request.Viewer, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ClientListingDetail> Handle(ClientShowListing request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = Number(request.Id);
        var listing = await db.ProviderListings.AsNoTracking().OnSale(db).FirstOrDefaultAsync(l => l.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var (main, catalog) = await ClientCatalogLoader.ListingsAsync(db, [listing.Id], request.Viewer, true, cancellationToken).ConfigureAwait(false);

        // The product's first live category; Laravel reads ->id of a null category (500) when there is none: no related listings here.
        var linked = await db.ProductCategories.AsNoTracking().Where(pc => pc.ProductId == listing.ProductId).Select(pc => pc.CategoryId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var category = linked.Order().Select(catalog.Data.Catalog.Find).OfType<CategoryNode>().Select(n => (long?)n.Id).FirstOrDefault() ?? -1;
        var related = await db.ProviderListings.AsNoTracking().OnSale(db)
            .Where(l => db.Products.Any(p => p.Id == l.ProductId && db.ProductCategories.Any(pc => pc.ProductId == p.Id && pc.CategoryId == category)))
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).Select(l => l.Id).Take(6).ToListAsync(cancellationToken).ConfigureAwait(false);
        var (others, othersCatalog) = await ClientCatalogLoader.ListingsAsync(db, related, request.Viewer, false, cancellationToken).ConfigureAwait(false);
        return new ClientListingDetail(catalog, main[0], othersCatalog, others);
    }

    public async ValueTask<ClientListingPage> Handle(ClientProductSearch request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var exists = await ExistsAsync(request.Name, request.Viewer.GuestToken, cancellationToken).ConfigureAwait(false);
        var pattern = "%" + request.Name + "%";

        // Laravel's orWhereTranslationLike('desc') escapes the active/verified conditions; they cover both here (S-039 decision 6).
        var listings = db.ProviderListings.AsNoTracking().OnSale(db)
            .Where(l => db.Products.Any(p => p.Id == l.ProductId && p.IsActive && p.VerificationStatus == "verified"
                && p.Translations.Any(t => EF.Functions.Like(t.Name!, pattern) || EF.Functions.Like(t.Desc!, pattern))))
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id);
        var page = await PageAsync(listings, request.Viewer, request.Page, cancellationToken).ConfigureAwait(false);
        await RememberAsync(request.Name, request.Viewer.GuestToken, exists, cancellationToken).ConfigureAwait(false);
        return page;
    }

    public async ValueTask<ProviderSearchPage> Handle(ClientProviderSearch request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var exists = await ExistsAsync(request.Name, request.GuestToken, cancellationToken).ConfigureAwait(false);
        var query = db.Providers.AsNoTracking().Listed(db);
        if (PhpInput.Truthy(request.Name))
        {
            var pattern = "%" + request.Name + "%";
            query = query.Where(p => EF.Functions.Like(p.StoreName!, pattern));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var providers = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip((request.Page - 1) * ClientListingPage.PerPage).Take(ClientListingPage.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        var countryIds = providers.Select(p => p.CountryId).OfType<long>().ToList();
        var cityIds = providers.Select(p => p.CityId).OfType<long>().ToList();
        var districtIds = providers.Select(p => p.DistrictId).OfType<long>().ToList();
        var countries = await db.Countries.AsNoTracking().Include(c => c.Translations).Where(c => countryIds.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var cities = await db.Cities.AsNoTracking().Include(c => c.Translations).Where(c => cityIds.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var districts = await db.Districts.AsNoTracking().Include(d => d.Translations).Where(d => districtIds.Contains(d.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = providers.Select(p => new ProviderStoreView(
            p,
            countries.Where(c => c.Id == p.CountryId).Select(CountryView.From).FirstOrDefault(),
            cities.Where(c => c.Id == p.CityId).Select(c => (IReadOnlyDictionary<string, string?>)c.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal)).FirstOrDefault(),
            districts.Where(d => d.Id == p.DistrictId).Select(d => (IReadOnlyDictionary<string, string?>)d.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal)).FirstOrDefault()))
            .ToList();
        await RememberAsync(request.Name, request.GuestToken, exists, cancellationToken).ConfigureAwait(false);
        return new ProviderSearchPage(items, total, request.Page);
    }

    public async ValueTask<SearchHistory> Handle(ClientSearchHistory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // where('guest_token', null) would list every token-less (provider) search; without a token there is none (decision 7).
        var token = request.GuestToken;
        var mine = await db.Searches.AsNoTracking().Where(s => token != null && s.GuestToken == token).OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.Name }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var popular = await db.Searches.AsNoTracking().GroupBy(s => s.Name)
            .Select(g => new { Name = g.Key, Count = g.Count(), First = g.Min(s => s.Id) })
            .OrderByDescending(g => g.Count).ThenBy(g => g.First).Take(5).Select(g => g.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new SearchHistory(mine.Select(s => (s.Id, s.Name)).ToList(), popular);
    }

    public async ValueTask<Unit> Handle(ClearClientSearchHistory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var token = request.GuestToken;
        var mine = db.Searches.Where(s => token != null && s.GuestToken == token);
        if (PhpInput.Truthy(request.SearchId))
        {
            var id = PhpInput.IntVal(request.SearchId);
            mine = mine.Where(s => s.Id == id);
        }

        await mine.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<ProductPage> Handle(ClientProviderCategoryProducts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = Number(request.UserId);
        // Q-06 (Q02-N2): a store not in good standing is not found, as on its details page.
        var user = await db.Users.AsNoTracking().Where(AccountStanding.InGoodStanding).Where(u => u.Id == userId).Select(u => (long?)u.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var category = ProviderCatalogHandlers.Find(data.Catalog, request.CategoryId);
        var ids = await db.Products.AsNoTracking()
            .Where(p => p.OwnerProviderUserId == user && db.ProductCategories.Any(pc => pc.ProductId == p.Id && pc.CategoryId == category.Id))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductLoader.ProductsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        return new ProductPage(data, ids.Select(id => products[id]).ToList(), ids.Count, 1);
    }

    private async Task<ClientListingPage> PageAsync(IQueryable<ProviderListing> query, CatalogViewer viewer, int page, CancellationToken cancellationToken)
    {
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.Select(l => l.Id).Skip((page - 1) * ClientListingPage.PerPage).Take(ClientListingPage.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var (items, catalog) = await ClientCatalogLoader.ListingsAsync(db, ids, viewer, false, cancellationToken).ConfigureAwait(false);
        return new ClientListingPage(catalog, items, total, page);
    }

    /// <summary><c>Search::where(['name' =&gt; $name, 'guest_token' =&gt; $token])-&gt;first()</c>, read before the search runs.</summary>
    private Task<bool> ExistsAsync(string? name, string? token, CancellationToken cancellationToken) =>
        db.Searches.AsNoTracking().AnyAsync(s => s.Name == name && s.GuestToken == token, cancellationToken);

    /// <summary>A 3–179 character search with a <c>guest_token</c> (set, even empty) is remembered once per token.</summary>
    private async Task RememberAsync(string? name, string? token, bool exists, CancellationToken cancellationToken)
    {
        var length = (name ?? "").EnumerateRunes().Count();
        if (length >= 3 && length < 180 && token is not null && !exists)
        {
            db.Searches.Add(new Search { GuestToken = token, Name = name! });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The product variants whose <c>features</c> hold every wanted <c>{feature_id, value_id}</c> pair. Laravel's
    /// <c>whereJsonContains</c> compares them as strings, so numbers stored as numbers never matched (S-039 decision 4).
    /// </summary>
    private async Task<List<long>> MatchingFeaturesAsync(List<(string? FeatureId, string? ValueId)> wanted, CancellationToken cancellationToken)
    {
        var stored = await db.ProductVariants.AsNoTracking().Where(v => v.Features != null).Select(v => new { v.Id, v.Features })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return stored.Where(v =>
        {
            var entries = ClientCatalogLoader.FeatureEntries(v.Features);
            return wanted.All(w => entries.Any(e => ClientCatalogLoader.SameId(e.FeatureId, w.FeatureId) && ClientCatalogLoader.SameId(e.ValueId, w.ValueId)));
        }).Select(v => v.Id).ToList();
    }

    /// <summary>Each <c>features</c> entry as <c>(feature_id, value_id)</c>; a missing key (or a non-array entry) is null.</summary>
    private static List<(string? FeatureId, string? ValueId)> WantedFeatures(object? value) =>
        ProviderCatalogHandlers.Elements(value).Select(e => e is System.Collections.IDictionary entry
            ? (Text(entry, "feature_id"), Text(entry, "value_id"))
            : ((string?)null, (string?)null)).ToList();

    private static string? Text(System.Collections.IDictionary entry, string key) => entry.Contains(key) && entry[key] is { } v ? PhpInput.Text(v) : null;

    /// <summary>The leaf descendants of the category, or the category itself when it has none.</summary>
    private static List<long> InCategory(CategoryCatalog catalog, CategoryNode category)
    {
        var leaves = catalog.LastLevel(category);
        return leaves.Count > 0 ? leaves.Select(l => l.Id).ToList() : [category.Id];
    }

    /// <summary>A price filter as MySQL compares a string with a decimal column (a non-number is its leading integer).</summary>
    private static decimal Price(object? value)
    {
        var text = PhpInput.Text(value);
        return PhpInput.IsNumeric(text) ? (decimal)PhpInput.Number(text) : PhpInput.IntVal(text);
    }

    /// <summary>A route id as MySQL compares it with a bigint column (non-numbers match nothing).</summary>
    private static long Number(string? text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : -1;
}
