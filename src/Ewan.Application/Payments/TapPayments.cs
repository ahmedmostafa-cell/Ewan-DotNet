using Ewan.Application.Orders;
using Microsoft.Extensions.Logging;

namespace Ewan.Application.Payments;

/// <summary>A Tap charge as <c>GET /v2/charges/{id}</c> answers it; <see cref="Raw"/> is the answer kept on the payment row.</summary>
public sealed record TapCharge(string Id, string Status, decimal Amount, string Currency, string Raw);

/// <summary>Tap's charges API (Infrastructure <c>TapGateway</c>, configuration section <c>Tap</c>).</summary>
public interface ITapGateway
{
    /// <summary><c>Tap:SecretKey</c> is set: payments are verified with Tap. Unset: trusted and flagged for review (E1, Q-04).</summary>
    bool Enabled { get; }

    /// <summary>The currency the app charges in (<c>Tap:Currency</c>, SAR: the Flutter app's <c>transactionCurrency</c>).</summary>
    string Currency { get; }

    /// <summary>The charge, or null when Tap does not know the id or cannot be asked (timeout, error answer, unreadable body).</summary>
    Task<TapCharge?> FindChargeAsync(string chargeId, CancellationToken cancellationToken);
}

/// <summary>
/// What Tap says about a transaction id the app sent (Q-04, QC F114 / escalation E1). Without a secret key nothing is
/// asked (<see cref="Enabled"/> false): the payment is trusted as Laravel trusted it and flagged for review.
/// </summary>
public sealed record TapLookup(bool Enabled, TapCharge? Charge, string Currency)
{
    /// <summary>Tap captured the money (the charge's final success state).</summary>
    public bool Captured => Charge is { } charge && string.Equals(charge.Status, "CAPTURED", StringComparison.OrdinalIgnoreCase);

    /// <summary>Money may have been taken: always when unverified (we cannot know), else only a captured charge.</summary>
    public bool MoneyTaken => !Enabled || Captured;

    /// <summary>The payment is trusted without verification: the row is flagged for the accountant.</summary>
    public bool NeedsReview => !Enabled;

    /// <summary>The id pays <paramref name="amount"/>: unverified (today's behaviour), or captured in the app's currency for that amount (to the cent).</summary>
    public bool Pays(decimal amount) => !Enabled || (Captured && string.Equals(Charge!.Currency, Currency, StringComparison.OrdinalIgnoreCase)
        && OrderMath.Round(Charge.Amount) == OrderMath.Round(amount));
}

/// <summary>Looks a transaction id up with Tap when verification is configured; logs every payment it cannot verify.</summary>
public sealed partial class TapVerifier(ITapGateway gateway, ILogger<TapVerifier> logger)
{
    public async Task<TapLookup> LookUpAsync(string reference, CancellationToken cancellationToken)
    {
        if (!gateway.Enabled)
        {
            LogUnverified(logger, reference);
            return new TapLookup(false, null, gateway.Currency);
        }

        var lookup = new TapLookup(true, await gateway.FindChargeAsync(reference, cancellationToken).ConfigureAwait(false), gateway.Currency);
        if (!lookup.Captured)
        {
            LogNotCaptured(logger, reference, lookup.Charge?.Status ?? "unknown");
        }

        return lookup;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tap verification is off (Tap:SecretKey unset): transaction {Reference} trusted and flagged for review")]
    private static partial void LogUnverified(ILogger logger, string reference);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tap transaction {Reference} is not a captured charge (status {Status}): payment refused")]
    private static partial void LogNotCaptured(ILogger logger, string reference, string status);
}
