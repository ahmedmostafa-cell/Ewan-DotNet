using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Categories;

/// <summary>Categories selected from a catalog snapshot (the resources read the snapshot for parents, children, counts).</summary>
public sealed record CategorySelection(CategoryCatalog Catalog, IReadOnlyList<CategoryNode> Items, long Total = 0, int PerPage = 0, int Page = 0);

/// <summary>Dashboard index: roots (or <c>category_id</c>'s children), keyword, <c>latest()-&gt;paginate()</c>.</summary>
public sealed record DashboardCategoryPage(string? CategoryId, string? Keyword, int Page) : IRequest<CategorySelection>
{
    public const int PerPage = 15;
}

public enum CategoryList
{
    /// <summary>Dashboard <c>get_all_main_category</c>: roots, latest first.</summary>
    DashboardMain,

    /// <summary>Dashboard <c>get_all_category</c>: <c>Category::all()</c>.</summary>
    All,

    /// <summary>Dashboard <c>category_tree</c>: active categories without a parent id.</summary>
    Tree,

    /// <summary>Client <c>main_category</c>: active roots by ordering.</summary>
    ClientMain,
}

public sealed record ListCategories(CategoryList Kind) : IRequest<CategorySelection>;

/// <summary><c>findOrFail</c>; with <see cref="Root"/>, <c>root(Category::find($id))</c>.</summary>
public sealed record FindCategory(long Id, bool Root = false) : IRequest<CategorySelection>;

/// <summary>
/// Client <c>provider_categories/{provider_id}</c>: active children of the provider's main category by ordering (404 when
/// the user is not a provider).
/// </summary>
public sealed record ProviderStoreCategories(long ProviderUserId) : IRequest<CategorySelection>;

/// <summary>
/// Provider <c>categories/{category_id?}</c> for a guest: active roots that have children, or the children of
/// <see cref="CategoryId"/>.
/// </summary>
public sealed record BrowseCategories(string? CategoryId) : IRequest<CategorySelection>;

/// <summary>The provider's main categories and its sub-categories (one table in the new schema, S-022 FR-003).</summary>
public sealed record ProviderCategoryLinks(CategoryCatalog Catalog, IReadOnlyList<CategoryNode> Mains, IReadOnlySet<long> Subs);

public sealed record ProviderLinks(long ProviderUserId) : IRequest<ProviderCategoryLinks>;

public sealed record SaveCategory(long? Id, IValidationData Input, string Locale) : IRequest<SaveCategoryResult>;

/// <summary>A saved category, or CategoryRequest's own 422 message key (thrown from <c>rules()</c> before validation).</summary>
public sealed record SaveCategoryResult(CategorySelection? Saved, string? FailureMessageKey);

/// <summary>
/// Dashboard destroy (soft delete): false when the category is still in use — it has sub-categories or products (Q-03,
/// QC F412; Laravel deleted it anyway, its sub-categories became main categories and its products kept the link).
/// </summary>
public sealed record DestroyCategory(long Id) : IRequest<bool>;

public sealed class CategoryHandlers(IAppDb db, LaravelUploads uploads, IPublicDisk disk) :
    IRequestHandler<DashboardCategoryPage, CategorySelection>,
    IRequestHandler<ListCategories, CategorySelection>,
    IRequestHandler<FindCategory, CategorySelection>,
    IRequestHandler<ProviderStoreCategories, CategorySelection>,
    IRequestHandler<BrowseCategories, CategorySelection>,
    IRequestHandler<ProviderLinks, ProviderCategoryLinks>,
    IRequestHandler<SaveCategory, SaveCategoryResult>,
    IRequestHandler<DestroyCategory, bool>
{
    public const string ImageFolder = "categories";

    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("is_active", "nullable|in:0,1"),
            new("provider_add_product", "nullable|in:0,1"),
            new("have_color", "nullable|in:0,1"),
            new("have_size", "nullable|in:0,1"),
            new("parent_id", "nullable|exists:categories,id"),
            new("ordering", "nullable|numeric"),
            new("image", "nullable|image|mimes:jpg,jpeg,png"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.name", $"{status}|string|between:2,45"));
            rules.Add(new($"{locale}.slug", "nullable|string|between:2,45"));
            rules.Add(new($"{locale}.desc", "nullable|string|between:2,10000"));
            rules.Add(new($"{locale}.tag", "nullable|string|between:2,225"));
        }

        return rules;
    }

    public async ValueTask<CategorySelection> Handle(DashboardCategoryPage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        Func<CategoryNode, bool> scope = string.IsNullOrEmpty(request.CategoryId)
            ? catalog.IsRoot
            : node => Number(request.CategoryId!) is { } parent && node.ParentId == parent;

        // Q-03 (QC F413): scope AND (name LIKE OR desc LIKE). Laravel appended ->whereTranslationLike(name)
        // ->orWhereTranslationLike(desc) without grouping, so a description match from any level leaked into the list.
        var keyword = request.Keyword;
        Func<CategoryNode, bool> filter = string.IsNullOrEmpty(keyword)
            ? scope
            : node => scope(node) && (Matches(node, t => t.Name, keyword) || Matches(node, t => t.Desc, keyword));
        var matching = Latest(catalog.All.Where(filter)).ToList();
        var items = matching.Skip((request.Page - 1) * DashboardCategoryPage.PerPage).Take(DashboardCategoryPage.PerPage).ToList();
        return new CategorySelection(catalog, items, matching.Count, DashboardCategoryPage.PerPage, request.Page);
    }

    public async ValueTask<CategorySelection> Handle(ListCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        IEnumerable<CategoryNode> items = catalog.All;
        if (request.Kind == CategoryList.DashboardMain)
        {
            items = Latest(items.Where(catalog.IsRoot));
        }
        else if (request.Kind == CategoryList.Tree)
        {
            items = items.Where(n => n.IsActive && n.ParentId is null);
        }
        else if (request.Kind == CategoryList.ClientMain)
        {
            items = ByOrdering(items.Where(n => n.IsActive && catalog.IsRoot(n)));
        }

        return new CategorySelection(catalog, items.ToList());
    }

    public async ValueTask<CategorySelection> Handle(FindCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var node = catalog.Find(request.Id) ?? throw new ModelNotFoundException();
        return new CategorySelection(catalog, [request.Root ? catalog.Root(node) : node]);
    }

    public async ValueTask<CategorySelection> Handle(ProviderStoreCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.Users.AnyAsync(u => u.Id == request.ProviderUserId && u.AccountType == AccountTypes.Provider, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        var links = await LinksAsync(request.ProviderUserId, cancellationToken).ConfigureAwait(false);
        var main = links.Mains.Count > 0 ? links.Mains[0] : null;
        var items = main is null ? [] : ByOrdering(links.Catalog.All.Where(n => n.ParentId == main.Id && n.IsActive)).ToList();
        return new CategorySelection(links.Catalog, items);
    }

    public async ValueTask<CategorySelection> Handle(BrowseCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var items = string.IsNullOrEmpty(request.CategoryId)
            ? catalog.All.Where(n => n.IsActive && n.ParentId is null && catalog.CountOfChildren(n) > 0)
            : catalog.All.Where(n => Number(request.CategoryId!) is { } parent && n.ParentId == parent);
        return new CategorySelection(catalog, items.ToList());
    }

    public async ValueTask<ProviderCategoryLinks> Handle(ProviderLinks request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await LinksAsync(request.ProviderUserId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<SaveCategoryResult> Handle(SaveCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        Category? category = null;
        if (request.Id is { } id)
        {
            category = await db.Categories.Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }

        // CategoryRequest::rules() throws these bodies before validating.
        var parentId = input.Value("parent_id");
        if (category is not null && parentId is not null && PhpInput.Text(parentId) == category.Id.ToString(CultureInfo.InvariantCulture))
        {
            return new SaveCategoryResult(null, "dashboard.messages.you_cant_do_that");
        }

        if ((parentId is not null || category?.ParentId is not null) && (input.Value("have_color") is not null || input.Value("have_size") is not null))
        {
            return new SaveCategoryResult(null, "dashboard.messages.you_cant_add_color_or_size_with_sub_category");
        }

        await LaravelValidator.ValidateAsync(input, Rules(category is not null), request.Locale, cancellationToken,
            exists: async (_, value, _, ct) => Number(PhpInput.Text(value)) is { } parent && await db.Categories.AnyAsync(c => c.Id == parent, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        if (category is null)
        {
            category = new Category();
            db.Categories.Add(category);
        }

        Apply(category, input);
        var oldImage = category.ImageFile;
        if (input.Value("image") is UploadedFileContent { IsValid: true } image)
        {
            category.ImageFile = uploads.UploadImage(image, ImageFolder);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (oldImage is not null && oldImage != category.ImageFile)
        {
            disk.Delete($"images/{ImageFolder}/{oldImage}");
        }

        return new SaveCategoryResult(await Handle(new FindCategory(category.Id), cancellationToken).ConfigureAwait(false), null);
    }

    public async ValueTask<bool> Handle(DestroyCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var inUse = await db.Categories.AnyAsync(c => c.ParentId == category.Id, cancellationToken).ConfigureAwait(false)
                    || await db.ProductCategories.AnyAsync(pc => pc.CategoryId == category.Id && db.Products.Any(p => p.Id == pc.ProductId), cancellationToken).ConfigureAwait(false);
        if (inUse)
        {
            return false;
        }

        category.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static void Apply(Category category, IValidationData input)
    {
        if (input.Value("is_active") is { } active)
        {
            category.IsActive = PhpInput.Truthy(active);
        }

        if (input.Value("provider_add_product") is { } providerAdd)
        {
            category.ProviderAddProduct = PhpInput.Truthy(providerAdd);
        }

        if (input.Value("have_color") is { } color)
        {
            category.HaveColor = PhpInput.Truthy(color);
        }

        if (input.Value("have_size") is { } size)
        {
            category.HaveSize = PhpInput.Truthy(size);
        }

        if (input.Has("parent_id"))
        {
            category.ParentId = Number(PhpInput.Text(input.Value("parent_id")));
        }

        if (input.Has("ordering"))
        {
            category.Ordering = input.Value("ordering") is { } ordering ? (int)PhpInput.Number(ordering) : 0;
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var translation = category.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                translation = new CategoryTranslation { Locale = locale };
                category.Translations.Add(translation);
            }

            translation.Name = input.Value($"{locale}.name") as string ?? translation.Name;
            if (input.Has($"{locale}.slug"))
            {
                translation.Slug = input.Value($"{locale}.slug") as string;
            }

            if (input.Has($"{locale}.desc"))
            {
                translation.Desc = input.Value($"{locale}.desc") as string;
            }

            if (input.Has($"{locale}.tag"))
            {
                translation.Tag = input.Value($"{locale}.tag") as string;
            }
        }
    }

    private async Task<ProviderCategoryLinks> LinksAsync(long providerUserId, CancellationToken cancellationToken)
    {
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var linked = (await db.ProviderCategories.AsNoTracking().Where(pc => pc.ProviderUserId == providerUserId).Select(pc => pc.CategoryId)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Select(catalog.Find).OfType<CategoryNode>().ToList();
        return new ProviderCategoryLinks(catalog,
            linked.Where(n => n.ParentId is null).OrderBy(n => n.Id).ToList(),
            linked.Where(n => n.ParentId is not null).Select(n => n.Id).ToHashSet());
    }

    private static bool Matches(CategoryNode node, Func<CategoryText, string?> field, string keyword) =>
        node.Texts.Values.Any(t => field(t)?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true);

    private static IEnumerable<CategoryNode> Latest(IEnumerable<CategoryNode> nodes) => nodes.OrderByDescending(n => n.CreatedAtUtc).ThenByDescending(n => n.Id);

    private static IEnumerable<CategoryNode> ByOrdering(IEnumerable<CategoryNode> nodes) => nodes.OrderBy(n => n.Ordering).ThenBy(n => n.Id);

    /// <summary>A route/query id as MySQL compares it with a bigint column (non-numbers match nothing).</summary>
    private static long? Number(string text) =>
        long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) ? id : null;
}
