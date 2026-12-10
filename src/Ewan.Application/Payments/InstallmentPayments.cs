namespace Ewan.Application.Payments;

/// <summary>One line of an instalment checkout (one per order, priced at the order total).</summary>
public sealed record InstallmentItem(string Title, int Quantity, decimal UnitPrice, string Reference);

/// <summary>What an instalment checkout is created with (F-06 decision 3, F-07 decision 2).</summary>
public sealed record InstallmentSessionRequest(decimal Amount, string Currency, string Reference, string Language, string BuyerName, string BuyerPhone, string? BuyerEmail,
    string ShippingLine, string ShippingCity, IReadOnlyList<InstallmentItem> Items);

/// <summary>The gateway's answer to a session: created (then always with the payment id and the page the buyer opens) or rejected.</summary>
public sealed record InstallmentSession(bool Created, string? PaymentId, string? WebUrl, string Raw);

/// <summary>Where a payment stands, whatever the gateway calls it.</summary>
public enum InstallmentState
{
    /// <summary>The buyer has not finished (or the gateway answers something not final).</summary>
    Pending,

    /// <summary>Approved for the amount: it may be captured.</summary>
    Authorized,

    /// <summary>Already captured at the gateway.</summary>
    Captured,

    /// <summary>Declined, expired or cancelled: no money.</summary>
    Failed,
}

/// <summary>A payment as the gateway answers it; <see cref="Raw"/> keeps only the checked fields (no buyer data).</summary>
public sealed record InstallmentPayment(string Id, InstallmentState State, decimal Amount, string Currency, string Raw);

/// <summary>How a gateway answered a refund: done, refused for good (4xx), or not answered (timeout, 5xx) and to be retried.</summary>
public enum RefundOutcome
{
    Succeeded,
    Rejected,
    Retry,
}

public sealed record InstallmentRefund(RefundOutcome Outcome, string? RefundId = null);

/// <summary>
/// A buy-now-pay-later gateway (F-06 Tabby, F-07 Tamara): offered only when its keys are set; money is captured only after
/// the gateway confirms; refunds go back to it. <see cref="Name"/> is the pay type and <c>payments.method</c>.
/// </summary>
public interface IInstallmentGateway
{
    /// <summary><c>tabby</c> or <c>tamara</c>.</summary>
    string Name { get; }

    /// <summary>Its keys are set; otherwise the pay type is not offered at all.</summary>
    bool Enabled { get; }

    /// <summary>The currency sessions are created in (SAR).</summary>
    string Currency { get; }

    /// <summary>A webhook carries the gateway's credential (header secret or signed token), read through the request's headers and query.</summary>
    bool WebhookAuthorized(Func<string, string?> header, Func<string, string?> query);

    /// <summary>The payment id and (upper-case) status a webhook body names; null for a body without them.</summary>
    (string PaymentId, string Status)? ReadWebhook(string body);

    /// <summary>A checkout session, or null when the gateway cannot be asked or answers something unreadable.</summary>
    Task<InstallmentSession?> CreateSessionAsync(InstallmentSessionRequest request, CancellationToken cancellationToken);

    /// <summary>The payment, or null when the gateway does not know it or cannot be asked.</summary>
    Task<InstallmentPayment?> FindAsync(string paymentId, CancellationToken cancellationToken);

    /// <summary>Captures <paramref name="amount"/> of an authorized payment (authorising it first where the gateway needs that); false when not confirmed.</summary>
    Task<bool> CaptureAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken);

    /// <summary>Releases an authorized payment without capturing it (the buyer is not charged).</summary>
    Task<bool> CloseAsync(string paymentId, decimal amount, CancellationToken cancellationToken);

    /// <summary>Refunds <paramref name="amount"/> of a captured payment; <paramref name="reference"/> makes a retry safe.</summary>
    Task<InstallmentRefund> RefundAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken);
}

/// <summary>The instalment gateways the API knows, by pay type.</summary>
public static class InstallmentMethods
{
    /// <summary>Pay types whose captured money is refunded through the gateway, never to the wallet (F-06 decision 6).</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { "tabby", "tamara" };
}
