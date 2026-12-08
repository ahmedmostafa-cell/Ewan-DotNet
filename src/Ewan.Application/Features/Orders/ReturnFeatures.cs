using System.Collections;
using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Orders;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Storage;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary><c>POST client/return_orders</c>: a return request for lines of the token user's delivered order.</summary>
public sealed record StoreReturn(IValidationData Body, long UserId, string Locale) : IRequest<ReturnStoreOutcome>;

/// <summary>The order with its new return, or the refusal's translation key; the provider's locale for its push.</summary>
public sealed record ReturnStoreOutcome(ClientOrderView? View, string? Refusal = null, string ProviderLocale = "en");

/// <summary><c>GET provider/return_orders</c>: the returns of the provider's orders, newest first, unpaginated.</summary>
public sealed record ListProviderReturns(long ProviderId) : IRequest<IReadOnlyList<ReturnView>>;

/// <summary>A return as the provider and dashboard <c>ReturnOrderResource</c> print it: its order (the request is <c>Order.Order.Return</c>) and the client, null once deleted.</summary>
public sealed record ReturnView(ProviderOrderView Order, User? Client);

/// <summary><c>POST provider/change_return_status/{item_id}</c>: accept or reject one pending return line of the provider's order.</summary>
public sealed record ChangeReturnStatus(string ItemId, IValidationData Body, long ProviderId, string Locale) : IRequest<ReturnDecision>;

/// <summary>The decided line (with its order's view for printing) and the client to notify.</summary>
public sealed record ReturnDecision(ClientReturnLine Line, ClientOrderView Order, User Client);

/// <summary><c>GET dashboard/return_orders</c>: every return, filtered on its order, newest first, 15 a page.</summary>
public sealed record ListDashboardReturns(OrderFilter Filter, long ViewerId) : IRequest<DashboardReturnsPage>;

public sealed record DashboardReturnsPage(IReadOnlyList<ReturnView> Returns, long Total, int Page);

/// <summary><c>GET dashboard/return_orders/{id}</c>.</summary>
public sealed record ShowDashboardReturn(string Id, long ViewerId) : IRequest<ReturnView>;

/// <summary>
/// S-047 returns. A return's views are its order's provider view (<see cref="ClientOrderView.Return"/> holds the request). Laravel's
/// money is reworked on R-01 (decision 4): an accepted line refunds the client from the order's captured money only and reverses the
/// vendor's recognized sale; the coupon-percentage price (E3) is ported as-is.
/// </summary>
public sealed class ReturnHandlers(IAppDb db, ISettings settings, LaravelUploads uploads, TimeProvider clock) :
    IRequestHandler<StoreReturn, ReturnStoreOutcome>,
    IRequestHandler<ListProviderReturns, IReadOnlyList<ReturnView>>,
    IRequestHandler<ChangeReturnStatus, ReturnDecision>,
    IRequestHandler<ListDashboardReturns, DashboardReturnsPage>,
    IRequestHandler<ShowDashboardReturn, ReturnView>
{
    /// <summary>Decision 3: only an order the client has received can be returned.</summary>
    private static readonly string[] Returnable = ["delivered", "finished"];

    public async ValueTask<ReturnStoreOutcome> Handle(StoreReturn request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var userId = request.UserId;
        await LaravelValidator.ValidateAsync(body, await RulesAsync(body, cancellationToken).ConfigureAwait(false), request.Locale, cancellationToken,
            exists: (attribute, value, parameters, ct) => attribute == "order_id"
                ? db.Orders.AnyAsync(o => o.Id == PhpInput.IntVal(value), ct)
                : db.OrderItems.AnyAsync(i => i.Id == PhpInput.IntVal(value) && i.OrderId == PhpInput.IntVal(parameters[3]), ct)).ConfigureAwait(false);

        var orderId = PhpInput.IntVal(body.Value("order_id"));
        var order = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId, cancellationToken).ConfigureAwait(false);
        if (order.UserId != userId)
        {
            return new ReturnStoreOutcome(null, "api.messages.you_dont_have_permission_to_this_order");
        }

        if (await db.Returns.AnyAsync(r => r.OrderId == orderId, cancellationToken).ConfigureAwait(false))
        {
            return new ReturnStoreOutcome(null, "api.messages.cant_send_return_request_more_than_one_time");
        }

        var days = await settings.GetAsync("allowed_days_for_return", "", cancellationToken).ConfigureAwait(false);
        if (PhpInput.Truthy(days) && order.CreatedAt.AddDays(PhpInput.IntVal(days)) < clock.GetUtcNow().UtcDateTime)
        {
            return new ReturnStoreOutcome(null, "api.messages.you_skipped_the_allowed_days_for_return");
        }

        if (!Returnable.Contains(order.Status))
        {
            return new ReturnStoreOutcome(null, "api.messages.the_order_can_be_returned_after_delivery");
        }

        var created = new OrderReturn
        {
            OrderId = orderId,
            UserId = userId,
            Reason = body.Value("text") is { } text ? PhpInput.Text(text) : null,
            Emoji = body.Value("emoji") is { } emoji ? (int)PhpInput.IntVal(emoji) : null,
        };
        if (body.Value("images") is IDictionary images)
        {
            var sort = 0;
            foreach (var file in uploads.UploadImages(images.Values.OfType<UploadedFileContent>(), "return_orders"))
            {
                created.Images.Add(new ReturnImage { File = file, Sort = sort++ });
            }
        }

        // ReturnOrderObserver: one pending line per sent item, priced at the line's unit price times the quantity.
        foreach (var entry in ((IDictionary)body.Value("items")!).Values.OfType<IDictionary>())
        {
            var itemId = PhpInput.IntVal(entry["id"]);
            var price = await db.OrderItems.Where(i => i.Id == itemId).Select(i => i.Price).FirstAsync(cancellationToken).ConfigureAwait(false);
            var quantity = (decimal)PhpInput.Number(entry["quantity"]);
            created.Items.Add(new ReturnItem
            {
                OrderItemId = itemId,
                Quantity = (int)Math.Round(quantity, MidpointRounding.AwayFromZero),
                ReturnedPrice = OrderMath.Round(price * quantity),
            });
        }

        db.Returns.Add(created);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // A concurrent request created the order's return first (unique order id).
            return new ReturnStoreOutcome(null, "api.messages.cant_send_return_request_more_than_one_time");
        }

        var providerId = order.ProviderUserId;
        var providerLocale = await db.Users.AsNoTracking().Where(u => u.Id == providerId).Select(u => u.Locale).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new ReturnStoreOutcome(await ClientOrderLoader.LoadAsync(db, [order], userId, cancellationToken).ConfigureAwait(false), null, providerLocale ?? "en");
    }

    /// <summary>
    /// <c>ReturnOrderRequest::rules()</c>: a quantity rule per sent line, at most the order line's quantity. Laravel looks the lines up
    /// before validating and fails (500) on a missing <c>items</c> or an unknown id; here those fail validation (decision 2).
    /// </summary>
    private async Task<List<KeyValuePair<string, string>>> RulesAsync(IValidationData body, CancellationToken cancellationToken)
    {
        var orderId = body.Value("order_id") is { } raw and not IDictionary ? PhpInput.Text(raw) : "";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("order_id", "required|exists:orders,id"),
            new("emoji", "nullable|numeric|integer|min:1|max:5"),
            new("text", "nullable|string|max:250"),
            new("images", "nullable|array|min:1"),
            new("images.*", "nullable|image|mimes:jpeg,png,jpg,gif"),
            new("items", "required|array|min:1"),
            // distinct: a line listed twice would be restocked twice on acceptance (decision 2).
            new("items.*.id", "required|numeric|distinct|exists:order_items,id,order_id," + orderId),
        };
        if (body.Value("items") is not IDictionary items)
        {
            return rules;
        }

        foreach (DictionaryEntry entry in items)
        {
            var id = entry.Value is IDictionary line ? PhpInput.IntVal(line["id"]) : 0;
            var quantity = await db.OrderItems.Where(i => i.Id == id).Select(i => (int?)i.Quantity).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (quantity is { } max)
            {
                // A negative quantity fails here instead of Laravel's unsigned-column 500 (decision 2).
                rules.Add(new($"items.{entry.Key}.quantity", "required|numeric|max:" + max.ToString(CultureInfo.InvariantCulture) + "|min:0"));
            }
        }

        return rules;
    }

    public async ValueTask<IReadOnlyList<ReturnView>> Handle(ListProviderReturns request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var providerId = request.ProviderId;
        var orderIds = await db.Returns.AsNoTracking().Where(r => db.Orders.Any(o => o.Id == r.OrderId && o.ProviderUserId == providerId))
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Select(r => r.OrderId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await ViewsAsync(orderIds, providerId, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ReturnDecision> Handle(ChangeReturnStatus request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var rejecting = PhpInput.Text(body.Value("status")) == "rejected";
        await LaravelValidator.ValidateAsync(body,
            [new("status", "required|in:accepted,rejected"), new("rejected_reason", (rejecting ? "required" : "nullable") + "|string|max:225|min:2")],
            request.Locale, cancellationToken).ConfigureAwait(false);

        var (key, providerId) = (OrderQueries.Key(request.ItemId), request.ProviderId);
        var found = await db.ReturnItems.AsNoTracking().Where(i => i.Id == key)
            .Join(db.Returns, i => i.ReturnId, r => r.Id, (i, r) => new { Item = i, r.OrderId })
            .Join(db.Orders.Where(o => o.ProviderUserId == providerId), x => x.OrderId, o => o.Id, (x, o) => new { x.Item, Order = o })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        var (item, order) = (found.Item, found.Order);

        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var price = rejecting ? (decimal?)null : await CreditedPriceAsync(order, item.ReturnedPrice, cancellationToken).ConfigureAwait(false);

        // Only a still-pending line is decided: a decided line, or one a concurrent request decided first, is Laravel's 404.
        var decided = await db.ReturnItems.Where(i => i.Id == key && i.Status == "pending").ExecuteUpdateAsync(s => s
            .SetProperty(i => i.Status, rejecting ? "rejected" : "accepted")
            .SetProperty(i => i.AcceptedPrice, price), cancellationToken).ConfigureAwait(false);
        if (decided == 0)
        {
            throw new ModelNotFoundException();
        }

        if (price is { } credited)
        {
            await AcceptAsync(order, item, credited, cancellationToken).ConfigureAwait(false);
        }

        await SettleReturnStatusAsync(item.ReturnId, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var view = await ClientOrderLoader.LoadAsync(db, [order], providerId, cancellationToken).ConfigureAwait(false);
        var clientId = order.UserId;
        var client = await db.Users.AsNoTracking().FirstAsync(u => u.Id == clientId, cancellationToken).ConfigureAwait(false);
        return new ReturnDecision(view.Return!.Lines.Single(l => l.Item.Id == key), view, client);
    }

    /// <summary>
    /// E3 (ported as-is): with a coupon on the order, the line is credited at the coupon percentage of its price — the coupon's
    /// percentage, or for a value coupon <c>100 − (checkout items total − discount)</c> as Laravel stored it.
    /// </summary>
    private async Task<decimal> CreditedPriceAsync(Order order, decimal returnedPrice, CancellationToken cancellationToken)
    {
        var checkoutId = order.CheckoutId;
        var redemption = await db.CouponRedemptions.AsNoTracking().FirstOrDefaultAsync(r => r.CheckoutId == checkoutId, cancellationToken).ConfigureAwait(false);
        if (redemption is null)
        {
            return returnedPrice;
        }

        var couponId = redemption.CouponId;
        var coupon = await db.Coupons.IgnoreQueryFilters().AsNoTracking().FirstAsync(c => c.Id == couponId, cancellationToken).ConfigureAwait(false);
        var percentage = coupon.DiscountType == "value"
            ? 100 - (await db.Orders.Where(o => o.CheckoutId == checkoutId).SumAsync(o => o.ItemsTotal, cancellationToken).ConfigureAwait(false) - redemption.Discount)
            : coupon.DiscountAmount;
        return OrderMath.Round(returnedPrice * percentage / 100);
    }

    /// <summary>
    /// <c>acceptReturn</c>: the line's quantity goes back on sale; a card or wallet order refunds the credited price to the client's
    /// wallet from its captured money only (never below zero, never past what was captured); a delivered sale is reversed for the
    /// vendor at the line's price with its share of commission (R-01 §8.6).
    /// </summary>
    private async Task AcceptAsync(Order order, ReturnItem item, decimal credited, CancellationToken cancellationToken)
    {
        var orderItemId = item.OrderItemId;
        var variantId = await db.OrderItems.Where(i => i.Id == orderItemId).Select(i => i.ProviderListingVariantId).FirstAsync(cancellationToken).ConfigureAwait(false);
        await OrderMoney.RestockAsync(db, variantId, item.Quantity, cancellationToken).ConfigureAwait(false);

        var itemKey = item.Id.ToString(CultureInfo.InvariantCulture);
        if (order.PayType is "card" or "wallet" && credited > 0)
        {
            await OrderMoney.RefundAsync(db, order.Id, order.UserId, credited, "return", "return_item:" + itemKey, item.ReturnId, cancellationToken).ConfigureAwait(false);
        }

        var orderId = order.Id;
        var entries = await db.VendorLedgerEntries.AsNoTracking().Where(e => e.OrderId == orderId && e.ReturnId == null && (e.Type == "sale" || e.Type == "commission"))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (entries.FirstOrDefault(e => e.Type == "sale") is { } sale)
        {
            db.VendorLedgerEntries.Add(new VendorLedgerEntry
            {
                ProviderUserId = order.ProviderUserId,
                Type = "sale_reversal",
                Amount = -item.ReturnedPrice,
                OrderId = orderId,
                ReturnId = item.ReturnId,
                ReversesEntryId = sale.Id,
                SourceKey = $"return_item:{itemKey}:sale_reversal",
            });
            db.VendorLedgerEntries.Add(new VendorLedgerEntry
            {
                ProviderUserId = order.ProviderUserId,
                Type = "commission_reversal",
                Amount = OrderMath.Commission(item.ReturnedPrice, order.AppPercentage),
                OrderId = orderId,
                ReturnId = item.ReturnId,
                ReversesEntryId = entries.Single(e => e.Type == "commission").Id,
                SourceKey = $"return_item:{itemKey}:commission_reversal",
            });
        }
    }

    /// <summary>The request's status follows its lines: pending while any is, else accepted, rejected or partially_accepted.</summary>
    private async Task SettleReturnStatusAsync(long returnId, CancellationToken cancellationToken)
    {
        var statuses = await db.ReturnItems.Where(i => i.ReturnId == returnId).Select(i => i.Status).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        var status = statuses.Contains("pending") ? "pending" : statuses.Count == 1 ? statuses[0] : "partially_accepted";
        await db.Returns.Where(r => r.Id == returnId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, status), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DashboardReturnsPage> Handle(ListDashboardReturns request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = request.Filter;
        var orders = OrderQueries.Provider(db.Orders.AsNoTracking(), f);
        if (PhpInput.Truthy(f.UserId))
        {
            var userId = PhpInput.IntVal(f.UserId!);
            orders = orders.Where(o => o.UserId == userId);
        }

        // As S-046 decision 2: the dates apply only when both are given.
        if (f.ToDate is not null)
        {
            orders = OrderQueries.Dated(clock, orders, f);
        }

        var query = db.Returns.AsNoTracking().Where(r => orders.Any(o => o.Id == r.OrderId));
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var orderIds = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Skip((f.Page - 1) * OrderFilter.PerPage).Take(OrderFilter.PerPage)
            .Select(r => r.OrderId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DashboardReturnsPage(await ViewsAsync(orderIds, request.ViewerId, cancellationToken).ConfigureAwait(false), total, f.Page);
    }

    public async ValueTask<ReturnView> Handle(ShowDashboardReturn request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = OrderQueries.Key(request.Id);
        var orderId = await db.Returns.AsNoTracking().Where(r => r.Id == key).Select(r => (long?)r.OrderId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return (await ViewsAsync([orderId], request.ViewerId, cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>The returned orders, in the given order, each as the provider prints it, with its client.</summary>
    private async Task<IReadOnlyList<ReturnView>> ViewsAsync(List<long> orderIds, long viewerId, CancellationToken cancellationToken)
    {
        var orders = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var views = await OrderPeople.ProviderViewsAsync(db, orderIds.Select(id => orders.Single(o => o.Id == id)).ToList(), viewerId, cancellationToken).ConfigureAwait(false);
        var clientIds = orders.Select(o => o.UserId).Distinct().ToList();
        var clients = await db.Users.AsNoTracking().Where(u => clientIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken).ConfigureAwait(false);
        return views.Select(v => new ReturnView(v, clients.GetValueOrDefault(v.Order.Order.UserId))).ToList();
    }
}
