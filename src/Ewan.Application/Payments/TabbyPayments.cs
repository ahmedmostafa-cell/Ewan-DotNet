namespace Ewan.Application.Payments;

/// <summary>One line of a Tabby checkout session (F-06: one per order, priced at the order total).</summary>
public sealed record TabbyItem(string Title, int Quantity, decimal UnitPrice, string Reference);

/// <summary>What a Tabby checkout session is created with (F-06 decision 3).</summary>
public sealed record TabbySessionRequest(decimal Amount, string Currency, string Reference, string Language, string BuyerName, string BuyerPhone, string? BuyerEmail,
    IReadOnlyList<TabbyItem> Items);

/// <summary>Tabby's answer to a session: created (then always with the payment id and the page the buyer opens) or rejected.</summary>
public sealed record TabbySession(bool Created, string? PaymentId, string? WebUrl, string Raw);

/// <summary>A Tabby payment as <c>GET payments/{id}</c> answers it; <see cref="Raw"/> keeps only the checked fields.</summary>
public sealed record TabbyPayment(string Id, string Status, decimal Amount, string Currency, string Raw);

/// <summary>How Tabby answered a refund: done, refused for good (4xx), or not answered (timeout, 5xx) and to be retried.</summary>
public enum TabbyRefundOutcome
{
    Succeeded,
    Rejected,
    Retry,
}

public sealed record TabbyRefund(TabbyRefundOutcome Outcome, string? RefundId = null);

/// <summary>Tabby's payments API (Infrastructure <c>TabbyGateway</c>, configuration section <c>Tabby</c>, F-06).</summary>
public interface ITabbyGateway
{
    /// <summary><c>Tabby:SecretKey</c> is set. Unset: Tabby is not offered at all (decision 1).</summary>
    bool Enabled { get; }

    /// <summary>The currency sessions are created in (<c>Tabby:Currency</c>, SAR).</summary>
    string Currency { get; }

    /// <summary>The header Tabby sends with each webhook (<c>Tabby:WebhookHeader</c>).</summary>
    string WebhookHeader { get; }

    /// <summary>The webhook header carries the configured secret (constant-time comparison; never true without a secret).</summary>
    bool WebhookAuthorized(string? value);

    /// <summary>The payment id and (upper-case) status a webhook body names; null for a body without them.</summary>
    (string PaymentId, string Status)? ReadWebhook(string body);

    /// <summary>A checkout session, or null when Tabby cannot be asked or answers something unreadable.</summary>
    Task<TabbySession?> CreateSessionAsync(TabbySessionRequest request, CancellationToken cancellationToken);

    /// <summary>The payment, or null when Tabby does not know it or cannot be asked.</summary>
    Task<TabbyPayment?> FindAsync(string paymentId, CancellationToken cancellationToken);

    /// <summary>Captures <paramref name="amount"/> of an authorized payment; false when Tabby did not confirm it.</summary>
    Task<bool> CaptureAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken);

    /// <summary>Closes an authorized payment without capturing it (the buyer is not charged).</summary>
    Task<bool> CloseAsync(string paymentId, CancellationToken cancellationToken);

    /// <summary>Refunds <paramref name="amount"/> of a captured payment; <paramref name="reference"/> makes a retry safe.</summary>
    Task<TabbyRefund> RefundAsync(string paymentId, decimal amount, string reference, CancellationToken cancellationToken);
}
