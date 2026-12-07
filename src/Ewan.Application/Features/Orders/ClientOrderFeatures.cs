using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Coupons;
using Ewan.Application.Features.Products;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>The order list filters of the client and dashboard routes (query strings, null when absent).</summary>
public sealed record OrderFilter(string? FromDate, string? ToDate, string? Status, string? ProviderId, string? PayType, string? UserId, int Page)
{
    public const int PerPage = 15;
}

/// <summary><c>GET client/orders</c>: the token user's orders, newest first, 15 a page.</summary>
public sealed record ListClientOrders(long UserId, OrderFilter Filter) : IRequest<IReadOnlyList<ClientOrderSummary>>;

/// <summary>A <c>SimpleOrderResource</c> row: the order and the first image of each line's product (decision 9).</summary>
public sealed record ClientOrderSummary(Order Order, IReadOnlyList<ProductImageView> Media);

/// <summary><c>GET client/orders/{id}</c>: the token user's order alone (decision 3).</summary>
public sealed record ShowClientOrder(string Id, long UserId) : IRequest<ClientOrderView>;

/// <summary><c>POST client/orders/cancel_order/{order_id}</c> (ChangeStatusRequest) by the token user.</summary>
public sealed record CancelClientOrder(string OrderId, IValidationData Body, long UserId, string Locale) : IRequest<CancelOutcome>;

/// <summary>
/// The cancelled order (null: a valid status other than <c>client_cancel</c>, Laravel's <c>fail</c>), the client to name and
/// the provider's locale for the push.
/// </summary>
public sealed record CancelOutcome(ClientOrderView? View, User? Client = null, string ProviderLocale = "en");

/// <summary><c>GET dashboard/client_orders/{id}</c>: a user's orders as client <c>OrderResource</c>s, with the <c>profit</c>.</summary>
public sealed record DashboardClientOrders(string ClientId, OrderFilter Filter, long ViewerId) : IRequest<DashboardOrderPage>;

public sealed record DashboardOrderPage(IReadOnlyList<ClientOrderView> Orders, long Total, int Page, decimal Profit);

/// <summary>origin/release <c>Api/Client/Order/OrderController@index|show|changeStatus</c> and <c>Dashboard/Client/ClientController@clientOrders</c> (S-044).</summary>
public sealed class ClientOrderHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<ListClientOrders, IReadOnlyList<ClientOrderSummary>>,
    IRequestHandler<ShowClientOrder, ClientOrderView>,
    IRequestHandler<CancelClientOrder, CancelOutcome>,
    IRequestHandler<DashboardClientOrders, DashboardOrderPage>
{
    private const string Statuses = "preparing,exit_from_the_store,provider_reject,in_the_way,provider_cancel,client_cancel,delivered,finished";
    private static readonly string[] Cancelled = ["client_cancel", "provider_cancel", "provider_reject"];

    // The request's reason list misspells 'provider_cancel ' (trailing space): only these two require a reason.
    private static readonly string[] NeedReason = ["provider_reject", "client_cancel"];

    public async ValueTask<IReadOnlyList<ClientOrderSummary>> Handle(ListClientOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = request.Filter;
        var userId = request.UserId;
        var query = Dated(db.Orders.AsNoTracking().Where(o => o.UserId == userId), f);
        query = !PhpInput.Truthy(f.Status) ? query : f.Status switch
        {
            "canceled" => query.Where(o => Cancelled.Contains(o.Status)),
            "returned" => query.Where(o => db.Returns.Any(r => r.OrderId == o.Id)),
            _ => Exact(query, f.Status!),
        };
        var orders = await Page(Provider(query, f), f.Page).ToListAsync(cancellationToken).ConfigureAwait(false);

        // Each line's product (a gone product adds nothing), then that product's first image by id.
        var ids = orders.Select(o => o.Id).ToList();
        var lines = await db.OrderItems.AsNoTracking().Where(i => ids.Contains(i.OrderId)).OrderBy(i => i.Id)
            .Join(db.ProviderListingVariants, i => i.ProviderListingVariantId, v => v.Id, (i, v) => new { i.OrderId, v.ProviderListingId })
            .Join(db.ProviderListings, x => x.ProviderListingId, l => l.Id, (x, l) => new { x.OrderId, l.ProductId })
            .Join(db.Products, x => x.ProductId, p => p.Id, (x, p) => new { x.OrderId, x.ProductId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var first = (await db.ProductImages.AsNoTracking().Where(i => productIds.Contains(i.ProductId)).OrderBy(i => i.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.First());
        return orders.Select(o => new ClientOrderSummary(o, lines.Where(l => l.OrderId == o.Id && first.ContainsKey(l.ProductId))
            .Select(l => first[l.ProductId])
            .Select(i => new ProductImageView(i.Id, i.ProductId, i.ProductVariantId, i.Option, i.File)).ToList())).ToList();
    }

    public async ValueTask<ClientOrderView> Handle(ShowClientOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (key, userId) = (Key(request.Id), request.UserId);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == key && o.UserId == userId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return await ClientOrderLoader.LoadAsync(db, [order], request.UserId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<CancelOutcome> Handle(CancelClientOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var status = body.Value("status");
        KeyValuePair<string, string>[] rules = NeedReason.Contains(status as string)
            ?
            [
                new("status", "required|in:" + Statuses), new("rejected_reason", "required_without:reject_reason_id|string|max:225|min:2"),
                new("reject_reason_id", "required_without:rejected_reason|numeric|exists:reject_reasons,id"),
            ]
            : [new("status", "required|in:" + Statuses)];
        await LaravelValidator.ValidateAsync(body, rules, request.Locale, cancellationToken,
            exists: (_, value, _, ct) => db.RejectReasons.AnyAsync(r => r.Id == PhpInput.IntVal(value), ct)).ConfigureAwait(false);
        if (status as string != "client_cancel")
        {
            return new CancelOutcome(null);
        }

        var userId = request.UserId;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // Decision 5: only the user's pending order is cancelled — conditionally, so a provider's concurrent change wins (404).
        var orderId = Key(request.OrderId);
        var reasonId = body.Value("reject_reason_id") is { } rawId ? PhpInput.IntVal(rawId) : (long?)null;
        var reason = body.Value("rejected_reason") is string text ? text : null;
        if (await db.Orders.Where(o => o.Id == orderId && o.UserId == userId && o.Status == "pending")
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, "client_cancel").SetProperty(o => o.RejectReasonId, reasonId).SetProperty(o => o.RejectReason, reason),
                    cancellationToken).ConfigureAwait(false) == 0)
        {
            throw new ModelNotFoundException();
        }

        db.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = orderId, Status = "client_cancel", ChangedByUserId = userId });

        // The stock goes back to the listing variant and its product variant (decision 5).
        var items = await db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var item in items)
        {
            var (variantId, quantity) = (item.ProviderListingVariantId, item.Quantity);
            await db.ProviderListingVariants.Where(v => v.Id == variantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity + quantity), cancellationToken).ConfigureAwait(false);
            var productVariantId = await db.ProviderListingVariants.Where(v => v.Id == variantId).Select(v => v.ProductVariantId)
                .FirstAsync(cancellationToken).ConfigureAwait(false);
            await db.ProductVariants.IgnoreQueryFilters().Where(v => v.Id == productVariantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity + quantity), cancellationToken).ConfigureAwait(false);
        }

        await RefundAsync(orderId, userId, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var cancelled = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId, cancellationToken).ConfigureAwait(false);
        var client = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        var providerLocale = await db.Users.IgnoreQueryFilters().Where(u => u.Id == cancelled.ProviderUserId).Select(u => u.Locale).FirstAsync(cancellationToken)
            .ConfigureAwait(false);
        return new CancelOutcome(await ClientOrderLoader.LoadAsync(db, [cancelled], userId, cancellationToken).ConfigureAwait(false), client, providerLocale);
    }

    public async ValueTask<DashboardOrderPage> Handle(DashboardClientOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.ClientId);
        if (!await db.Users.AnyAsync(u => u.Id == key, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        var f = request.Filter;
        var query = Dated(db.Orders.AsNoTracking().Where(o => o.UserId == key), f);
        if (PhpInput.Truthy(f.PayType))
        {
            var payType = f.PayType;
            query = query.Where(o => o.PayType == payType);
        }

        if (PhpInput.Truthy(f.Status))
        {
            query = Exact(query, f.Status!);
        }

        if (PhpInput.Truthy(f.UserId))
        {
            var userId = PhpInput.IntVal(f.UserId!);
            query = query.Where(o => o.UserId == userId);
        }

        query = Provider(query, f);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var orders = await Page(query, f.Page).ToListAsync(cancellationToken).ConfigureAwait(false);
        var views = new List<ClientOrderView>();
        foreach (var order in orders)
        {
            views.Add(await ClientOrderLoader.LoadAsync(db, [order], request.ViewerId, cancellationToken).ConfigureAwait(false));
        }

        // Decision 8: the profit is every order's app price, whatever the filters.
        var profit = await db.Orders.Where(o => o.UserId == key).SumAsync(o => o.AppPrice, cancellationToken).ConfigureAwait(false);
        return new DashboardOrderPage(views, total, f.Page, profit);
    }

    /// <summary>
    /// Decision 4 (R-01 §7.6/§8.4): every captured allocation of the order not yet refunded is refunded to the client's wallet
    /// as a <c>charge</c>; nothing was captured, nothing is credited.
    /// </summary>
    private async Task RefundAsync(long orderId, long userId, CancellationToken cancellationToken)
    {
        var allocations = await db.PaymentAllocations.AsNoTracking().Where(a => a.OrderId == orderId)
            .Join(db.Payments.Where(p => p.Status == "captured"), a => a.PaymentId, p => p.Id, (a, p) => a)
            .Where(a => !db.Refunds.Any(r => r.PaymentAllocationId == a.Id))
            .OrderBy(a => a.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (allocations.Count == 0)
        {
            return;
        }

        var wallet = await db.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken).ConfigureAwait(false);
        if (wallet is null)
        {
            wallet = new Wallet { UserId = userId };
            db.Wallets.Add(wallet);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var walletId = wallet.Id;
        foreach (var allocation in allocations)
        {
            // An atomic credit: a concurrent wallet movement is never overwritten.
            var amount = allocation.Amount;
            await db.Wallets.Where(w => w.Id == walletId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance + amount), cancellationToken)
                .ConfigureAwait(false);
            var after = await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
            db.Refunds.Add(new Refund
            {
                PaymentId = allocation.PaymentId,
                PaymentAllocationId = allocation.Id,
                OrderId = orderId,
                Amount = amount,
                Reason = "client_cancel",
                Status = "succeeded",
                OperationKey = string.Create(CultureInfo.InvariantCulture, $"cancel:{orderId}:{allocation.Id}"),
            });
            db.WalletTransactions.Add(new WalletTransaction
            {
                UserId = userId,
                WalletId = walletId,
                Type = "charge",
                BalanceBefore = after - amount,
                BalanceAfter = after,
                Amount = amount,
                OrderId = orderId,
                PaymentId = allocation.PaymentId,
            });
        }
    }

    /// <summary>A route id; a non-numeric one finds nothing (Laravel's <c>firstOrFail</c> 404).</summary>
    private static long Key(string id) => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;

    private static IQueryable<Order> Exact(IQueryable<Order> query, string status) => query.Where(o => o.Status == status);

    private static IQueryable<Order> Provider(IQueryable<Order> query, OrderFilter f)
    {
        if (!PhpInput.Truthy(f.ProviderId))
        {
            return query;
        }

        var providerId = PhpInput.IntVal(f.ProviderId!);
        return query.Where(o => o.ProviderUserId == providerId);
    }

    /// <summary>
    /// <c>whereDate(created_at) &gt;= from_date</c> and <c>&lt;= to_date ?? today</c>, in Riyadh days. MySQL reads an unreadable
    /// date as <c>0000-00-00</c>: as <c>from_date</c> it bounds nothing, as <c>to_date</c> it matches nothing (decision 2).
    /// </summary>
    private IQueryable<Order> Dated(IQueryable<Order> query, OrderFilter f)
    {
        if (!PhpInput.Truthy(f.FromDate))
        {
            return query;
        }

        var today = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, CouponHandlers.Riyadh).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (Day(f.ToDate ?? today) is not { } to)
        {
            return query.Where(o => false);
        }

        var (start, end) = (Day(f.FromDate!) is { } from ? Utc(from) : DateTime.MinValue, Utc(to.AddDays(1)));
        return query.Where(o => o.CreatedAt >= start && o.CreatedAt < end);
    }

    private static DateOnly? Day(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? DateOnly.FromDateTime(parsed) : null;

    private static DateTime Utc(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), CouponHandlers.Riyadh);

    private static IQueryable<Order> Page(IQueryable<Order> query, int page) =>
        query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id).Skip((page - 1) * OrderFilter.PerPage).Take(OrderFilter.PerPage);
}
