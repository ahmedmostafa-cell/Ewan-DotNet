using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Localization;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>F-03 decisions 1–3: the ordering client confirms receipt with the courier's code (typed or scanned).</summary>
public sealed record ConfirmReceipt(string OrderId, long UserId, IValidationData Input, string Locale) : IRequest<ReceiptOutcome>;

/// <param name="Changed">False when the order was already confirmed (the answer repeats it, nothing changes).</param>
public sealed record ReceiptOutcome(ClientOrderView View, bool Changed, User Client, string ProviderLocale);

/// <summary>F-03 decision 4: staff deliver an order with a courier without the client's code.</summary>
public sealed record MarkOrderDelivered(string OrderId, long StaffId, string Locale) : IRequest<Unit>;

public sealed class ReceiptHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<ConfirmReceipt, ReceiptOutcome>,
    IRequestHandler<MarkOrderDelivered, Unit>
{
    public async ValueTask<ReceiptOutcome> Handle(ConfirmReceipt request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (orderId, userId) = (OrderQueries.Key(request.OrderId), request.UserId);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        await LaravelValidator.ValidateAsync(request.Input, [new("code", "required|string|max:64")], request.Locale, cancellationToken).ConfigureAwait(false);
        var client = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        var providerLocale = await db.Users.IgnoreQueryFilters().Where(u => u.Id == order.ProviderUserId).Select(u => u.Locale).FirstAsync(cancellationToken)
            .ConfigureAwait(false);
        if (order.ReceiptConfirmedAt is not null)
        {
            return new ReceiptOutcome(await ClientOrderLoader.LoadAsync(db, [order], userId, cancellationToken).ConfigureAwait(false), false, client, providerLocale);
        }

        Refuse(order.DeliveryAgentId is null || !OrderDelivery.WithCourier.Contains(order.Status), "order", "dashboard.messages.order_cannot_be_confirmed", request.Locale);
        var code = PhpInput.Text(request.Input.Value("code")).Trim();
        Refuse(!string.Equals(code, order.ReceiptCode, StringComparison.OrdinalIgnoreCase), "code", "dashboard.messages.receipt_code_incorrect", request.Locale);

        await DeliverAsync(order, userId, confirmed: true, request.Locale, cancellationToken).ConfigureAwait(false);
        var delivered = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == orderId, cancellationToken).ConfigureAwait(false);
        return new ReceiptOutcome(await ClientOrderLoader.LoadAsync(db, [delivered], userId, cancellationToken).ConfigureAwait(false), true, client, providerLocale);
    }

    public async ValueTask<Unit> Handle(MarkOrderDelivered request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var orderId = OrderQueries.Key(request.OrderId);
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        Refuse(order.DeliveryAgentId is null || !OrderDelivery.WithCourier.Contains(order.Status), "order", "dashboard.messages.order_cannot_be_confirmed", request.Locale);
        await DeliverAsync(order, request.StaffId, confirmed: false, request.Locale, cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    /// <summary>F-03 decision 5: with a courier, in his hands, not yet confirmed.</summary>
    public static bool CanConfirm(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.DeliveryAgentId is not null && OrderDelivery.WithCourier.Contains(order.Status) && order.ReceiptConfirmedAt is null;
    }

    private static void Refuse(bool refused, string key, string message, string locale)
    {
        if (refused)
        {
            throw new LaravelValidationException([new(key, [LaravelTranslator.Default.Get(message, locale)])]);
        }
    }

    /// <summary>
    /// F-03 decision 3 (R-01 §7.9): one transaction — a conditional update (still with the courier, not confirmed), the
    /// history row and the vendor's earnings. A concurrent second confirmation finds nothing to update, changes nothing and is refused.
    /// </summary>
    private async Task DeliverAsync(Order order, long changedBy, bool confirmed, string locale, CancellationToken cancellationToken)
    {
        var (orderId, now) = (order.Id, clock.GetUtcNow().UtcDateTime);
        DateTime? confirmedAt = confirmed ? now : null;
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var updated = await db.Orders.Where(o => o.Id == orderId && o.DeliveryAgentId != null && OrderDelivery.WithCourier.Contains(o.Status) && o.ReceiptConfirmedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, "delivered")
                .SetProperty(o => o.IsPayment, "paid")
                .SetProperty(o => o.DeliveredAt, now)
                .SetProperty(o => o.ReceiptConfirmedAt, confirmedAt), cancellationToken).ConfigureAwait(false);
        // A request that lost a race to another confirmation (or a status change) is refused like any order not with the courier.
        Refuse(updated == 0, "order", "dashboard.messages.order_cannot_be_confirmed", locale);
        db.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = orderId, Status = "delivered", ChangedByUserId = changedBy });
        OrderDelivery.VendorEarnings(db, order);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
