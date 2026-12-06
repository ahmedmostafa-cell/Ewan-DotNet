using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Categories;

/// <summary>One locale's translated category fields.</summary>
public sealed record CategoryText(string? Name, string? Desc, string? Slug, string? Tag);

/// <summary>A live category with what the resources print.</summary>
public sealed record CategoryNode(
    long Id,
    long? ParentId,
    bool IsActive,
    bool ProviderAddProduct,
    bool HaveColor,
    bool HaveSize,
    int Ordering,
    string? ImageFile,
    DateTime CreatedAtUtc,
    IReadOnlyDictionary<string, CategoryText> Texts)
{
    public CategoryText Text(string locale) => Texts.GetValueOrDefault(locale) ?? new CategoryText(null, null, null, null);
}

/// <summary>
/// Every live category and the live products linked to each (a small table, loaded once per request), so the recursive
/// Laravel resources — parent chains, children, leaf descendants (<c>lastLevel</c>), <c>root()</c> — are computed in memory.
/// </summary>
public sealed class CategoryCatalog
{
    private readonly Dictionary<long, CategoryNode> _nodes;
    private readonly ILookup<long, CategoryNode> _children;
    private readonly ILookup<long, long> _products;

    public CategoryCatalog(IReadOnlyList<CategoryNode> nodes, IEnumerable<(long CategoryId, long ProductId)> productLinks)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        _nodes = nodes.ToDictionary(n => n.Id);
        _children = nodes.Where(n => n.ParentId is not null).ToLookup(n => n.ParentId!.Value);
        _products = productLinks.ToLookup(l => l.CategoryId, l => l.ProductId);
    }

    public IEnumerable<CategoryNode> All => _nodes.Values.OrderBy(n => n.Id);

    public CategoryNode? Find(long id) => _nodes.GetValueOrDefault(id);

    /// <summary><c>$this-&gt;parent</c>: null when there is none or it is gone.</summary>
    public CategoryNode? Parent(CategoryNode node) => node.ParentId is { } id ? Find(id) : null;

    /// <summary><c>doesntHave('parent')</c>.</summary>
    public bool IsRoot(CategoryNode node) => Parent(node) is null;

    /// <summary><c>$this-&gt;children</c> (id order).</summary>
    public IReadOnlyList<CategoryNode> Children(CategoryNode node) => _children[node.Id].OrderBy(n => n.Id).ToList();

    /// <summary><c>Category::where('parent_id', $id)-&gt;count()</c>.</summary>
    public int CountOfChildren(CategoryNode node) => _children[node.Id].Count();

    /// <summary><c>Product::whereHas('categoryProducts', category_id = $id)-&gt;count()</c>.</summary>
    public int CountOfProducts(CategoryNode node) => _products[node.Id].Distinct().Count();

    /// <summary>CategoryResource's count: products in the leaf descendants (<c>lastLevel</c>), else in the category itself.</summary>
    public int CountOfLeafProducts(CategoryNode node)
    {
        var leaves = Leaves(node).Select(l => l.Id).ToHashSet();
        return leaves.Count == 0
            ? CountOfProducts(node)
            : leaves.SelectMany(id => _products[id]).Distinct().Count();
    }

    /// <summary><c>root()</c>: the ancestor whose parent has no parent; the category itself when it has no parent.</summary>
    public CategoryNode Root(CategoryNode node)
    {
        var parent = Parent(node);
        return parent is null ? node : parent.ParentId is null ? parent : Root(parent);
    }

    /// <summary><c>lastLevel()</c>: the descendants without children (empty for a category without children).</summary>
    public IReadOnlyList<CategoryNode> LastLevel(CategoryNode node) => Leaves(node).ToList();

    /// <summary><c>lastLevel()</c>: descendants without children.</summary>
    private IEnumerable<CategoryNode> Leaves(CategoryNode node) =>
        Children(node).SelectMany(child => CountOfChildren(child) == 0 ? [child] : Leaves(child));

    public static async Task<CategoryCatalog> LoadAsync(IAppDb db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var categories = await db.Categories.AsNoTracking().Include(c => c.Translations).ToListAsync(cancellationToken).ConfigureAwait(false);
        var links = await db.ProductCategories.AsNoTracking()
            .Where(pc => db.Products.Any(p => p.Id == pc.ProductId))
            .Select(pc => new { pc.CategoryId, pc.ProductId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CategoryCatalog(categories.Select(Node).ToList(), links.Select(l => (l.CategoryId, l.ProductId)));
    }

    internal static CategoryNode Node(Category c) => new(
        c.Id, c.ParentId, c.IsActive, c.ProviderAddProduct, c.HaveColor, c.HaveSize, c.Ordering, c.ImageFile, c.CreatedAt,
        c.Translations.ToDictionary(t => t.Locale, t => new CategoryText(t.Name, t.Desc, t.Slug, t.Tag), StringComparer.Ordinal));
}
