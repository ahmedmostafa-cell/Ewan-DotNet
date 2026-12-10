using System.Collections;
using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Categories;

/// <summary>A feature value: <c>value</c> per locale.</summary>
public sealed record FeatureValueDetail(long Id, IReadOnlyDictionary<string, string?> Values);

/// <summary>A feature with its values and categories (features nest SimpleCategoryResource, so the catalog travels with them).</summary>
public sealed record FeatureDetail(
    long Id,
    bool IsActive,
    int Ordering,
    IReadOnlyDictionary<string, string?> Names,
    IReadOnlyList<FeatureValueDetail> Values,
    IReadOnlyList<long> CategoryIds);

public sealed record FeaturePage(CategoryCatalog Catalog, IReadOnlyList<FeatureDetail> Items, long Total, int PerPage, int Page);

/// <summary>
/// Index: name contains the keyword (<c>%keyword%</c>, as the other dashboard searches), latest, 15 per page. Q-03 (QC
/// F414): Laravel's <c>whereTranslationLike('name', keyword)</c> had no wildcards and matched the whole name only.
/// </summary>
public sealed record FeatureList(string? Keyword, int Page) : IRequest<FeaturePage>
{
    public const int PerPage = 15;
}

public sealed record FindFeature(long Id) : IRequest<FeaturePage>;

/// <summary>Store/update; null = Laravel's caught exception (an update without <c>values</c>) → the 422 fail body.</summary>
public sealed record SaveFeature(long? Id, IValidationData Input, string Locale) : IRequest<FeaturePage?>;

/// <summary><c>addValueToFeature</c> (no validation); null = the 422 fail body.</summary>
public sealed record AddFeatureValues(long FeatureId, IValidationData Input) : IRequest<FeaturePage?>;

/// <summary>Hard delete; values, their translations and category links go with it (Laravel's ON DELETE CASCADE).</summary>
public sealed record DestroyFeature(long Id) : IRequest;

/// <summary><c>FeatureValue::where('feature_id', $feature)-&gt;findOrFail($value)</c>, then delete.</summary>
public sealed record DestroyFeatureValue(long FeatureId, long ValueId) : IRequest;

public sealed class FeatureHandlers(IAppDb db) :
    IRequestHandler<FeatureList, FeaturePage>,
    IRequestHandler<FindFeature, FeaturePage>,
    IRequestHandler<SaveFeature, FeaturePage?>,
    IRequestHandler<AddFeatureValues, FeaturePage?>,
    IRequestHandler<DestroyFeature>,
    IRequestHandler<DestroyFeatureValue>
{
    /// <summary>FeatureRequest::rules() (explicit attributes first; the evaluator appends wildcard expansions after them).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("category_ids", $"{status}|array"),
            new("category_ids.*", "nullable|exists:categories,id|distinct"),
            new("is_active", $"{status}|in:0,1"),
            new("ordering", "nullable|unique"),
            new("values", $"{status}|array|min:1"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.name", $"{status}|string|between:2,45|unique"));
            rules.Add(new($"values.*.{locale}.value", $"{status}|string"));
        }

        return rules;
    }

    public async ValueTask<FeaturePage> Handle(FeatureList request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Features.AsNoTracking().AsQueryable();
        if (PhpInput.Truthy(request.Keyword))
        {
            var pattern = "%" + request.Keyword + "%";
            query = query.Where(f => f.Translations.Any(t => EF.Functions.Like(t.Name!, pattern)));
        }

        query = query.OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await query.Skip((request.Page - 1) * FeatureList.PerPage).Take(FeatureList.PerPage).Select(f => f.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return await PageAsync(ids, total, request.Page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<FeaturePage> Handle(FindFeature request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.Features.AnyAsync(f => f.Id == request.Id, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        return await PageAsync([request.Id], 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<FeaturePage?> Handle(SaveFeature request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var self = request.Id ?? 0;
        await LaravelValidator.ValidateAsync(input, Rules(request.Id is not null), request.Locale, cancellationToken,
            unique: async (attribute, value, _, ct) =>
            {
                var text = PhpInput.Text(value);
                return attribute == "ordering"
                    ? Ordering(text) is var ordering && (ordering == 0 || !await db.Features.AnyAsync(f => f.Ordering == ordering && f.Id != self, ct).ConfigureAwait(false))
                    : !await db.Features.AnyAsync(f => f.Id != self && f.Translations.Any(t => t.Name == text), ct).ConfigureAwait(false);
            },
            exists: async (_, value, _, ct) => long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var category)
                                               && await db.Categories.AnyAsync(c => c.Id == category, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        // Q-05 (S025-I7): validated before the row is looked up, as Laravel's FormRequest ran before the controller's find.
        Feature feature;
        if (request.Id is { } id)
        {
            feature = await db.Features.Include(f => f.Translations).Include(f => f.Values).ThenInclude(v => v.Translations)
                .FirstOrDefaultAsync(f => f.Id == id, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        }
        else
        {
            feature = new Feature();
            db.Features.Add(feature);
        }

        // update: foreach ($request->values ...) on a missing list throws inside Laravel's try → rollback → fail body.
        if (input.Value("values") is not IDictionary values)
        {
            return null;
        }

        if (input.Has("is_active"))
        {
            feature.IsActive = PhpInput.Truthy(input.Value("is_active"));
        }

        if (input.Has("ordering"))
        {
            feature.Ordering = Ordering(PhpInput.Text(input.Value("ordering")));
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            if (input.Value($"{locale}.name") is string name)
            {
                var translation = feature.Translations.FirstOrDefault(t => t.Locale == locale);
                if (translation is null)
                {
                    feature.Translations.Add(translation = new FeatureTranslation { Locale = locale });
                }

                translation.Name = name;
            }
        }

        foreach (var item in values.Values.OfType<IDictionary>())
        {
            // updateOrCreate(['id' => value_id]) scoped to this feature: another feature's id creates a new value.
            var valueId = item.Contains("value_id") ? PhpInput.Text(item["value_id"]) : "";
            var existing = feature.Values.FirstOrDefault(v => v.Id.ToString(CultureInfo.InvariantCulture) == valueId.Trim());
            if (existing is null)
            {
                feature.Values.Add(existing = new FeatureValue());
            }

            Translate(existing, item);
        }

        await using (var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (input.Value("category_ids") is IDictionary { Count: > 0 } categories)
            {
                // store: attach; update: sync (only when category_ids is non-empty).
                await db.CategoryFeatures.Where(cf => cf.FeatureId == feature.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                foreach (var category in categories.Values.Cast<object?>().OfType<object>().Select(v => long.Parse(PhpInput.Text(v).Trim(), CultureInfo.InvariantCulture)).Distinct())
                {
                    db.CategoryFeatures.Add(new CategoryFeature { FeatureId = feature.Id, CategoryId = category });
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return await PageAsync([feature.Id], 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<FeaturePage?> Handle(AddFeatureValues request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var feature = await db.Features.FirstOrDefaultAsync(f => f.Id == request.FeatureId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();

        // createMany($request->values): a missing list or a non-array item fails (FE-7: the fail body, not Laravel's 500).
        if (request.Input.Value("values") is not IDictionary values || values.Values.Cast<object?>().Any(v => v is not IDictionary))
        {
            return null;
        }

        foreach (var item in values.Values.OfType<IDictionary>())
        {
            var value = new FeatureValue { FeatureId = feature.Id };
            Translate(value, item);
            db.FeatureValues.Add(value);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await PageAsync([feature.Id], 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Unit> Handle(DestroyFeature request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var feature = await db.Features.Include(f => f.Values).FirstOrDefaultAsync(f => f.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.CategoryFeatures.Where(cf => cf.FeatureId == feature.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        db.FeatureValues.RemoveRange(feature.Values);
        db.Features.Remove(feature);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    public async ValueTask<Unit> Handle(DestroyFeatureValue request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var value = await db.FeatureValues.FirstOrDefaultAsync(v => v.FeatureId == request.FeatureId && v.Id == request.ValueId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        db.FeatureValues.Remove(value);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary>Sets <c>{locale}.value</c> for each locale the item sends (Translatable fill).</summary>
    private static void Translate(FeatureValue value, IDictionary item)
    {
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            if (item.Contains(locale) && item[locale] is IDictionary text && text.Contains("value"))
            {
                var translation = value.Translations.FirstOrDefault(t => t.Locale == locale);
                if (translation is null)
                {
                    value.Translations.Add(translation = new FeatureValueTranslation { Locale = locale });
                }

                translation.Name = text["value"] is { } raw ? PhpInput.Text(raw) : null;
            }
        }
    }

    private async Task<FeaturePage> PageAsync(IReadOnlyList<long> ids, long total, int page, CancellationToken cancellationToken)
    {
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var features = await db.Features.AsNoTracking().Include(f => f.Translations).Include(f => f.Values).ThenInclude(v => v.Translations)
            .Where(f => ids.Contains(f.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var links = await db.CategoryFeatures.AsNoTracking().Where(cf => ids.Contains(cf.FeatureId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = ids.Select(id => features.First(f => f.Id == id)).Select(f => new FeatureDetail(
            f.Id, f.IsActive, f.Ordering,
            f.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal),
            f.Values.OrderBy(v => v.Id).Select(v => new FeatureValueDetail(v.Id, v.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal))).ToList(),
            links.Where(l => l.FeatureId == f.Id).Select(l => l.CategoryId).OrderBy(c => c).ToList())).ToList();
        return new FeaturePage(catalog, items, total, FeatureList.PerPage, page);
    }

    /// <summary>As colors/sizes: MySQL reads a non-number as 0, and a stored 0 (Laravel's NULL) never clashes.</summary>
    private static int Ordering(string text) =>
        int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordering) ? ordering : 0;
}
