using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>One locale of a reject reason.</summary>
public sealed record RejectReasonText(string? Name, string? Desc);

/// <summary>A reject reason (the category is resolved against the catalog: a deleted one prints null).</summary>
public sealed record RejectReasonDetail(long Id, string? Type, long? CategoryId, DateTime CreatedAt, IReadOnlyDictionary<string, RejectReasonText> Texts);

public sealed record RejectReasonPage(CategoryCatalog Catalog, IReadOnlyList<RejectReasonDetail> Items, long Total, int PerPage, int Page);

/// <summary>
/// Index (<paramref name="Page"/> set): <c>when(keyword)</c> → <c>whereTranslationLike('name', "%kw%")</c>, id desc, 15 per
/// page. <c>all_reject_reason</c> (<paramref name="Page"/> null): <c>RejectReason::get()</c>, id order.
/// </summary>
public sealed record RejectReasonList(string? Keyword, int? Page) : IRequest<RejectReasonPage>
{
    public const int PerPage = 15;
}

public sealed record FindRejectReason(long Id) : IRequest<RejectReasonPage>;

/// <summary>Store/update. Null = the 422 fail body (FE-8: a null name, which Laravel writes into a NOT NULL column → 500).</summary>
public sealed record SaveRejectReason(long? Id, IValidationData Input, string Locale) : IRequest<RejectReasonPage?>;

/// <summary>Hard delete (no SoftDeletes trait); translations cascade and orders keep a null reason id (ON DELETE SET NULL).</summary>
public sealed record DestroyRejectReason(long Id) : IRequest;

public sealed class RejectReasonHandlers(IAppDb db) :
    IRequestHandler<RejectReasonList, RejectReasonPage>,
    IRequestHandler<FindRejectReason, RejectReasonPage>,
    IRequestHandler<SaveRejectReason, RejectReasonPage?>,
    IRequestHandler<DestroyRejectReason>
{
    /// <summary>RejectReasonRequest::rules(): names required on store, nullable on update.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update)
    {
        var rules = new List<KeyValuePair<string, string>>
        {
            new("type", "nullable|in:client,provider"),
            new("category_id", "nullable|exists:categories,id"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.name", (update ? "nullable" : "required") + "|string|between:2,250"));
            rules.Add(new($"{locale}.desc", "nullable|string|between:2,10000"));
        }

        return rules;
    }

    public async ValueTask<RejectReasonPage> Handle(RejectReasonList request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.RejectReasons.AsNoTracking();
        if (request.Page is null)
        {
            var all = await query.OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            return await PageAsync(all, all.Count, all.Count, 1, cancellationToken).ConfigureAwait(false);
        }

        if (PhpInput.Truthy(request.Keyword))
        {
            var pattern = "%" + request.Keyword + "%";
            query = query.Where(r => r.Translations.Any(t => EF.Functions.Like(t.Name!, pattern)));
        }

        var ordered = query.OrderByDescending(r => r.Id);
        var total = await ordered.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var page = request.Page.Value;
        var ids = await ordered.Skip((page - 1) * RejectReasonList.PerPage).Take(RejectReasonList.PerPage).Select(r => r.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return await PageAsync(ids, total, RejectReasonList.PerPage, page, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<RejectReasonPage> Handle(FindRejectReason request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.RejectReasons.AnyAsync(r => r.Id == request.Id, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        return await PageAsync([request.Id], 1, 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<RejectReasonPage?> Handle(SaveRejectReason request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;

        // The FormRequest validates before the controller's findOrFail (missing id → 404 after a valid body).
        await LaravelValidator.ValidateAsync(input, Rules(request.Id is not null), request.Locale, cancellationToken,
            exists: async (_, value, _, ct) => long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var category)
                                               && await db.Categories.AnyAsync(c => c.Id == category, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        RejectReason reason;
        if (request.Id is { } id)
        {
            reason = await db.RejectReasons.Include(r => r.Translations).FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            reason = new RejectReason();
            db.RejectReasons.Add(reason);
        }

        // validated() holds only the attributes that were sent; null clears type/category/desc.
        if (input.Has("type"))
        {
            reason.Type = input.Value("type") is { } type ? PhpInput.Text(type) : null;
        }

        if (input.Has("category_id"))
        {
            reason.CategoryId = input.Value("category_id") is { } category ? long.Parse(PhpInput.Text(category).Trim(), CultureInfo.InvariantCulture) : null;
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            if (!input.Has($"{locale}.name") && !input.Has($"{locale}.desc"))
            {
                continue;
            }

            var translation = reason.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                reason.Translations.Add(translation = new RejectReasonTranslation { Locale = locale });
            }

            if (input.Has($"{locale}.name"))
            {
                translation.Name = (string?)input.Value($"{locale}.name");
            }

            if (input.Has($"{locale}.desc"))
            {
                translation.Desc = (string?)input.Value($"{locale}.desc");
            }

            // reject_reason_translations.name is NOT NULL in Laravel: the write fails (500 there, the fail body here).
            if (translation.Name is null)
            {
                return null;
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await PageAsync([reason.Id], 1, 1, 1, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Unit> Handle(DestroyRejectReason request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reason = await db.RejectReasons.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Orders.Where(o => o.RejectReasonId == reason.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.RejectReasonId, (long?)null), cancellationToken).ConfigureAwait(false);
        db.RejectReasons.Remove(reason);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    private async Task<RejectReasonPage> PageAsync(IReadOnlyList<long> ids, long total, int perPage, int page, CancellationToken cancellationToken)
    {
        var catalog = await CategoryCatalog.LoadAsync(db, cancellationToken).ConfigureAwait(false);
        var reasons = await db.RejectReasons.AsNoTracking().Include(r => r.Translations).Where(r => ids.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, cancellationToken).ConfigureAwait(false);
        var items = ids.Select(id => reasons[id]).Select(r => new RejectReasonDetail(r.Id, r.Type, r.CategoryId, r.CreatedAt,
            r.Translations.ToDictionary(t => t.Locale, t => new RejectReasonText(t.Name, t.Desc), StringComparer.Ordinal))).ToList();
        return new RejectReasonPage(catalog, items, total, perPage, page);
    }
}
