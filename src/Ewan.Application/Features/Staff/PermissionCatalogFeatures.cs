using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Staff;

/// <summary><c>PermissionLabelResource</c> data.</summary>
public sealed record PermissionLabelView(long Id, string? Key, string? Icon, DateTime CreatedAt, IReadOnlyDictionary<string, string> Names);

/// <summary><c>PermissionCategoryResource</c> / <c>PermissionCategoryWithPermissionResource</c> data.</summary>
public sealed record PermissionCategoryView(long Id, string? Key, string? Icon, DateTime CreatedAt, IReadOnlyDictionary<string, string> Names,
    PermissionLabelView Label, IReadOnlyList<StaffPermissionView> Permissions);

public sealed record CatalogPage<T>(IReadOnlyList<T> Items, long Total, int Page)
{
    /// <summary>Both controllers: <c>latest()-&gt;paginate(25)</c>.</summary>
    public const int PerPage = 25;
}

public sealed record PermissionLabelPageQuery(int Page) : IRequest<CatalogPage<PermissionLabelView>>;

public sealed record AllPermissionLabels : IRequest<IReadOnlyList<PermissionLabelView>>;

public sealed record FindPermissionLabel(string Id) : IRequest<PermissionLabelView>;

/// <summary>Store (<see cref="Id"/> null) or update (validated first, then <c>findOrFail</c>).</summary>
public sealed record SavePermissionLabel(string? Id, IValidationData Input, string Locale) : IRequest<bool>;

/// <summary>False when categories still use the label (S-032 decision 1).</summary>
public sealed record DeletePermissionLabel(string Id) : IRequest<bool>;

public sealed record PermissionCategoryPageQuery(int Page) : IRequest<CatalogPage<PermissionCategoryView>>;

/// <summary><c>indexNotPaginated</c>: with each category's permissions.</summary>
public sealed record AllPermissionCategories : IRequest<IReadOnlyList<PermissionCategoryView>>;

public sealed record FindPermissionCategory(string Id) : IRequest<PermissionCategoryView>;

public sealed record SavePermissionCategory(string? Id, IValidationData Input, string Locale) : IRequest<bool>;

/// <summary>False when permissions still use the category (S-032 decision 1).</summary>
public sealed record DeletePermissionCategory(string Id) : IRequest<bool>;

/// <summary>
/// origin/release <c>Api/Dashboard/Permission/PermissionLabelController</c> and <c>PermissionCategoryController</c> (S-032).
/// Laravel's database cascaded a delete through categories, permissions and role links; here an in-use row is refused.
/// </summary>
public sealed class PermissionCatalogHandlers(IAppDb db) :
    IRequestHandler<PermissionLabelPageQuery, CatalogPage<PermissionLabelView>>,
    IRequestHandler<AllPermissionLabels, IReadOnlyList<PermissionLabelView>>,
    IRequestHandler<FindPermissionLabel, PermissionLabelView>,
    IRequestHandler<SavePermissionLabel, bool>,
    IRequestHandler<DeletePermissionLabel, bool>,
    IRequestHandler<PermissionCategoryPageQuery, CatalogPage<PermissionCategoryView>>,
    IRequestHandler<AllPermissionCategories, IReadOnlyList<PermissionCategoryView>>,
    IRequestHandler<FindPermissionCategory, PermissionCategoryView>,
    IRequestHandler<SavePermissionCategory, bool>,
    IRequestHandler<DeletePermissionCategory, bool>
{
    private static readonly string[] Locales = ["ar", "en"];

    public async ValueTask<CatalogPage<PermissionLabelView>> Handle(PermissionLabelPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var total = await db.PermissionLabels.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var labels = await Labels().Skip((request.Page - 1) * CatalogPage<PermissionLabelView>.PerPage).Take(CatalogPage<PermissionLabelView>.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CatalogPage<PermissionLabelView>(LabelViews(labels), total, request.Page);
    }

    public async ValueTask<IReadOnlyList<PermissionLabelView>> Handle(AllPermissionLabels request, CancellationToken cancellationToken) =>
        LabelViews(await Labels().ToListAsync(cancellationToken).ConfigureAwait(false));

    public async ValueTask<PermissionLabelView> Handle(FindPermissionLabel request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.Id);
        return LabelView(await Labels().FirstOrDefaultAsync(l => l.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException());
    }

    public async ValueTask<bool> Handle(SavePermissionLabel request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input, [.. KeyIconRules(), .. NameRules()], request.Locale, cancellationToken).ConfigureAwait(false);

        PermissionLabel label;
        if (request.Id is null)
        {
            // A new label goes to the end of the side bar (the new schema orders labels; Laravel did not).
            var last = await db.PermissionLabels.MaxAsync(l => (int?)l.Ordering, cancellationToken).ConfigureAwait(false) ?? 0;
            label = new PermissionLabel { Ordering = last + 1 };
            db.PermissionLabels.Add(label);
        }
        else
        {
            var key = PhpInput.IntVal(request.Id);
            label = await db.PermissionLabels.Include(l => l.Translations).FirstOrDefaultAsync(l => l.Id == key, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }

        // $request->validated(): only the sent keys are written.
        if (request.Input.Has("key"))
        {
            label.Key = Nullable(request.Input.Value("key"));
        }

        if (request.Input.Has("icon"))
        {
            label.Icon = Nullable(request.Input.Value("icon"));
        }

        foreach (var locale in Locales)
        {
            var name = PhpInput.Text(request.Input.Value(locale + ".name"));
            if (label.Translations.FirstOrDefault(t => t.Locale == locale) is { } translation)
            {
                translation.Name = name;
            }
            else
            {
                label.Translations.Add(new PermissionLabelTranslation { Locale = locale, Name = name });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<bool> Handle(DeletePermissionLabel request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.Id);
        var label = await db.PermissionLabels.FirstOrDefaultAsync(l => l.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        if (await db.PermissionCategories.AnyAsync(c => c.PermissionLabelId == label.Id, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        db.PermissionLabels.Remove(label);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<CatalogPage<PermissionCategoryView>> Handle(PermissionCategoryPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var total = await db.PermissionCategories.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var categories = await Categories().Skip((request.Page - 1) * CatalogPage<PermissionCategoryView>.PerPage).Take(CatalogPage<PermissionCategoryView>.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CatalogPage<PermissionCategoryView>(await CategoryViewsAsync(categories, false, cancellationToken).ConfigureAwait(false), total, request.Page);
    }

    public async ValueTask<IReadOnlyList<PermissionCategoryView>> Handle(AllPermissionCategories request, CancellationToken cancellationToken) =>
        await CategoryViewsAsync(await Categories().ToListAsync(cancellationToken).ConfigureAwait(false), true, cancellationToken).ConfigureAwait(false);

    public async ValueTask<PermissionCategoryView> Handle(FindPermissionCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.Id);
        var category = await Categories().FirstOrDefaultAsync(c => c.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return (await CategoryViewsAsync([category], false, cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<bool> Handle(SavePermissionCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input, [.. KeyIconRules(), new("permission_label_id", "required|exists"), .. NameRules()], request.Locale,
            cancellationToken, exists: (_, value, _, ct) =>
            {
                var id = PhpInput.IntVal(value);
                return db.PermissionLabels.AnyAsync(l => l.Id == id, ct);
            }).ConfigureAwait(false);

        PermissionCategory category;
        if (request.Id is null)
        {
            var last = await db.PermissionCategories.MaxAsync(c => (int?)c.Ordering, cancellationToken).ConfigureAwait(false) ?? 0;
            category = new PermissionCategory { Ordering = last + 1 };
            db.PermissionCategories.Add(category);
        }
        else
        {
            var key = PhpInput.IntVal(request.Id);
            category = await db.PermissionCategories.Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == key, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }

        category.PermissionLabelId = PhpInput.IntVal(request.Input.Value("permission_label_id"));
        if (request.Input.Has("key"))
        {
            category.Key = Nullable(request.Input.Value("key"));
        }

        if (request.Input.Has("icon"))
        {
            category.Icon = Nullable(request.Input.Value("icon"));
        }

        foreach (var locale in Locales)
        {
            var name = PhpInput.Text(request.Input.Value(locale + ".name"));
            if (category.Translations.FirstOrDefault(t => t.Locale == locale) is { } translation)
            {
                translation.Name = name;
            }
            else
            {
                category.Translations.Add(new PermissionCategoryTranslation { Locale = locale, Name = name });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<bool> Handle(DeletePermissionCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.Id);
        var category = await db.PermissionCategories.FirstOrDefaultAsync(c => c.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        if (await db.Permissions.AnyAsync(p => p.PermissionCategoryId == category.Id, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        db.PermissionCategories.Remove(category);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static KeyValuePair<string, string>[] KeyIconRules() => [new("icon", "nullable|string"), new("key", "nullable|string")];

    private static KeyValuePair<string, string>[] NameRules() => [new("ar.name", "required|string|between:3,250"), new("en.name", "required|string|between:3,250")];

    private static string? Nullable(object? value) => value is null ? null : PhpInput.Text(value);

    /// <summary><c>latest()</c>: newest first (the id breaks ties so equal timestamps list in a stable order).</summary>
    private IQueryable<PermissionLabel> Labels() =>
        db.PermissionLabels.AsNoTracking().Include(l => l.Translations).OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id);

    private IQueryable<PermissionCategory> Categories() =>
        db.PermissionCategories.AsNoTracking().Include(c => c.Translations).OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id);

    /// <summary>
    /// The views in order. A plain loop: a cached method-group delegate (<c>Select(LabelView)</c>) is a branch whose
    /// cached side only runs on a module's second call, which made coverage depend on test order (PR #36 CI).
    /// </summary>
    private static List<PermissionLabelView> LabelViews(List<PermissionLabel> labels)
    {
        var views = new List<PermissionLabelView>(labels.Count);
        foreach (var label in labels)
        {
            views.Add(LabelView(label));
        }

        return views;
    }

    private static PermissionLabelView LabelView(PermissionLabel l) =>
        new(l.Id, l.Key, l.Icon, l.CreatedAt, AccessViews.Names(l.Translations.Select(t => (t.Locale, t.Name))));

    private async Task<IReadOnlyList<PermissionCategoryView>> CategoryViewsAsync(IReadOnlyList<PermissionCategory> categories, bool withPermissions,
        CancellationToken cancellationToken)
    {
        var labelIds = categories.Select(c => c.PermissionLabelId).Distinct().ToList();
        var labels = (await Labels().Where(l => labelIds.Contains(l.Id)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(l => l.Id, l => LabelView(l));
        IReadOnlyList<StaffPermissionView> permissions = [];
        if (withPermissions)
        {
            var categoryIds = categories.Select(c => c.Id).ToList();
            var ids = await db.Permissions.Where(p => categoryIds.Contains(p.PermissionCategoryId)).Select(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            permissions = await AccessViews.PermissionsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        }

        return categories.Select(c => new PermissionCategoryView(c.Id, c.Key, c.Icon, c.CreatedAt, AccessViews.Names(c.Translations.Select(t => (t.Locale, t.Name))),
            labels[c.PermissionLabelId], permissions.Where(p => p.CategoryId == c.Id).ToList())).ToList();
    }
}
