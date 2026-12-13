using Ewan.Application.Errors;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Ratings;

/// <summary>A rate title: <c>title</c> per locale.</summary>
public sealed record RateTitleDetail(long Id, DateTime CreatedAt, IReadOnlyDictionary<string, string?> Titles);

public sealed record RateTitlePage(IReadOnlyList<RateTitleDetail> Items, long Total, int PerPage, int Page);

/// <summary>
/// Index: <c>RateTitle::latest()-&gt;paginate()</c>; G-04 (C13): an optional <c>keyword</c> matches the title in any locale
/// (as the color list).
/// </summary>
public sealed record RateTitleList(string? Keyword, int Page) : IRequest<RateTitlePage>
{
    public const int PerPage = 15;
}

public sealed record FindRateTitle(long Id) : IRequest<RateTitleDetail>;

/// <summary>Store/update. Null = the 422 fail body (update's <c>findOrFail</c> runs inside Laravel's try).</summary>
public sealed record SaveRateTitle(long? Id, IValidationData Input, string Locale) : IRequest<RateTitleDetail?>;

/// <summary>Hard delete; translations cascade and ratings keep a null title (Laravel's ON DELETE SET NULL).</summary>
public sealed record DestroyRateTitle(long Id) : IRequest;

public sealed class RateTitleHandlers(IAppDb db) :
    IRequestHandler<RateTitleList, RateTitlePage>,
    IRequestHandler<FindRateTitle, RateTitleDetail>,
    IRequestHandler<SaveRateTitle, RateTitleDetail?>,
    IRequestHandler<DestroyRateTitle>
{
    /// <summary>RateTitleRequest::rules() (same on store and update).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules() =>
        CountryCommandHandlers.Locales.Select(locale => new KeyValuePair<string, string>($"{locale}.title", "required|string|between:2,45")).ToList();

    public async ValueTask<RateTitlePage> Handle(RateTitleList request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.RateTitles.AsNoTracking();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(r => r.Translations.Any(t => t.Name!.Contains(keyword)));
        }

        query = query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.Skip((request.Page - 1) * RateTitleList.PerPage).Take(RateTitleList.PerPage).Include(r => r.Translations)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new RateTitlePage(items.Select(Detail).ToList(), total, RateTitleList.PerPage, request.Page);
    }

    public async ValueTask<RateTitleDetail> Handle(FindRateTitle request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var title = await db.RateTitles.AsNoTracking().Include(r => r.Translations).FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return Detail(title);
    }

    public async ValueTask<RateTitleDetail?> Handle(SaveRateTitle request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The FormRequest validates before the controller looks the row up.
        await LaravelValidator.ValidateAsync(request.Input, Rules(), request.Locale, cancellationToken).ConfigureAwait(false);
        RateTitle title;
        if (request.Id is { } id)
        {
            var found = await db.RateTitles.Include(r => r.Translations).FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                return null;
            }

            title = found;
        }
        else
        {
            title = new RateTitle();
            db.RateTitles.Add(title);
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var translation = title.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                title.Translations.Add(translation = new RateTitleTranslation { Locale = locale });
            }

            translation.Name = (string?)request.Input.Value($"{locale}.title");
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Detail(title);
    }

    public async ValueTask<Unit> Handle(DestroyRateTitle request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var title = await db.RateTitles.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Ratings.Where(r => r.RateTitleId == title.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RateTitleId, (long?)null), cancellationToken).ConfigureAwait(false);
        db.RateTitles.Remove(title);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    private static RateTitleDetail Detail(RateTitle title) =>
        new(title.Id, title.CreatedAt, title.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal));
}
