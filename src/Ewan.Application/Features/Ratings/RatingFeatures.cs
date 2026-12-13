using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Features.Products;
using Ewan.Application.Persistence;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Ratings;

/// <summary>
/// A rating with what its resources print: the rater and the store (null once deleted), the rate title, the rated listing
/// (with its product; the variant cannot be deleted under a rating) and, for the dashboard, the order's <c>SimpleOrderResource</c> data.
/// </summary>
public sealed record RatingView(Rating Rating, User? User, User? Provider, RateTitle? Title, ListingView Listing, ClientOrderSummary? Order);

/// <summary><c>GET client/rates/{provider_product_detail_id}</c>: the variant's ratings, newest first, and their star counts.</summary>
public sealed record ListVariantRatings(string VariantId) : IRequest<VariantRatings>;

/// <summary>The ratings and each one's rate (for the average and the star shares).</summary>
public sealed record VariantRatings(IReadOnlyList<RatingView> Ratings, IReadOnlyList<decimal> Rates);

/// <summary><c>POST client/rates</c>: rate a line of the token user's order (a repeat replaces the earlier rating, decision 2).</summary>
public sealed record StoreRating(IValidationData Body, long UserId, string Locale) : IRequest<RatingStored>;

/// <summary>The stored rating and whether it is new (G-02 decision 4: only a new rating notifies the store).</summary>
public sealed record RatingStored(RatingView View, bool Created);

/// <summary><c>GET client/rates/show/{rate_id}</c>: one of the token user's ratings.</summary>
public sealed record ShowRating(string Id, long UserId) : IRequest<RatingView>;

/// <summary><c>GET client/my_rates</c> (the user's ratings) and <c>GET provider/my_rates</c> (ratings of the store's orders).</summary>
public sealed record ListOwnRatings(long UserId, bool AsProvider) : IRequest<IReadOnlyList<RatingView>>;

/// <summary>
/// <c>GET dashboard/rates</c>: newest first, 15 a page; <c>from_date</c> alone filters up to today. G-02 decision 2:
/// <paramref name="Stars"/> (null when <c>rate</c> is not sent) keeps the ratings whose whole star is one of them.
/// </summary>
public sealed record ListDashboardRatings(string? FromDate, string? ToDate, int Page, IReadOnlyList<int>? Stars) : IRequest<DashboardRatingsPage>;

/// <summary>G-02 decision 3: the date window's ratings before the star filter; <c>Counts[n - 1]</c> is star <c>n</c>.</summary>
public sealed record RatingSummary(long Total, decimal Average, IReadOnlyList<long> Counts);

public sealed record DashboardRatingsPage(IReadOnlyList<RatingView> Ratings, long Total, int Page, RatingSummary Summary);

/// <summary><c>GET dashboard/rates/{rate}</c>.</summary>
public sealed record ShowDashboardRating(string Id) : IRequest<RatingView>;

/// <summary><c>DELETE dashboard/rates/{rate}</c>: the rating goes and its variant's average is recomputed (decision 4).</summary>
public sealed record DeleteDashboardRating(string Id) : IRequest;

/// <summary>S-048 ratings (<c>provider_product_rates</c>).</summary>
public sealed class RatingHandlers(IAppDb db, LaravelUploads uploads, TimeProvider clock) :
    IRequestHandler<ListVariantRatings, VariantRatings>,
    IRequestHandler<StoreRating, RatingStored>,
    IRequestHandler<ShowRating, RatingView>,
    IRequestHandler<ListOwnRatings, IReadOnlyList<RatingView>>,
    IRequestHandler<ListDashboardRatings, DashboardRatingsPage>,
    IRequestHandler<ShowDashboardRating, RatingView>,
    IRequestHandler<DeleteDashboardRating>
{
    public const int PerPage = 15;

    /// <summary>G-02 decision 2: a rating's star is its whole part (<c>FLOOR(rate)</c>: n ≤ rate &lt; n + 1), for the filter and the counts.</summary>
    private static readonly Expression<Func<Rating, long>> Star = r => (long)Math.Floor(r.Rate);

    public async ValueTask<VariantRatings> Handle(ListVariantRatings request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var variantId = Key(request.VariantId);
        var ratings = await Newest(db.Ratings.AsNoTracking().Include(r => r.Images.OrderBy(i => i.Id)).Where(r => r.ProviderListingVariantId == variantId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new VariantRatings(await ViewsAsync(ratings, false, cancellationToken).ConfigureAwait(false), ratings.Select(r => r.Rate).ToList());
    }

    public async ValueTask<RatingStored> Handle(StoreRating request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var userId = request.UserId;

        // Decision 1: the order must be the user's own and the variant one of its lines (Laravel checked neither).
        var orderId = PhpInput.IntVal(body.Value("order_id"));
        await LaravelValidator.ValidateAsync(body,
            [new("order_id", "required|exists:orders,id"), new("provider_product_detail_id", "required|exists:provider_product_details,id"),
             new("rate_title_id", "nullable|exists:rate_titles,id"), new("rate", "required|numeric|min:1|max:5"), new("images", "nullable|array|min:1"),
             new("images.*", "nullable|image|mimes:jpeg,png,jpg,gif"), new("emoji", "nullable|numeric|integer|min:1|max:5"), new("review", "nullable|string|between:2,250")],
            request.Locale, cancellationToken, exists: (attribute, value, _, ct) =>
            {
                var key = PhpInput.IntVal(value);
                return attribute switch
                {
                    "order_id" => db.Orders.AnyAsync(o => o.Id == key && o.UserId == userId, ct),
                    "provider_product_detail_id" => db.OrderItems.AnyAsync(i => i.ProviderListingVariantId == key && i.OrderId == orderId, ct),
                    _ => db.RateTitles.AnyAsync(t => t.Id == key, ct),
                };
            }).ConfigureAwait(false);

        var variantId = PhpInput.IntVal(body.Value("provider_product_detail_id"));
        var providerId = await db.Orders.Where(o => o.Id == orderId).Select(o => o.ProviderUserId).FirstAsync(cancellationToken).ConfigureAwait(false);

        // Decision 2: one rating per order line and user — a repeat replaces it (Laravel added rows that skewed the average).
        var rating = await db.Ratings.Include(r => r.Images.OrderBy(i => i.Id))
            .FirstOrDefaultAsync(r => r.OrderId == orderId && r.ProviderListingVariantId == variantId && r.UserId == userId, cancellationToken).ConfigureAwait(false);
        var created = rating is null;
        if (rating is null)
        {
            rating = new Rating { OrderId = orderId, ProviderListingVariantId = variantId, UserId = userId };
            db.Ratings.Add(rating);
        }

        rating.ProviderUserId = providerId;
        rating.RateTitleId = body.Value("rate_title_id") is { } title ? PhpInput.IntVal(title) : null;
        rating.Rate = (decimal)PhpInput.Number(body.Value("rate"));
        rating.Emoji = body.Value("emoji") is { } emoji ? (int)PhpInput.IntVal(emoji) : null;
        rating.Review = body.Value("review") is { } review ? PhpInput.Text(review) : null;
        if (body.Value("images") is IDictionary images)
        {
            // A repeat with new images replaces the earlier ones (decision 2).
            db.RatingImages.RemoveRange(rating.Images);
            rating.Images.Clear();
            foreach (var file in uploads.UploadImages(images.Values.OfType<UploadedFileContent>(), "provider_product_rates"))
            {
                rating.Images.Add(new RatingImage { File = file });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AverageAsync(variantId, cancellationToken).ConfigureAwait(false);
        return new RatingStored((await ViewsAsync([rating], false, cancellationToken).ConfigureAwait(false))[0], created);
    }

    public async ValueTask<RatingView> Handle(ShowRating request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (key, userId) = (Key(request.Id), request.UserId);
        var rating = await db.Ratings.AsNoTracking().Include(r => r.Images.OrderBy(i => i.Id)).FirstOrDefaultAsync(r => r.Id == key && r.UserId == userId, cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return (await ViewsAsync([rating], false, cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<IReadOnlyList<RatingView>> Handle(ListOwnRatings request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        var query = request.AsProvider ? db.Ratings.Where(r => r.ProviderUserId == userId) : db.Ratings.Where(r => r.UserId == userId);
        var ratings = await Newest(query.AsNoTracking().Include(r => r.Images.OrderBy(i => i.Id))).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ViewsAsync(ratings, false, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardRatingsPage> Handle(ListDashboardRatings request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Ratings.AsNoTracking();
        if (PhpInput.Truthy(request.FromDate))
        {
            // whereDate(created_at) between from_date and to_date ?? today, in Riyadh days (S-044's window).
            var window = OrderQueries.Window(clock, request.FromDate!, request.ToDate);
            query = window is { } w ? query.Where(x => x.CreatedAt >= w.Start && x.CreatedAt < w.End) : query.Where(x => false);
        }

        // Decision 3: the summary is the window's, before the star filter, so every tab keeps its figure.
        var summary = await SummaryAsync(query, cancellationToken).ConfigureAwait(false);
        if (request.Stars is { } stars)
        {
            query = query.Where(StarIn(stars.Select(n => (long)n).ToList()));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var ratings = await Newest(query.Include(r => r.Images.OrderBy(i => i.Id))).Skip((request.Page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DashboardRatingsPage(await ViewsAsync(ratings, true, cancellationToken).ConfigureAwait(false), total, request.Page, summary);
    }

    public async ValueTask<RatingView> Handle(ShowDashboardRating request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = Key(request.Id);
        var rating = await db.Ratings.AsNoTracking().Include(r => r.Images.OrderBy(i => i.Id)).FirstOrDefaultAsync(r => r.Id == key, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return (await ViewsAsync([rating], true, cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<Unit> Handle(DeleteDashboardRating request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = Key(request.Id);
        var rating = await db.Ratings.Include(r => r.Images.OrderBy(i => i.Id)).FirstOrDefaultAsync(r => r.Id == key, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        db.Ratings.Remove(rating);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AverageAsync(rating.ProviderListingVariantId, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary>The variant's <c>rate_avg</c>: the average of its ratings (0 when none is left), at the column's two decimals.</summary>
    private async Task AverageAsync(long variantId, CancellationToken cancellationToken)
    {
        var average = await db.Ratings.Where(r => r.ProviderListingVariantId == variantId).Select(r => (decimal?)r.Rate).AverageAsync(cancellationToken).ConfigureAwait(false) ?? 0;
        var stored = Math.Round(average, 2, MidpointRounding.AwayFromZero);
        await db.ProviderListingVariants.Where(v => v.Id == variantId).ExecuteUpdateAsync(s => s.SetProperty(v => v.RateAvg, stored), cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>FLOOR(rate) IN (stars)</c>; an empty list matches nothing.</summary>
    private static Expression<Func<Rating, bool>> StarIn(List<long> stars) => Expression.Lambda<Func<Rating, bool>>(
        Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(long)], Expression.Constant(stars), Star.Body), Star.Parameters);

    /// <summary>Decision 3: the window's total, average (two decimals, away from zero; 0 when it has none) and count per star.</summary>
    private static async Task<RatingSummary> SummaryAsync(IQueryable<Rating> query, CancellationToken cancellationToken)
    {
        var stars = await query.GroupBy(Star).Select(g => new { Star = g.Key, Count = g.LongCount(), Sum = g.Sum(r => r.Rate) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var total = stars.Sum(s => s.Count);
        var average = total == 0 ? 0 : Math.Round(stars.Sum(s => s.Sum) / total, 2, MidpointRounding.AwayFromZero);
        return new RatingSummary(total, average, Enumerable.Range(1, 5).Select(n => stars.Where(s => s.Star == n).Sum(s => s.Count)).ToList());
    }

    /// <summary><c>latest()</c>: newest first; same-second rows by id.</summary>
    private static IQueryable<Rating> Newest(IQueryable<Rating> query) => query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id);

    private static long Key(string id) => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;

    private async Task<IReadOnlyList<RatingView>> ViewsAsync(IReadOnlyList<Rating> ratings, bool withOrder, CancellationToken cancellationToken)
    {
        var userIds = ratings.SelectMany(r => new[] { r.UserId, r.ProviderUserId }).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken).ConfigureAwait(false);
        var titleIds = ratings.Select(r => r.RateTitleId).OfType<long>().Distinct().ToList();
        var titles = await db.RateTitles.AsNoTracking().Include(t => t.Translations).Where(t => titleIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken)
            .ConfigureAwait(false);
        var variantIds = ratings.Select(r => r.ProviderListingVariantId).Distinct().ToList();
        var listingOf = await db.ProviderListingVariants.AsNoTracking().Where(v => variantIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.ProviderListingId, cancellationToken)
            .ConfigureAwait(false);
        var listings = (await ProductLoader.ListingsAsync(db, listingOf.Values.Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(l => l.Id);
        var orders = new Dictionary<long, ClientOrderSummary>();
        if (withOrder)
        {
            var orderIds = ratings.Select(r => r.OrderId).Distinct().ToList();
            var rows = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
            orders = (await ClientOrderHandlers.SummariesAsync(db, rows, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Order.Id);
        }

        return ratings.Select(r => new RatingView(r, users.GetValueOrDefault(r.UserId), users.GetValueOrDefault(r.ProviderUserId),
            r.RateTitleId is { } t ? titles.GetValueOrDefault(t) : null, listings[listingOf[r.ProviderListingVariantId]], orders.GetValueOrDefault(r.OrderId)))
            .ToList();
    }
}
