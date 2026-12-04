namespace Ewan.Domain.Model;

/// <summary>Client wallets and the provider deposit wallet (R-01 §8.6); one per user.</summary>
public class Wallet : Entity
{
    public long UserId { get; set; }

    public decimal Balance { get; set; }
}

/// <summary>Wallet ledger; types the apps show: charge, withdrawal (plus purchase, refund, adjustment).</summary>
public class WalletTransaction : Entity
{
    public long UserId { get; set; }

    public long WalletId { get; set; }

    public string Type { get; set; } = "";

    public decimal BalanceBefore { get; set; }

    public decimal BalanceAfter { get; set; }

    public decimal Amount { get; set; }

    public string? TransactionId { get; set; }

    public long? OrderId { get; set; }

    public long? PaymentId { get; set; }

    /// <summary>Bank details (JSON) for withdrawals.</summary>
    public string? BankData { get; set; }

    public long? AddedByUserId { get; set; }
}

/// <summary>A payment attempt with an explicit purpose and owner (R-01 §7.6, §8.1, §8.5, §9).</summary>
public class Payment : Entity
{
    /// <summary>checkout, order, wallet_topup.</summary>
    public string Purpose { get; set; } = "";

    public long? CheckoutId { get; set; }

    public long? OrderId { get; set; }

    public long? WalletId { get; set; }

    public long UserId { get; set; }

    /// <summary>wallet, cash, card, tabby, tamara.</summary>
    public string Method { get; set; } = "";

    public string Currency { get; set; } = "SAR";

    public decimal Amount { get; set; }

    /// <summary>initiated, authorized, captured, failed, cancelled (captured is final).</summary>
    public string Status { get; set; } = "initiated";

    /// <summary>Resolved scope (checkout / order / unallocated) — immutable once set.</summary>
    public string? Scope { get; set; }

    public string? GatewayProvider { get; set; }

    public string? GatewayReference { get; set; }

    public string IdempotencyKey { get; set; } = "";

    public bool NeedsReview { get; set; }

    /// <summary>Raw gateway response (JSON).</summary>
    public string? GatewayResponse { get; set; }

    public DateTime? CapturedAt { get; set; }

    public List<PaymentAllocation> Allocations { get; } = [];
}

public class PaymentAllocation : Entity
{
    public long PaymentId { get; set; }

    public long OrderId { get; set; }

    public decimal Amount { get; set; }
}

/// <summary>Each gateway webhook/callback, applied once (unique per gateway and event id).</summary>
public class PaymentEvent : Entity
{
    public string GatewayProvider { get; set; } = "";

    public string EventId { get; set; } = "";

    public long? PaymentId { get; set; }

    public string Payload { get; set; } = "";

    public DateTime? ProcessedAt { get; set; }
}

public class Refund : Entity
{
    public long PaymentId { get; set; }

    public long? PaymentAllocationId { get; set; }

    public long? OrderId { get; set; }

    public long? ReturnId { get; set; }

    public decimal Amount { get; set; }

    public string? Reason { get; set; }

    /// <summary>requested, succeeded, failed.</summary>
    public string Status { get; set; } = "requested";

    public string OperationKey { get; set; } = "";

    public string? GatewayRefundId { get; set; }
}

/// <summary>Vendor earnings: sale, commission, reversal, payout — the accountant's statement (R-01 §8.6).</summary>
public class VendorLedgerEntry : Entity
{
    public long ProviderUserId { get; set; }

    /// <summary>sale, commission, sale_reversal, commission_reversal, payout.</summary>
    public string Type { get; set; } = "";

    /// <summary>Signed amount (+ owed to the vendor, − deducted/paid).</summary>
    public decimal Amount { get; set; }

    public long? OrderId { get; set; }

    public long? ReturnId { get; set; }

    public long? VendorPayoutId { get; set; }

    public long? ReversesEntryId { get; set; }

    /// <summary>Unique key of the business event that caused the entry (no double posting).</summary>
    public string SourceKey { get; set; } = "";
}

public class VendorPayout : Entity
{
    public long ProviderUserId { get; set; }

    public decimal Amount { get; set; }

    public string Method { get; set; } = "";

    public string? Reference { get; set; }

    public long RecordedByUserId { get; set; }

    public string? Note { get; set; }
}

/// <summary>Cash collected on delivery and recorded by the accountant (R-01 §7.8).</summary>
public class CashCollection : Entity
{
    public long OrderId { get; set; }

    public decimal ExpectedAmount { get; set; }

    public decimal CollectedAmount { get; set; }

    public string Currency { get; set; } = "SAR";

    public long? DeliveryAgentId { get; set; }

    public DateTime CollectedAt { get; set; }

    public long RecordedByUserId { get; set; }

    public long? CorrectsCollectionId { get; set; }

    public string? Note { get; set; }
}

/// <summary>Withdrawal requests from a wallet (client or provider deposit wallet).</summary>
public class Withdrawal : Entity
{
    public long UserId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "SAR";

    /// <summary>Bank details (JSON).</summary>
    public string? BankData { get; set; }

    /// <summary>pending, accepted, rejected.</summary>
    public string Status { get; set; } = "pending";

    public long? ReviewedByUserId { get; set; }

    public string? Note { get; set; }
}
