using Ewan.Application.Features.Coupons;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Home;

/// <summary>One dashboard statistic: its <c>dashboard.statistics</c> key, the panel route (null for earnings) and the value.</summary>
public sealed record StatisticRow(string Key, string? Route, decimal? Value);

/// <summary>
/// <c>GET dashboard/statistics</c> (Laravel <c>Dashboard/Home/HomeController@index</c>): 14 counts then 4 earnings, in Laravel's
/// order. Users are counted with soft-deleted rows (Laravel's <c>User</c> has no soft deletes); products without (its scope
/// applies). Earnings are <c>SUM(app_price)</c> of finished orders: <c>daily</c> = created at the current second (Laravel's
/// <c>where('created_at', now())</c>), <c>weekly</c> = the previous Monday–Sunday week, <c>monthly</c> = the previous month
/// as Carbon's <c>subMonth()</c> finds it, <c>yearly</c> = the last 365 days; null without orders.
/// </summary>
public sealed record DashboardStatistics : IRequest<IReadOnlyList<StatisticRow>>;

/// <summary>The provider's home: up to 8 product images (one per own product), its listed variants and its wallet balance.</summary>
public sealed record ProviderHome(long UserId) : IRequest<ProviderHomeView>;

public sealed record ProviderHomeView(IReadOnlyList<ProductImage> Images, int ListedVariants, decimal? Balance);

/// <summary>Carbon's period bounds in Riyadh time, returned as UTC <c>[from, to)</c>.</summary>
public static class LaravelPeriods
{
    /// <summary><c>now()-&gt;subWeek()-&gt;startOfWeek() … endOfWeek()</c>: the Monday–Sunday week before this one.</summary>
    public static (DateTime From, DateTime To) PreviousWeek(DateTime riyadhNow)
    {
        var lastWeek = riyadhNow.Date.AddDays(-7);
        var monday = lastWeek.AddDays(-(((int)lastWeek.DayOfWeek + 6) % 7));
        return (Utc(monday), Utc(monday.AddDays(7)));
    }

    /// <summary>
    /// <c>now()-&gt;subMonth()-&gt;startOfMonth() … endOfMonth()</c>. Carbon's <c>subMonth()</c> overflows: 31 March less a month
    /// is "31 February" = 3 March, so on such days the period is the current month (reproduced).
    /// </summary>
    public static (DateTime From, DateTime To) PreviousMonth(DateTime riyadhNow)
    {
        var landed = new DateTime(riyadhNow.Year, riyadhNow.Month, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMonths(-1).AddDays(riyadhNow.Day - 1);
        var start = new DateTime(landed.Year, landed.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return (Utc(start), Utc(start.AddMonths(1)));
    }

    /// <summary>Q-06 (DEC-S053-2): today in Riyadh, <c>[start of day, start of tomorrow)</c>.</summary>
    public static (DateTime From, DateTime To) Today(DateTime riyadhNow) => (Utc(riyadhNow.Date), Utc(riyadhNow.Date.AddDays(1)));

    public static DateTime Riyadh(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), CouponHandlers.Riyadh);

    private static DateTime Utc(DateTime riyadhLocal) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(riyadhLocal, DateTimeKind.Unspecified), CouponHandlers.Riyadh);
}

public sealed class HomeHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<DashboardStatistics, IReadOnlyList<StatisticRow>>,
    IRequestHandler<ProviderHome, ProviderHomeView>
{
    private const string OrdersRoute = "/orders/show-all?status=";

    private static readonly (string Key, string Status)[] OrderRows =
    [
        // Q-06 (QC F318): orders that left the store were counted nowhere.
        ("new_orders", "pending"), ("accepted_orders", "preparing"), ("exit_from_the_store_orders", "exit_from_the_store"),
        ("in_the_way_orders", "in_the_way"), ("delivered_orders", "delivered"),
        ("finished_orders", "finished"), ("client_cancel_orders", "client_cancel"), ("provider_cancel_orders", "provider_cancel"),
        ("provider_reject_orders", "provider_reject"),
    ];

    public async ValueTask<IReadOnlyList<StatisticRow>> Handle(DashboardStatistics request, CancellationToken cancellationToken)
    {
        var users = db.Users.IgnoreQueryFilters();
        var clients = users.Where(u => u.AccountType == AccountTypes.Client);
        var providers = users.Where(u => u.AccountType == AccountTypes.Provider);
        var statuses = await db.Orders.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken).ConfigureAwait(false);
        var rows = new List<StatisticRow>
        {
            new("clients", "/users/show-all", await clients.CountAsync(cancellationToken).ConfigureAwait(false)),
            new("active_clients", "/users/show-all?status=active", await clients.CountAsync(u => u.IsActive, cancellationToken).ConfigureAwait(false)),
            new("providers", "/providers/show-all", await providers.CountAsync(cancellationToken).ConfigureAwait(false)),
            new("active_providers", "/providers/show-all?status=active", await providers.CountAsync(u => u.IsActive, cancellationToken).ConfigureAwait(false)),
            new("products", "/products/show-all",
                await db.Products.CountAsync(p => p.IsActive && p.RevisionOfProductId == null, cancellationToken).ConfigureAwait(false)),
        };
        rows.AddRange(OrderRows.Select(r => new StatisticRow(r.Key, OrdersRoute + r.Status, statuses.GetValueOrDefault(r.Status))));
        rows.Add(new("returned_orders", OrdersRoute + "returned_orders",
            await db.Orders.CountAsync(o => db.Returns.Any(r => r.OrderId == o.Id), cancellationToken).ConfigureAwait(false)));

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var second = nowUtc.AddTicks(-(nowUtc.Ticks % TimeSpan.TicksPerSecond));
        var riyadhNow = LaravelPeriods.Riyadh(nowUtc);
        var week = LaravelPeriods.PreviousWeek(riyadhNow);
        var month = LaravelPeriods.PreviousMonth(riyadhNow);
        // Q-06 (DEC-S053-2): Laravel compared created_at with the current second, so the day's earnings were always empty.
        var today = LaravelPeriods.Today(riyadhNow);
        rows.Add(new("daily", null, await EarningsAsync(today.From, today.To, cancellationToken).ConfigureAwait(false)));
        rows.Add(new("weekly", null, await EarningsAsync(week.From, week.To, cancellationToken).ConfigureAwait(false)));
        rows.Add(new("monthly", null, await EarningsAsync(month.From, month.To, cancellationToken).ConfigureAwait(false)));
        rows.Add(new("yearly", null, await EarningsAsync(second.AddDays(-365), DateTime.MaxValue, cancellationToken).ConfigureAwait(false)));
        return rows;
    }

    public async ValueTask<ProviderHomeView> Handle(ProviderHome request, CancellationToken cancellationToken)
    {
        // Laravel: product_media of the provider's products, GROUP BY product_id (non-strict MySQL keeps each product's first
        // row), latest first, 8. Revisions are .NET-only rows (Laravel edits a product in place) and are left out.
        var own = db.ProductImages.Where(i => db.Products.Any(p => p.Id == i.ProductId && p.OwnerProviderUserId == request.UserId && p.RevisionOfProductId == null));
        var firsts = own.GroupBy(i => i.ProductId).Select(g => g.Min(i => i.Id));
        var images = await db.ProductImages.Where(i => firsts.Contains(i.Id)).OrderByDescending(i => i.CreatedAt).ThenBy(i => i.ProductId).Take(8)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var listed = await db.ProviderListingVariants
            .CountAsync(v => db.ProviderListings.Any(l => l.Id == v.ProviderListingId && l.ProviderUserId == request.UserId), cancellationToken).ConfigureAwait(false);
        var balance = await db.Wallets.Where(w => w.UserId == request.UserId).Select(w => (decimal?)w.Balance)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new ProviderHomeView(images, listed, balance);
    }

    /// <summary><c>SUM(app_price)</c> of finished orders created in <c>[from, to)</c>; null when there are none (SQL's SUM of nothing).</summary>
    private Task<decimal?> EarningsAsync(DateTime from, DateTime to, CancellationToken cancellationToken) =>
        db.Orders.Where(o => o.Status == "finished" && o.CreatedAt >= from && o.CreatedAt < to)
            .GroupBy(o => 1).Select(g => (decimal?)g.Sum(o => o.AppPrice)).FirstOrDefaultAsync(cancellationToken);
}
