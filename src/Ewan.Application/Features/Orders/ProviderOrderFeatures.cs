using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Orders;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>A provider <c>OrderResource</c>: the order and its client (<c>SimpleClientResource</c>).</summary>
public sealed record ProviderOrderView(ClientOrderView Order, ClientView? Client);

/// <summary><c>GET provider/orders</c>: the token provider's orders, newest first, 15 a page.</summary>
public sealed record ListProviderOrders(long ProviderId, OrderFilter Filter) : IRequest<IReadOnlyList<ProviderOrderView>>;

/// <summary><c>GET provider/orders/{order}</c>.</summary>
public sealed record ShowProviderOrder(string Id, long ProviderId) : IRequest<ProviderOrderView>;

/// <summary><c>POST provider/change_status/{order_id}</c> (ChangeStatusRequest).</summary>
public sealed record ChangeProviderOrderStatus(string OrderId, IValidationData Body, long ProviderId, string Locale) : IRequest<ProviderStatusOutcome>;

/// <summary>The changed order with its message key (null: a status without an action, Laravel's <c>fail</c>) and the client to notify.</summary>
public sealed record ProviderStatusOutcome(ProviderOrderView? View, string? Message = null, User? Client = null);

/// <summary><c>GET dashboard/provider_orders/{id}</c>.</summary>
public sealed record DashboardProviderOrders(string ProviderId, OrderFilter Filter, long ViewerId) : IRequest<ProviderOrderPage>;

public sealed record ProviderOrderPage(IReadOnlyList<ProviderOrderView> Orders, long Total, int Page, decimal Profit);

/// <summary>origin/release <c>Api/Provider/Order/OrderController</c> and <c>Dashboard/Provider/ProviderController@providerOrders</c> (S-045).</summary>
public sealed class ProviderOrderHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<ListProviderOrders, IReadOnlyList<ProviderOrderView>>,
    IRequestHandler<ShowProviderOrder, ProviderOrderView>,
    IRequestHandler<ChangeProviderOrderStatus, ProviderStatusOutcome>,
    IRequestHandler<DashboardProviderOrders, ProviderOrderPage>
{
    private const string Statuses = "preparing,exit_from_the_store,provider_reject,in_the_way,provider_cancel,client_cancel,delivered,finished";
    private static readonly string[] Cancelled = ["client_cancel", "provider_cancel", "provider_reject"];
    // Decision 5: provider_cancel validates its reason too (Laravel's list had "provider_cancel " with a trailing space).
    private static readonly string[] NeedReason = ["provider_reject", "client_cancel", "provider_cancel"];
    private static readonly string[] Releasing = ["provider_reject", "provider_cancel"];

    /// <summary>Decision 1: each action's allowed source statuses and Laravel's success message.</summary>
    private static readonly Dictionary<string, (string[] From, string Message)> Transitions = new(StringComparer.Ordinal)
    {
        ["preparing"] = (["pending"], "dashboard.provider.order.preparing"),
        ["exit_from_the_store"] = (["preparing"], "dashboard.provider.order.in_the_way"),
        ["in_the_way"] = (["preparing", "exit_from_the_store"], "dashboard.provider.order.in_the_way"),
        ["delivered"] = (["preparing", "exit_from_the_store", "in_the_way"], "dashboard.provider.order.delivered"),
        ["finished"] = (["delivered"], "dashboard.provider.order.finished"),
        ["provider_reject"] = (["pending"], "dashboard.provider.order.provider_reject"),
        ["provider_cancel"] = (["pending", "preparing", "exit_from_the_store", "in_the_way"], "dashboard.provider.order.provider_cancel"),
    };

    public async ValueTask<IReadOnlyList<ProviderOrderView>> Handle(ListProviderOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = request.Filter;
        var providerId = request.ProviderId;
        var query = PayAndUser(OrderQueries.Dated(clock, db.Orders.AsNoTracking().Where(o => o.ProviderUserId == providerId), f), f);
        query = !PhpInput.Truthy(f.Status) ? query : f.Status switch
        {
            "canceled" => query.Where(o => Cancelled.Contains(o.Status)),
            "returned" => query.Where(o => db.Returns.Any(r => r.OrderId == o.Id)),
            _ => OrderQueries.Exact(query, f.Status!),
        };
        var orders = await OrderQueries.Page(query, f.Page).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ViewsAsync(orders, providerId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ProviderOrderView> Handle(ShowProviderOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (key, providerId) = (OrderQueries.Key(request.Id), request.ProviderId);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == key && o.ProviderUserId == providerId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return (await ViewsAsync([order], providerId, cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<ProviderStatusOutcome> Handle(ChangeProviderOrderStatus request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var status = body.Value("status") as string;
        KeyValuePair<string, string>[] rules = NeedReason.Contains(status)
            ?
            [
                new("status", "required|in:" + Statuses), new("rejected_reason", "required_without:reject_reason_id|string|max:225|min:2"),
                new("reject_reason_id", "required_without:rejected_reason|numeric|exists:reject_reasons,id"),
            ]
            : [new("status", "required|in:" + Statuses)];
        await LaravelValidator.ValidateAsync(body, rules, request.Locale, cancellationToken,
            exists: (_, value, _, ct) => db.RejectReasons.AnyAsync(r => r.Id == PhpInput.IntVal(value), ct)).ConfigureAwait(false);
        if (!Transitions.TryGetValue(status!, out var transition))
        {
            return new ProviderStatusOutcome(null);
        }

        var (orderId, providerId, target, from) = (OrderQueries.Key(request.OrderId), request.ProviderId, status!, transition.From);
        var releases = Releasing.Contains(target);
        var reasonId = releases && body.Value("reject_reason_id") is { } rawId ? PhpInput.IntVal(rawId) : (long?)null;
        var reason = releases && body.Value("rejected_reason") is string text ? text : null;
        var now = clock.GetUtcNow().UtcDateTime;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // One conditional update: the provider's own order, in an allowed status (decision 1); a delivery agent's order is
        // delivered by the client's confirmation, not the provider (decision 2). Delivery marks it paid (decision 4).
        if (await db.Orders.Where(o => o.Id == orderId && o.ProviderUserId == providerId && from.Contains(o.Status) && (target != "delivered" || o.DeliveryAgentId == null))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, target)
                    .SetProperty(o => o.IsPayment, o => target == "delivered" ? "paid" : o.IsPayment)
                    .SetProperty(o => o.DeliveredAt, o => target == "delivered" ? now : o.DeliveredAt)
                    .SetProperty(o => o.RejectReasonId, o => releases ? reasonId : o.RejectReasonId)
                    .SetProperty(o => o.RejectReason, o => releases ? reason : o.RejectReason), cancellationToken).ConfigureAwait(false) == 0)
        {
            throw new ModelNotFoundException();
        }

        var order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId, cancellationToken).ConfigureAwait(false);
        db.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = orderId, Status = target, ChangedByUserId = providerId });
        if (releases)
        {
            await OrderMoney.ReleaseAsync(db, orderId, order.UserId, target, cancellationToken).ConfigureAwait(false);
        }

        if (target == "delivered")
        {
            // Decision 3: the vendor's earnings, once per order (unique source keys).
            var commission = OrderMath.Round(order.AppPercentage * order.ItemsTotal / 100);
            db.VendorLedgerEntries.Add(new VendorLedgerEntry { ProviderUserId = providerId, Type = "sale", Amount = order.ItemsTotal, OrderId = orderId, SourceKey = $"order:{orderId}:sale" });
            db.VendorLedgerEntries.Add(new VendorLedgerEntry { ProviderUserId = providerId, Type = "commission", Amount = -commission, OrderId = orderId, SourceKey = $"order:{orderId}:commission" });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var client = await db.Users.IgnoreQueryFilters().AsNoTracking().FirstAsync(u => u.Id == order.UserId, cancellationToken).ConfigureAwait(false);
        var view = (await ViewsAsync([order], providerId, cancellationToken).ConfigureAwait(false))[0];
        return new ProviderStatusOutcome(view, transition.Message, client);
    }

    public async ValueTask<ProviderOrderPage> Handle(DashboardProviderOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = PhpInput.IntVal(request.ProviderId);
        if (!await db.Users.AnyAsync(u => u.Id == key, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        var f = request.Filter;
        var query = OrderQueries.Provider(PayAndUser(OrderQueries.Dated(clock, db.Orders.AsNoTracking().Where(o => o.ProviderUserId == key), f), f), f);
        if (PhpInput.Truthy(f.Status))
        {
            query = OrderQueries.Exact(query, f.Status!);
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var orders = await OrderQueries.Page(query, f.Page).ToListAsync(cancellationToken).ConfigureAwait(false);
        var profit = await db.Orders.Where(o => o.ProviderUserId == key).SumAsync(o => o.AppPrice, cancellationToken).ConfigureAwait(false);
        return new ProviderOrderPage(await ViewsAsync(orders, request.ViewerId, cancellationToken).ConfigureAwait(false), total, f.Page, profit);
    }

    private static IQueryable<Order> PayAndUser(IQueryable<Order> query, OrderFilter f)
    {
        if (PhpInput.Truthy(f.PayType))
        {
            var payType = f.PayType;
            query = query.Where(o => o.PayType == payType);
        }

        if (PhpInput.Truthy(f.UserId))
        {
            var userId = PhpInput.IntVal(f.UserId!);
            query = query.Where(o => o.UserId == userId);
        }

        return query;
    }

    /// <summary>
    /// Each order alone with its client (<c>SimpleClientResource</c>: <c>number_of_orders</c> counts a client's orders, any
    /// other account's orders as provider). A deleted client prints null.
    /// </summary>
    private async Task<IReadOnlyList<ProviderOrderView>> ViewsAsync(List<Order> orders, long viewerId, CancellationToken cancellationToken)
    {
        var userIds = orders.Select(o => o.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken).ConfigureAwait(false);
        var asClient = await db.Orders.AsNoTracking().Where(o => userIds.Contains(o.UserId)).GroupBy(o => o.UserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var asProvider = await db.Orders.AsNoTracking().Where(o => userIds.Contains(o.ProviderUserId)).GroupBy(o => o.ProviderUserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var countryIds = users.Values.Select(u => u.CountryId).OfType<long>().Distinct().ToList();
        var countries = (await db.Countries.AsNoTracking().Include(c => c.Translations).Where(c => countryIds.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id, CountryView.From);
        var views = new List<ProviderOrderView>();
        foreach (var order in orders)
        {
            var client = users.GetValueOrDefault(order.UserId);
            var view = client is null ? null : new ClientView(client.Id, client.FullName, client.Email, client.PhoneCode, client.Phone, client.AvatarFile,
                (client.AccountType == AccountTypes.Client ? asClient : asProvider).GetValueOrDefault(client.Id), client.AccountType, client.IsActive,
                countries.GetValueOrDefault(client.CountryId ?? 0));
            views.Add(new ProviderOrderView(await ClientOrderLoader.LoadAsync(db, [order], viewerId, cancellationToken).ConfigureAwait(false), view));
        }

        return views;
    }
}
