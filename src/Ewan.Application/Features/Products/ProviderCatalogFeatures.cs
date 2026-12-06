using System.Collections;
using System.Globalization;
using System.Text.Json;
using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Products;

/// <summary>
/// <c>category/{category_id}/products</c>: <see cref="FilterCategoryId"/> is the <c>category_id</c> query value; the
/// colour, size and feature filters are the raw inputs (an array as an <see cref="IDictionary"/> view, or a JSON string).
/// </summary>
public sealed record CategoryProductsQuery(string CategoryId, object? FilterCategoryId, string? Sorted, object? ColorIds, object? SizeIds, object? Features, int Page)
    : IRequest<ProductPage>;

public sealed record ProviderProductSearch(long UserId, string? Name, object? CategoryId, int Page) : IRequest<ProductPage>;

public sealed record SearchHistory(IReadOnlyList<(long Id, string Name)> Mine, IReadOnlyList<string> Popular);

public sealed record SearchHistoryQuery(long UserId) : IRequest<SearchHistory>;

public sealed record ClearSearchHistory(long UserId, object? SearchId) : IRequest<Unit>;

/// <summary><c>product_categories</c>: the categories of the products the provider sells.</summary>
public sealed record ProviderProductCategories(long UserId) : IRequest<CategorySelection>;

/// <summary>
/// origin/release <c>Api/Provider/Help/ProductController</c> and <c>Api/Provider/Category/CategoryController@index</c>
/// (S-034): the catalogue a provider picks products from, product search and the search history.
/// </summary>
public sealed class ProviderCatalogHandlers(IAppDb db) :
    IRequestHandler<CategoryProductsQuery, ProductPage>,
    IRequestHandler<ProviderProductSearch, ProductPage>,
    IRequestHandler<SearchHistoryQuery, SearchHistory>,
    IRequestHandler<ClearSearchHistory, Unit>,
    IRequestHandler<ProviderProductCategories, CategorySelection>
{
    public async ValueTask<ProductPage> Handle(CategoryProductsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var category = Find(data.Catalog, request.CategoryId);
        if (PhpInput.Truthy(request.FilterCategoryId))
        {
            category = Find(data.Catalog, PhpInput.Text(request.FilterCategoryId));
        }

        var ids = InCategory(data.Catalog, category);
        var root = data.Catalog.Root(category);
        var query = db.Products.AsNoTracking().Where(p => db.ProductCategories.Any(pc => pc.ProductId == p.Id && ids.Contains(pc.CategoryId)));
        if (root.HaveColor && root.HaveSize)
        {
            // Laravel joins on the malformed column ': products.id' here and always answers 500; this is the intent
            // (S-034 decision 2): products with a variant matching the filters, newest variant first, or shuffled.
            var colors = Ids(request.ColorIds);
            var sizes = Ids(request.SizeIds);
            var values = FeatureValues(request.Features);
            var variants = db.ProductVariants.AsNoTracking().Where(v => colors == null || (v.ColorId != null && colors.Contains(v.ColorId.Value)))
                .Where(v => sizes == null || (v.SizeId != null && sizes.Contains(v.SizeId.Value)));
            foreach (var value in values)
            {
                var text = value.ToString(CultureInfo.InvariantCulture);
                variants = variants.Where(v => v.Features != null && (v.Features == "[" + text + "]" || EF.Functions.Like(v.Features, "[" + text + ",%")
                    || EF.Functions.Like(v.Features, "%," + text + "]") || EF.Functions.Like(v.Features, "%," + text + ",%")
                    || EF.Functions.Like(v.Features, "%, " + text + "]") || EF.Functions.Like(v.Features, "%, " + text + ",%")));
            }

            query = query.Where(p => variants.Any(v => v.ProductId == p.Id));
            query = request.Sorted == "recommended"
                ? query.OrderBy(p => EF.Functions.Random())
                : request.Sorted == "new_arrival"
                    ? query.OrderByDescending(p => variants.Where(v => v.ProductId == p.Id).Max(v => v.CreatedAt)).ThenByDescending(p => p.Id)
                    : query.OrderByDescending(p => variants.Where(v => v.ProductId == p.Id).Max(v => v.Id));
        }
        else if (!root.HaveColor && !root.HaveSize)
        {
            query = request.Sorted == "new_arrival" ? query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id) : query.OrderByDescending(p => p.Id);
        }
        else
        {
            query = query.OrderBy(p => p.Id);
        }

        return await PageAsync(data, query, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ProductPage> Handle(ProviderProductSearch request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.Name;
        var existing = await db.Searches.AsNoTracking().AnyAsync(s => s.Name == name && s.UserId == request.UserId, cancellationToken).ConfigureAwait(false);
        var data = await CatalogData.LoadAsync(db, cancellationToken).ConfigureAwait(false);

        // auth()->user()->providerCategory->catgeory: Laravel's provider_categories held the main (root) categories only;
        // here they share the table with the chosen sub-categories (S-028 decision 4), so the first root row is taken.
        // An account without one, or whose main category is deleted, fails like Laravel (500).
        var linked = await db.ProviderCategories.AsNoTracking().Where(pc => pc.ProviderUserId == request.UserId)
            .Select(pc => pc.CategoryId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var roots = await db.Categories.AsNoTracking().IgnoreQueryFilters().Where(c => linked.Contains(c.Id) && c.ParentId == null)
            .Select(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var mainNode = roots.Order().Select(data.Catalog.Find).FirstOrDefault() ?? throw new InvalidOperationException("The account has no main category.");
        var leaves = data.Catalog.LastLevel(mainNode);
        CategoryNode? category = null;
        if (PhpInput.Truthy(request.CategoryId))
        {
            category = Find(data.Catalog, PhpInput.Text(request.CategoryId));
            leaves = data.Catalog.LastLevel(category);
        }

        var ids = leaves.Count > 0
            ? leaves.Select(l => l.Id).ToList()
            : [(category ?? throw new InvalidOperationException("Laravel reads ->id of a null category.")).Id];
        var pattern = "%" + name + "%";

        // where is_active and category and name like … or desc like … (the or applies to the whole condition).
        var query = db.Products.AsNoTracking()
            .Where(p => (p.IsActive && db.ProductCategories.Any(pc => pc.ProductId == p.Id && ids.Contains(pc.CategoryId))
                         && p.Translations.Any(t => EF.Functions.Like(t.Name!, pattern)))
                        || p.Translations.Any(t => EF.Functions.Like(t.Desc!, pattern)))
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);
        var page = await PageAsync(data, query, request.Page, cancellationToken).ConfigureAwait(false);

        var length = (name ?? "").EnumerateRunes().Count();
        if (length >= 3 && length < 180 && !existing)
        {
            db.Searches.Add(new Search { UserId = request.UserId, Name = name! });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return page;
    }

    public async ValueTask<SearchHistory> Handle(SearchHistoryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var mine = await db.Searches.AsNoTracking().Where(s => s.UserId == request.UserId).OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.Name }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var popular = await db.Searches.AsNoTracking().GroupBy(s => s.Name)
            .Select(g => new { Name = g.Key, Count = g.Count(), First = g.Min(s => s.Id) })
            .OrderByDescending(g => g.Count).ThenBy(g => g.First).Take(5).Select(g => g.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new SearchHistory(mine.Select(s => (s.Id, s.Name)).ToList(), popular);
    }

    public async ValueTask<Unit> Handle(ClearSearchHistory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var mine = db.Searches.Where(s => s.UserId == request.UserId);
        if (PhpInput.Truthy(request.SearchId))
        {
            var id = PhpInput.IntVal(request.SearchId);
            mine = mine.Where(s => s.Id == id);
        }

        await mine.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<CategorySelection> Handle(ProviderProductCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var ids = await db.ProductCategories.AsNoTracking()
            .Where(pc => db.Products.Any(p => p.Id == pc.ProductId && db.ProviderListings.Any(l => l.ProductId == p.Id && l.ProviderUserId == request.UserId)))
            .Select(pc => pc.CategoryId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CategorySelection(catalog, ids.Order().Select(catalog.Find).OfType<CategoryNode>().ToList());
    }

    /// <summary><c>Category::findOrFail</c> (live categories, active or not).</summary>
    internal static CategoryNode Find(CategoryCatalog catalog, string? id) =>
        (long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? catalog.Find(value) : null) ?? throw new ModelNotFoundException();

    /// <summary>The leaf descendants of the category, or the category itself when it has none.</summary>
    private static List<long> InCategory(CategoryCatalog catalog, CategoryNode category)
    {
        var leaves = catalog.LastLevel(category);
        return leaves.Count > 0 ? leaves.Select(l => l.Id).ToList() : [category.Id];
    }

    private async Task<ProductPage> PageAsync(CatalogData data, IQueryable<Product> query, int page, CancellationToken cancellationToken)
    {
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.Select(p => p.Id).Skip((page - 1) * ProductPage.PerPage).Take(ProductPage.PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        var products = await ProductLoader.ProductsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        return new ProductPage(data, ids.Select(id => products[id]).ToList(), total, page);
    }

    /// <summary><c>is_array($v) ? $v : json_decode($v, true)</c> as ids; null when the filter is not given.</summary>
    internal static List<long>? Ids(object? value) =>
        PhpInput.Truthy(value) || value is IDictionary ? Elements(value).Select(id => PhpInput.IntVal(id)).ToList() : null;

    /// <summary>The <c>value_id</c> of each <c>features</c> entry.</summary>
    private static List<long> FeatureValues(object? value) =>
        PhpInput.Truthy(value) || value is IDictionary
            ? Elements(value).Select(e => e is IDictionary entry && entry.Contains("value_id") ? PhpInput.IntVal(entry["value_id"]) : (long?)null).OfType<long>().ToList()
            : [];

    internal static IEnumerable<object?> Elements(object? value)
    {
        // Request arrays arrive as IDictionary views (lists keyed 0, 1, …); anything else is read as JSON.
        if (value is IDictionary map)
        {
            return map.Values.Cast<object?>();
        }

        try
        {
            using var json = JsonDocument.Parse(PhpInput.Text(value));
            return json.RootElement.ValueKind == JsonValueKind.Array ? json.RootElement.EnumerateArray().Select(Plain).ToList() : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static object? Plain(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().ToDictionary(p => p.Name, p => Plain(p.Value)),
        JsonValueKind.Number => element.TryGetInt64(out var number) ? number : element.GetDouble(),
        JsonValueKind.String => element.GetString(),
        _ => null,
    };
}
