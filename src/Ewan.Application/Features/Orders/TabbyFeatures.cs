using System.Globalization;
using System.Text.Json;
using Ewan.Application.Errors;
using Ewan.Application.Localization;
using Ewan.Application.Orders;
using Ewan.Application.Payments;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ewan.Application.Features.Orders;

/// <summary>F-06 decision 3: a Tabby session for the client's own unpaid Tabby order (Q-04 scope rule).</summary>
public sealed record StartTabby(string OrderId, long UserId, string Locale) : IRequest<TabbyStart>;

/// <summary>The session's payment id and page, or the lang key of the refusal.</summary>
public sealed record TabbyStart(string? PaymentId, string? Url, string? Refusal);

/// <summary>F-06 decision 4: the confirmation the app and the webhook share; <see cref="UserId"/> null = the webhook.</summary>
public sealed record ConfirmTabby(string PaymentId, long? UserId) : IRequest<TabbyConfirmation>;

public enum TabbyConfirmation
{
    /// <summary>Captured now or before: the orders are paid.</summary>
    Paid,

    /// <summary>Tabby has not authorized it yet, cannot be asked, or did not confirm the capture: try again.</summary>
    Pending,

    /// <summary>Rejected, expired, another amount, or orders no longer payable: no money is taken.</summary>
    Refused,

    /// <summary>Not a Tabby payment of this account (or Tabby is off).</summary>
    Unknown,
}

/// <summary>F-06 decision 5: a webhook delivery; false = the secret header does not match (401).</summary>
public sealed record ReceiveTabbyWebhook(string? Secret, string Body) : IRequest<bool>;

/// <summary>F-06 decision 7: sends every requested Tabby refund once; answers how many Tabby refused for good.</summary>
public sealed record SendTabbyRefunds : IRequest<int>;

public sealed class TabbyHandlers(IAppDb db, ITabbyGateway tabby, INotificationWriter notifications, TimeProvider clock) :
    IRequestHandler<StartTabby, TabbyStart>,
    IRequestHandler<ConfirmTabby, TabbyConfirmation>,
    IRequestHandler<ReceiveTabbyWebhook, bool>,
    IRequestHandler<SendTabbyRefunds, int>
{
    private const string Gateway = "tabby";
    private const string SomethingWentWrong = "api.messages.something_went_wrong_please_try_again";
    private static readonly string[] Cancelled = ["client_cancel", "provider_cancel", "provider_reject"];

    public async ValueTask<TabbyStart> Handle(StartTabby request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!tabby.Enabled)
        {
            return new TabbyStart(null, null, "api.orders.payment_method_unavailable");
        }

        var id = OrderQueries.Key(request.OrderId);
        var userId = request.UserId;
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id && o.UserId == userId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var refusal = order switch
        {
            { PayType: not Gateway } => "api.orders.confirm_the_payment_method",
            { IsPayment: "paid" } => "api.orders.the_order_has_been_prepaid",
            _ when Cancelled.Contains(order.Status) => SomethingWentWrong,
            _ => null,
        };
        if (refusal is not null)
        {
            return new TabbyStart(null, null, refusal);
        }

        var checkout = await db.Checkouts.AsNoTracking().FirstAsync(c => c.Id == order.CheckoutId, cancellationToken).ConfigureAwait(false);
        var whole = checkout.RepresentativeOrderId == order.Id;
        var targets = await TargetsAsync(order.CheckoutId, whole ? null : order.Id, cancellationToken).ConfigureAwait(false);
        var amount = OrderMath.Round(targets.Sum(o => o.Total));
        var client = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        var session = await tabby.CreateSessionAsync(new TabbySessionRequest(amount, tabby.Currency, checkout.Code, request.Locale, client.FullName,
            "+" + client.PhoneCode + client.Phone, client.Email,
            [.. targets.Select(o => new TabbyItem("#" + o.Id.ToString(CultureInfo.InvariantCulture), 1, o.Total, o.Id.ToString(CultureInfo.InvariantCulture)))]),
            cancellationToken).ConfigureAwait(false);
        if (session is not { Created: true })
        {
            return new TabbyStart(null, null, session is null ? SomethingWentWrong : "api.orders.tabby_rejected");
        }

        var (paymentId, url) = (session.PaymentId!, session.WebUrl!);

        db.Payments.Add(new Payment
        {
            Purpose = whole ? "checkout" : "order",
            CheckoutId = order.CheckoutId,
            OrderId = whole ? null : order.Id,
            UserId = userId,
            Method = Gateway,
            Currency = tabby.Currency,
            Amount = amount,
            Status = "initiated",
            Scope = whole ? "checkout" : "order",
            GatewayProvider = Gateway,
            GatewayReference = paymentId,
            IdempotencyKey = "tabby:" + paymentId,
            GatewayResponse = session.Raw,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TabbyStart(paymentId, url, null);
    }

    public async ValueTask<TabbyConfirmation> Handle(ConfirmTabby request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (reference, userId) = (request.PaymentId, request.UserId);
        var payment = tabby.Enabled
            ? await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.GatewayProvider == Gateway && p.GatewayReference == reference && (userId == null || p.UserId == userId),
                cancellationToken).ConfigureAwait(false)
            : null;
        if (payment is null)
        {
            return TabbyConfirmation.Unknown;
        }

        // The payment row is locked first: the app and the webhook arriving together capture once; a settled payment answers
        // without asking Tabby again.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var paymentId = payment.Id;
        await db.Payments.Where(p => p.Id == paymentId).ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, p => p.UpdatedAt), cancellationToken).ConfigureAwait(false);
        var locked = await db.Payments.FirstAsync(p => p.Id == paymentId, cancellationToken).ConfigureAwait(false);
        if (locked.Status != "initiated")
        {
            return locked.Status == "captured" ? TabbyConfirmation.Paid : TabbyConfirmation.Refused;
        }

        // The webhook body is never trusted: Tabby is always asked (decision 4).
        var remote = await tabby.FindAsync(reference, cancellationToken).ConfigureAwait(false);
        switch (remote?.Status)
        {
            case "REJECTED" or "EXPIRED":
                return await FinishAsync(transaction, locked, "failed", remote!.Raw, TabbyConfirmation.Refused, cancellationToken).ConfigureAwait(false);
            case not ("AUTHORIZED" or "CLOSED"):
                return TabbyConfirmation.Pending;
        }

        // Exactly the recorded amount, and every order still payable — else the authorization is closed, nothing is taken.
        var targets = await TargetsAsync(locked.CheckoutId!.Value, locked.OrderId, cancellationToken).ConfigureAwait(false);
        var matches = OrderMath.Round(remote!.Amount) == locked.Amount && string.Equals(remote.Currency, locked.Currency, StringComparison.OrdinalIgnoreCase)
            && OrderMath.Round(targets.Sum(o => o.Total)) == locked.Amount;
        if (!matches)
        {
            // Closing an already-closed payment is refused by Tabby and changes nothing.
            await tabby.CloseAsync(reference, cancellationToken).ConfigureAwait(false);
            locked.NeedsReview = true;
            return await FinishAsync(transaction, locked, "cancelled", remote.Raw, TabbyConfirmation.Refused, cancellationToken).ConfigureAwait(false);
        }

        if (remote.Status == "AUTHORIZED" && !await tabby.CaptureAsync(reference, locked.Amount, locked.IdempotencyKey, cancellationToken).ConfigureAwait(false))
        {
            return TabbyConfirmation.Pending;
        }

        locked.CapturedAt = clock.GetUtcNow().UtcDateTime;
        var tracked = await db.Orders.Where(o => targets.Select(t => t.Id).Contains(o.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var order in tracked)
        {
            order.IsPayment = "paid";
            locked.Allocations.Add(new PaymentAllocation { OrderId = order.Id, Amount = order.Total });
        }

        return await FinishAsync(transaction, locked, "captured", remote.Raw, TabbyConfirmation.Paid, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(ReceiveTabbyWebhook request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!tabby.WebhookAuthorized(request.Secret))
        {
            return false;
        }

        if (tabby.ReadWebhook(request.Body) is not { } delivery)
        {
            return true;
        }

        var (paymentId, status) = delivery;

        // Each delivery is kept and applied once (decision 5); an unknown payment is kept and ignored.
        var eventId = paymentId + ":" + status;
        if (await db.PaymentEvents.AnyAsync(e => e.GatewayProvider == Gateway && e.EventId == eventId, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        var payment = await db.Payments.AsNoTracking().Where(p => p.GatewayProvider == Gateway && p.GatewayReference == paymentId).Select(p => (long?)p.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var stored = new PaymentEvent { GatewayProvider = Gateway, EventId = eventId, PaymentId = payment, Payload = request.Body };
        db.PaymentEvents.Add(stored);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (payment is not null)
        {
            await Handle(new ConfirmTabby(paymentId, null), cancellationToken).ConfigureAwait(false);
        }

        stored.ProcessedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<int> Handle(SendTabbyRefunds request, CancellationToken cancellationToken)
    {
        var due = tabby.Enabled
            ? await db.Refunds.AsNoTracking().Where(r => r.Status == "requested")
                .Join(db.Payments.Where(p => p.Method == Gateway), r => r.PaymentId, p => p.Id, (r, p) => new { Refund = r, Reference = p.GatewayReference! })
                .OrderBy(r => r.Refund.Id).Take(50).ToListAsync(cancellationToken).ConfigureAwait(false)
            : [];
        var refused = 0;
        foreach (var item in due)
        {
            var refund = item.Refund;
            var answer = await tabby.RefundAsync(item.Reference, refund.Amount, refund.OperationKey, cancellationToken).ConfigureAwait(false);
            if (answer.Outcome == TabbyRefundOutcome.Retry)
            {
                continue;
            }

            var done = answer.Outcome == TabbyRefundOutcome.Succeeded;
            var refundId = refund.Id;
            await db.Refunds.Where(r => r.Id == refundId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, done ? "succeeded" : "failed")
                .SetProperty(r => r.GatewayRefundId, answer.RefundId), cancellationToken).ConfigureAwait(false);
            if (!done)
            {
                refused++;
                await NotifyStaffAsync(refund, cancellationToken).ConfigureAwait(false);
            }
        }

        return refused;
    }

    /// <summary>The orders a payment pays: one order, or the checkout's unpaid, live Tabby orders (Q-04 scope rule).</summary>
    private Task<List<Order>> TargetsAsync(long checkoutId, long? orderId, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking().Where(o => orderId == null
                ? o.CheckoutId == checkoutId && o.PayType == Gateway && o.IsPayment != "paid" && !Cancelled.Contains(o.Status)
                : o.Id == orderId && o.IsPayment != "paid" && !Cancelled.Contains(o.Status))
            .OrderBy(o => o.Id).ToListAsync(cancellationToken);

    /// <summary>Settles the locked payment and commits the confirmation's transaction.</summary>
    private async Task<TabbyConfirmation> FinishAsync(IDbContextTransaction transaction, Payment locked, string status, string raw, TabbyConfirmation answer, CancellationToken cancellationToken)
    {
        locked.Status = status;
        locked.GatewayResponse = raw;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return answer;
    }

    /// <summary>Decision 7: a refund Tabby refused for good is handled by hand — every staff account is told.</summary>
    private async Task NotifyStaffAsync(Refund refund, CancellationToken cancellationToken)
    {
        var replace = new Dictionary<string, string>
        {
            ["id"] = refund.Id.ToString(CultureInfo.InvariantCulture),
            ["order"] = refund.OrderId.GetValueOrDefault().ToString(CultureInfo.InvariantCulture),
        };
        Dictionary<string, string> Text(string key) => new()
        {
            ["ar"] = LaravelTranslator.Default.Get(key, "ar", replace),
            ["en"] = LaravelTranslator.Default.Get(key, "en", replace),
        };
        var data = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["notify_type"] = "refund_failed",
            ["notify_id"] = refund.Id,
            ["order_id"] = refund.OrderId.GetValueOrDefault(),
            ["title"] = Text("dashboard.messages.refund_failed_title"),
            ["body"] = Text("dashboard.messages.refund_failed"),
        });
        var staff = await db.Users.AsNoTracking().Where(u => u.AccountType == AccountTypes.Staff).OrderBy(u => u.Id).Select(u => u.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in staff)
        {
            await notifications.WriteAsync(@"App\Notifications\ManagementNotification", (ulong)id, data, cancellationToken).ConfigureAwait(false);
        }
    }
}
