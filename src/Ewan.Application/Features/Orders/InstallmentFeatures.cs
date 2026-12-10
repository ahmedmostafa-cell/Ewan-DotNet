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

/// <summary>F-06/F-07 decision 3: a session for the client's own unpaid order of that pay type (Q-04 scope rule).</summary>
public sealed record StartInstallment(string Gateway, string OrderId, long UserId, string Locale) : IRequest<InstallmentStart>;

/// <summary>The session's payment id and page, or the lang key of the refusal.</summary>
public sealed record InstallmentStart(string? PaymentId, string? Url, string? Refusal);

/// <summary>Decision 4: the confirmation the app and the webhook share; <see cref="UserId"/> null = the webhook.</summary>
public sealed record ConfirmInstallment(string Gateway, string PaymentId, long? UserId) : IRequest<InstallmentConfirmation>;

public enum InstallmentConfirmation
{
    /// <summary>Captured now or before: the orders are paid.</summary>
    Paid,

    /// <summary>Not authorized yet, the gateway cannot be asked, or it did not confirm the capture: try again.</summary>
    Pending,

    /// <summary>Declined, expired, another amount, or orders no longer payable: no money is taken.</summary>
    Refused,

    /// <summary>Not a payment of this gateway and account (or the gateway is off).</summary>
    Unknown,
}

/// <summary>Decision 5: a webhook delivery; <see cref="Authorized"/> = it carried the gateway's credential (else 401).</summary>
public sealed record ReceiveInstallmentWebhook(string Gateway, bool Authorized, string Body) : IRequest<bool>;

/// <summary>Decision 7: sends every requested instalment refund once; answers how many the gateways refused for good.</summary>
public sealed record SendInstallmentRefunds : IRequest<int>;

/// <summary>Tabby (F-06) and Tamara (F-07): one flow, the gateway named by the pay type.</summary>
public sealed class InstallmentHandlers(IAppDb db, IEnumerable<IInstallmentGateway> gateways, INotificationWriter notifications, TimeProvider clock) :
    IRequestHandler<StartInstallment, InstallmentStart>,
    IRequestHandler<ConfirmInstallment, InstallmentConfirmation>,
    IRequestHandler<ReceiveInstallmentWebhook, bool>,
    IRequestHandler<SendInstallmentRefunds, int>
{
    private const string SomethingWentWrong = "api.messages.something_went_wrong_please_try_again";
    private static readonly string[] Cancelled = ["client_cancel", "provider_cancel", "provider_reject"];

    public async ValueTask<InstallmentStart> Handle(StartInstallment request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var gateway = Gateway(request.Gateway);
        if (!gateway.Enabled)
        {
            return new InstallmentStart(null, null, "api.orders.payment_method_unavailable");
        }

        var id = OrderQueries.Key(request.OrderId);
        var userId = request.UserId;
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id && o.UserId == userId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var refusal = order switch
        {
            _ when order.PayType != gateway.Name => "api.orders.confirm_the_payment_method",
            { IsPayment: "paid" } => "api.orders.the_order_has_been_prepaid",
            _ when Cancelled.Contains(order.Status) => SomethingWentWrong,
            _ => null,
        };
        if (refusal is not null)
        {
            return new InstallmentStart(null, null, refusal);
        }

        var checkout = await db.Checkouts.AsNoTracking().FirstAsync(c => c.Id == order.CheckoutId, cancellationToken).ConfigureAwait(false);
        var whole = checkout.RepresentativeOrderId == order.Id;
        var targets = await TargetsAsync(gateway.Name, order.CheckoutId, whole ? null : order.Id, cancellationToken).ConfigureAwait(false);
        var amount = OrderMath.Round(targets.Sum(o => o.Total));
        var client = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        var addressId = order.AddressId;
        var place = (await db.Addresses.AsNoTracking().Where(a => a.Id == addressId).Select(a => new
        {
            Line = a.Name ?? a.LocationDescription ?? "-",
            City = db.Cities.Where(c => c.Id == a.CityId).SelectMany(c => c.Translations).Where(t => t.Locale == "en").Select(t => t.Name).FirstOrDefault() ?? "-",
        }).ToListAsync(cancellationToken).ConfigureAwait(false)).Append(new { Line = "-", City = "-" }).First();
        var session = await gateway.CreateSessionAsync(new InstallmentSessionRequest(amount, gateway.Currency, checkout.Code, request.Locale, client.FullName,
            "+" + client.PhoneCode + client.Phone, client.Email, place.Line, place.City,
            [.. targets.Select(o => new InstallmentItem("#" + o.Id.ToString(CultureInfo.InvariantCulture), 1, o.Total, o.Id.ToString(CultureInfo.InvariantCulture)))]),
            cancellationToken).ConfigureAwait(false);
        if (session is not { Created: true })
        {
            return new InstallmentStart(null, null, session is null ? SomethingWentWrong : "api.orders.installments_rejected." + gateway.Name);
        }

        var (paymentId, url) = (session.PaymentId!, session.WebUrl!);

        db.Payments.Add(new Payment
        {
            Purpose = whole ? "checkout" : "order",
            CheckoutId = order.CheckoutId,
            OrderId = whole ? null : order.Id,
            UserId = userId,
            Method = gateway.Name,
            Currency = gateway.Currency,
            Amount = amount,
            Status = "initiated",
            Scope = whole ? "checkout" : "order",
            GatewayProvider = gateway.Name,
            GatewayReference = paymentId,
            IdempotencyKey = gateway.Name + ":" + paymentId,
            GatewayResponse = session.Raw,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new InstallmentStart(paymentId, url, null);
    }

    public async ValueTask<InstallmentConfirmation> Handle(ConfirmInstallment request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (reference, userId, gateway) = (request.PaymentId, request.UserId, Gateway(request.Gateway));
        var name = gateway.Name;
        var payment = gateway.Enabled
            ? await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.GatewayProvider == name && p.GatewayReference == reference && (userId == null || p.UserId == userId),
                cancellationToken).ConfigureAwait(false)
            : null;
        if (payment is null)
        {
            return InstallmentConfirmation.Unknown;
        }

        // The payment row is locked first: the app and the webhook arriving together capture once; a settled payment answers
        // without asking the gateway again.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var paymentId = payment.Id;
        await db.Payments.Where(p => p.Id == paymentId).ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, p => p.UpdatedAt), cancellationToken).ConfigureAwait(false);
        var locked = await db.Payments.FirstAsync(p => p.Id == paymentId, cancellationToken).ConfigureAwait(false);
        if (locked.Status != "initiated")
        {
            return locked.Status == "captured" ? InstallmentConfirmation.Paid : InstallmentConfirmation.Refused;
        }

        // The webhook body is never trusted: the gateway is always asked (decision 4).
        var remote = await gateway.FindAsync(reference, cancellationToken).ConfigureAwait(false);
        switch (remote?.State)
        {
            case InstallmentState.Failed:
                return await FinishAsync(transaction, locked, "failed", remote!.Raw, InstallmentConfirmation.Refused, cancellationToken).ConfigureAwait(false);
            case not (InstallmentState.Authorized or InstallmentState.Captured):
                return InstallmentConfirmation.Pending;
        }

        // Exactly the recorded amount, and every order still payable — else the authorization is closed, nothing is taken.
        var targets = await TargetsAsync(name, locked.CheckoutId!.Value, locked.OrderId, cancellationToken).ConfigureAwait(false);
        var matches = OrderMath.Round(remote!.Amount) == locked.Amount && string.Equals(remote.Currency, locked.Currency, StringComparison.OrdinalIgnoreCase)
            && OrderMath.Round(targets.Sum(o => o.Total)) == locked.Amount;
        if (!matches)
        {
            // Releasing a payment already captured is refused by the gateway and changes nothing.
            await gateway.CloseAsync(reference, remote.Amount, cancellationToken).ConfigureAwait(false);
            locked.NeedsReview = true;
            return await FinishAsync(transaction, locked, "cancelled", remote.Raw, InstallmentConfirmation.Refused, cancellationToken).ConfigureAwait(false);
        }

        if (remote.State == InstallmentState.Authorized && !await gateway.CaptureAsync(reference, locked.Amount, locked.IdempotencyKey, cancellationToken).ConfigureAwait(false))
        {
            return InstallmentConfirmation.Pending;
        }

        locked.CapturedAt = clock.GetUtcNow().UtcDateTime;
        var tracked = await db.Orders.Where(o => targets.Select(t => t.Id).Contains(o.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var order in tracked)
        {
            order.IsPayment = "paid";
            locked.Allocations.Add(new PaymentAllocation { OrderId = order.Id, Amount = order.Total });
        }

        return await FinishAsync(transaction, locked, "captured", remote.Raw, InstallmentConfirmation.Paid, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(ReceiveInstallmentWebhook request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Authorized)
        {
            return false;
        }

        var name = request.Gateway;
        if (Gateway(name).ReadWebhook(request.Body) is not { } delivery)
        {
            return true;
        }

        var (paymentId, status) = delivery;

        // Each delivery is kept and applied once (decision 5); an unknown payment is kept and ignored.
        var eventId = paymentId + ":" + status;
        if (await db.PaymentEvents.AnyAsync(e => e.GatewayProvider == name && e.EventId == eventId, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        var payment = await db.Payments.AsNoTracking().Where(p => p.GatewayProvider == name && p.GatewayReference == paymentId).Select(p => (long?)p.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var stored = new PaymentEvent { GatewayProvider = name, EventId = eventId, PaymentId = payment, Payload = request.Body };
        db.PaymentEvents.Add(stored);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (payment is not null)
        {
            await Handle(new ConfirmInstallment(name, paymentId, null), cancellationToken).ConfigureAwait(false);
        }

        stored.ProcessedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async ValueTask<int> Handle(SendInstallmentRefunds request, CancellationToken cancellationToken)
    {
        // Only the gateways that are on; a refund of a gateway switched off waits until it is on again.
        var on = gateways.Where(g => g.Enabled).Select(g => g.Name).ToList();
        var due = await db.Refunds.AsNoTracking().Where(r => r.Status == "requested")
            .Join(db.Payments.Where(p => on.Contains(p.Method)), r => r.PaymentId, p => p.Id, (r, p) => new { Refund = r, Reference = p.GatewayReference!, p.Method })
            .OrderBy(r => r.Refund.Id).Take(50).ToListAsync(cancellationToken).ConfigureAwait(false);
        var refused = 0;
        foreach (var item in due)
        {
            var refund = item.Refund;
            var answer = await Gateway(item.Method).RefundAsync(item.Reference, refund.Amount, refund.OperationKey, cancellationToken).ConfigureAwait(false);
            if (answer.Outcome == RefundOutcome.Retry)
            {
                continue;
            }

            var done = answer.Outcome == RefundOutcome.Succeeded;
            var refundId = refund.Id;
            await db.Refunds.Where(r => r.Id == refundId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, done ? "succeeded" : "failed")
                .SetProperty(r => r.GatewayRefundId, answer.RefundId), cancellationToken).ConfigureAwait(false);
            if (!done)
            {
                refused++;
                await NotifyStaffAsync(refund, item.Method, cancellationToken).ConfigureAwait(false);
            }
        }

        return refused;
    }

    private IInstallmentGateway Gateway(string name) => gateways.First(g => g.Name == name);

    /// <summary>The orders a payment pays: one order, or the checkout's unpaid, live orders of that pay type (Q-04 scope rule).</summary>
    private Task<List<Order>> TargetsAsync(string payType, long checkoutId, long? orderId, CancellationToken cancellationToken) =>
        db.Orders.AsNoTracking().Where(o => orderId == null
                ? o.CheckoutId == checkoutId && o.PayType == payType && o.IsPayment != "paid" && !Cancelled.Contains(o.Status)
                : o.Id == orderId && o.IsPayment != "paid" && !Cancelled.Contains(o.Status))
            .OrderBy(o => o.Id).ToListAsync(cancellationToken);

    /// <summary>Settles the locked payment and commits the confirmation's transaction.</summary>
    private async Task<InstallmentConfirmation> FinishAsync(IDbContextTransaction transaction, Payment locked, string status, string raw, InstallmentConfirmation answer, CancellationToken cancellationToken)
    {
        locked.Status = status;
        locked.GatewayResponse = raw;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return answer;
    }

    /// <summary>Decision 7: a refund the gateway refused for good is handled by hand — every staff account is told.</summary>
    private async Task NotifyStaffAsync(Refund refund, string method, CancellationToken cancellationToken)
    {
        Dictionary<string, string> Text(string key) => new()
        {
            ["ar"] = Line(key, "ar"),
            ["en"] = Line(key, "en"),
        };
        string Line(string key, string locale) => LaravelTranslator.Default.Get(key, locale, new Dictionary<string, string>
        {
            ["gateway"] = LaravelTranslator.Default.Get("api.orders.pay_type." + method, locale),
            ["id"] = refund.Id.ToString(CultureInfo.InvariantCulture),
            ["order"] = refund.OrderId.GetValueOrDefault().ToString(CultureInfo.InvariantCulture),
        });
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
