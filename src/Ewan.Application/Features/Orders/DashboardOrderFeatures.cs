using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>A dashboard <c>Order/OrderResource</c>: the order, its checkout code (<c>match_order_code</c>), client and provider.</summary>
public sealed record DashboardOrderView(ClientOrderView Order, string? MatchCode, ClientView? Client, ClientView? Provider);

/// <summary><c>GET dashboard/orders</c>: every order, newest first, 15 a page.</summary>
public sealed record ListDashboardOrders(OrderFilter Filter, string? MatchCode, long ViewerId) : IRequest<DashboardOrdersPage>;

public sealed record DashboardOrdersPage(IReadOnlyList<DashboardOrderView> Orders, long Total, int Page);

/// <summary><c>GET dashboard/orders/{order}</c>.</summary>
public sealed record ShowDashboardOrder(string Id, long ViewerId) : IRequest<DashboardOrderView>;

/// <summary><c>DELETE dashboard/orders/{order}</c>: false when the order carries money or customer records (decision 3).</summary>
public sealed record DeleteDashboardOrder(string Id) : IRequest<bool>;

/// <summary>origin/release <c>Api/Dashboard/Order/OrderController</c> (S-046).</summary>
public sealed class DashboardOrderHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<ListDashboardOrders, DashboardOrdersPage>,
    IRequestHandler<ShowDashboardOrder, DashboardOrderView>,
    IRequestHandler<DeleteDashboardOrder, bool>
{
    private static readonly string[] Active = ["pending", "preparing", "exit_from_the_store", "in_the_way"];

    public async ValueTask<DashboardOrdersPage> Handle(ListDashboardOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = request.Filter;
        var query = OrderQueries.Provider(db.Orders.AsNoTracking(), f);
        if (PhpInput.Truthy(f.PayType))
        {
            var payType = f.PayType;
            query = query.Where(o => o.PayType == payType);
        }

        if (PhpInput.Truthy(request.MatchCode))
        {
            var code = request.MatchCode;
            query = query.Where(o => db.Checkouts.Any(c => c.Id == o.CheckoutId && c.Code == code));
        }

        // Decision 2: the dates apply only when both are given (Laravel's is_null check inside the from_date branch).
        if (f.ToDate is not null)
        {
            query = OrderQueries.Dated(clock, query, f);
        }

        if (PhpInput.Truthy(f.Status))
        {
            query = OrderQueries.Exact(query, f.Status!);
        }

        if (PhpInput.Truthy(f.UserId))
        {
            var userId = PhpInput.IntVal(f.UserId!);
            query = query.Where(o => o.UserId == userId);
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var orders = await OrderQueries.Page(query, f.Page).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DashboardOrdersPage(await ViewsAsync(orders, request.ViewerId, cancellationToken).ConfigureAwait(false), total, f.Page);
    }

    public async ValueTask<DashboardOrderView> Handle(ShowDashboardOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = OrderQueries.Key(request.Id);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        return (await ViewsAsync([order], request.ViewerId, cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>
    /// Decision 3: an order that took money or has customer records (payments, refunds, wallet or vendor ledger entries, cash
    /// collections, returns, ratings) stays — the books must not lose it. Otherwise the order goes with its lines and history;
    /// a still active order gives its stock back first.
    /// </summary>
    public async ValueTask<bool> Handle(DeleteDashboardOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = OrderQueries.Key(request.Id);
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == key, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        // One query: the order's money and customer records.
        if (await db.Orders.Where(o => o.Id == key).Select(o =>
                db.Payments.Any(p => p.OrderId == key) || db.PaymentAllocations.Any(a => a.OrderId == key) || db.Refunds.Any(r => r.OrderId == key)
                || db.WalletTransactions.Any(t => t.OrderId == key) || db.VendorLedgerEntries.Any(e => e.OrderId == key) || db.CashCollections.Any(c => c.OrderId == key)
                || db.Returns.Any(r => r.OrderId == key) || db.Ratings.Any(r => r.OrderId == key)).FirstAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (Active.Contains(order.Status))
        {
            await OrderMoney.ReleaseAsync(db, key, order.UserId, "dashboard_delete", cancellationToken).ConfigureAwait(false);
        }

        await db.Checkouts.Where(c => c.RepresentativeOrderId == key)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.RepresentativeOrderId, (long?)null), cancellationToken).ConfigureAwait(false);
        await db.OrderStatusHistory.Where(h => h.OrderId == key).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.OrderItems.Where(i => i.OrderId == key).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.Orders.Where(o => o.Id == key).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<IReadOnlyList<DashboardOrderView>> ViewsAsync(List<Order> orders, long viewerId, CancellationToken cancellationToken)
    {
        var people = await OrderPeople.LoadAsync(db, orders.SelectMany(o => new[] { o.UserId, o.ProviderUserId }), cancellationToken).ConfigureAwait(false);
        var checkoutIds = orders.Select(o => o.CheckoutId).Distinct().ToList();
        var codes = await db.Checkouts.AsNoTracking().Where(c => checkoutIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken).ConfigureAwait(false);
        var views = new List<DashboardOrderView>();
        foreach (var order in orders)
        {
            views.Add(new DashboardOrderView(await ClientOrderLoader.LoadAsync(db, [order], viewerId, cancellationToken).ConfigureAwait(false),
                codes[order.CheckoutId], people.GetValueOrDefault(order.UserId), people.GetValueOrDefault(order.ProviderUserId)));
        }

        return views;
    }
}
