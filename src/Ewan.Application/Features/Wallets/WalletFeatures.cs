using System.Globalization;
using System.Text.Json;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Localization;
using Ewan.Application.Orders;
using Ewan.Application.Payments;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Wallets;

/// <summary>
/// <c>wallet_transations</c> (the latest four and the balance) and <c>all_transations</c> (all), newest first by id. With a
/// <see cref="Page"/> (G-05 decision 1, D14: the provider routes when <c>page</c> is sent), both list that page of every
/// movement, <see cref="WalletHandlers.PerPage"/> a page, and count them.
/// </summary>
public sealed record ListWalletTransactions(long UserId, bool Latest, int? Page = null) : IRequest<WalletHistory>;

/// <summary>The movements and the balance (0 without a wallet); <see cref="Total"/> counts every movement of a paged list.</summary>
public sealed record WalletHistory(IReadOnlyList<WalletTransaction> Transactions, decimal Balance, long Total = 0);

/// <summary><c>POST client|provider/charge</c>: a card top-up of the token user's wallet (decision 1).</summary>
public sealed record ChargeWallet(IValidationData Body, long UserId, bool AsProvider, string Locale) : IRequest<WalletTransaction?>;

/// <summary>
/// <c>POST client|provider/charge/check</c> (Q-04, QC F129; approved addition): the top-up limits checked before the app opens
/// Tap's payment sheet, with <c>charge</c>'s own amount rule and messages. Answers the limits; refusals are the same 422.
/// </summary>
public sealed record CheckCharge(IValidationData Body, bool AsProvider, string Locale) : IRequest<ChargeLimits>;

/// <summary>The top-up bounds: at least <see cref="Min"/>, at most <see cref="Max"/> (<c>setting('max_charge') ?: 10000</c>).</summary>
public sealed record ChargeLimits(decimal Min, decimal Max);

/// <summary><c>POST client|provider/withdrawals</c>: a pending withdrawal request (decision 3); the client's also notifies the staff.</summary>
public sealed record RequestWithdrawal(IValidationData Body, long UserId, bool AsProvider, string Locale) : IRequest<WithdrawalOutcome>;

/// <summary>The created request and the staff to notify, or Laravel's refusal key (balance, another pending request).</summary>
public sealed record WithdrawalOutcome(Withdrawal? Created, string? Refusal, IReadOnlyList<long> StaffIds);

/// <summary><c>GET dashboard/transactions/{user_id}</c>: a user with a wallet; 15 movements a page, newest first.</summary>
public sealed record ShowUserWallet(string UserId, int Page) : IRequest<WalletHistory>;

/// <summary><c>POST dashboard/charge/{user_id}</c>: a staff credit or debit of a user's wallet (decision 4).</summary>
public sealed record AdjustWallet(string UserId, IValidationData Body, long StaffId, string Locale) : IRequest<WalletAdjustment>;

/// <summary>The type done and the amount as sent (for the message), or <see cref="InsufficientBalance"/> when a debit exceeds the balance.</summary>
public sealed record WalletAdjustment(string Type, string Amount, bool InsufficientBalance);

/// <summary>S-049 wallets: history, top-ups, withdrawal requests, staff adjustments (R-01 §7.6, §8.6).</summary>
public sealed class WalletHandlers(IAppDb db, ISettings settings, TimeProvider clock, TapVerifier tap) :
    IRequestHandler<ListWalletTransactions, WalletHistory>,
    IRequestHandler<ChargeWallet, WalletTransaction?>,
    IRequestHandler<CheckCharge, ChargeLimits>,
    IRequestHandler<RequestWithdrawal, WithdrawalOutcome>,
    IRequestHandler<ShowUserWallet, WalletHistory>,
    IRequestHandler<AdjustWallet, WalletAdjustment>
{
    public const int PerPage = 15;

    public async ValueTask<WalletHistory> Handle(ListWalletTransactions request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        var query = db.WalletTransactions.AsNoTracking().Where(t => t.UserId == userId).OrderByDescending(t => t.Id);
        if (request.Page is { } page)
        {
            var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
            var items = await query.Skip((page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
            return new WalletHistory(items, await BalanceAsync(userId, cancellationToken).ConfigureAwait(false), total);
        }

        var transactions = await (request.Latest ? query.Take(4) : query).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new WalletHistory(transactions, await BalanceAsync(userId, cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<WalletTransaction?> Handle(ChargeWallet request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var max = await MaxChargeAsync(cancellationToken).ConfigureAwait(false);
        var userId = request.UserId;
        var reference = PhpInput.Text(body.Value("transaction_id"));

        // Q-04 (QC F129): the app has already charged the card when it posts here. An amount outside the limits is still refused
        // with the same validation answer, but money Tap took (or that cannot be verified) is first kept, uncredited and flagged,
        // for the accountant to refund — never silently dropped.
        if (body.Value("transaction_id") is string { Length: > 0 } && Claimed(body.Value("amount")) is { } claimed && (claimed < ChargeMin || claimed > (decimal)PhpInput.Number(max))
            && !await RecordedAsync(reference, cancellationToken).ConfigureAwait(false))
        {
            var lookup = await tap.LookUpAsync(reference, cancellationToken).ConfigureAwait(false);
            if (lookup.MoneyTaken)
            {
                await KeepAsync(userId, reference, lookup.Charge?.Amount ?? claimed, lookup, cancellationToken).ConfigureAwait(false);
            }
        }

        await LaravelValidator.ValidateAsync(body, ChargeRules(max), request.Locale, cancellationToken, messages: ChargeMessages(request.AsProvider, max, request.Locale))
            .ConfigureAwait(false);
        var amount = (decimal)PhpInput.Number(body.Value("amount"));

        // Decision 1: a gateway transaction credits once (Laravel credited the same id again on every call).
        if (await RecordedAsync(reference, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        try
        {
            // Q-04 (E1): verified with Tap when configured — captured, same amount and currency — else trusted and flagged.
            var lookup = await tap.LookUpAsync(reference, cancellationToken).ConfigureAwait(false);
            if (!lookup.Pays(amount))
            {
                if (lookup.Captured)
                {
                    await KeepAsync(userId, reference, lookup.Charge!.Amount, lookup, cancellationToken).ConfigureAwait(false);
                }

                return null;
            }

            return await TopUpAsync(userId, reference, amount, lookup, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // A concurrent call with the same transaction id won the unique gateway reference: Laravel's failure body.
            return null;
        }
    }

    public async ValueTask<ChargeLimits> Handle(CheckCharge request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var max = await MaxChargeAsync(cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(request.Body, ChargeRules(max).Where(r => r.Key == "amount").ToList(), request.Locale, cancellationToken,
            messages: ChargeMessages(request.AsProvider, max, request.Locale)).ConfigureAwait(false);
        return new ChargeLimits(ChargeMin, (decimal)PhpInput.Number(max));
    }

    /// <summary>The smallest top-up (<c>min:1</c> of ChargeRequest).</summary>
    private const decimal ChargeMin = 1;

    /// <summary>ChargeRequest::rules(): one declaration for <c>charge</c> and <c>charge/check</c>.</summary>
    private static List<KeyValuePair<string, string>> ChargeRules(string max) =>
        [new("transaction_id", "required|string"), new("amount", "required|numeric|min:" + ChargeMin.ToString(CultureInfo.InvariantCulture) + "|max:" + max)];

    /// <summary>The client's ChargeRequest words the bounds itself; the provider's uses the default messages.</summary>
    private static Dictionary<string, string>? ChargeMessages(bool asProvider, string max, string locale) => asProvider
        ? null
        : new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["amount.min"] = LaravelTranslator.Default.Get("api.messages.min_charge_value", locale),
            ["amount.max"] = LaravelTranslator.Default.Get("api.messages.max_charge_value", locale, new Dictionary<string, string> { ["max"] = max }),
        };

    /// <summary>A JSON or form number the <c>numeric</c> rule accepts (PHP <c>is_numeric</c>: never a boolean), else null.</summary>
    internal static decimal? Claimed(object? value) =>
        value is not bool && PhpInput.IsNumeric(PhpInput.Text(value)) ? (decimal)PhpInput.Number(value) : null;

    private Task<bool> RecordedAsync(string reference, CancellationToken cancellationToken) =>
        db.Payments.AnyAsync(p => p.GatewayProvider == "tap" && p.GatewayReference == reference, cancellationToken);

    /// <summary>Money taken but not credited (outside the limits, or another amount/currency than claimed): kept unallocated and flagged.</summary>
    private async Task KeepAsync(long userId, string reference, decimal amount, TapLookup lookup, CancellationToken cancellationToken)
    {
        var wallet = await WalletAsync(userId, cancellationToken).ConfigureAwait(false);
        var payment = TopUpPayment(wallet.Id, userId, reference, amount, lookup);
        payment.Scope = "unallocated";
        payment.NeedsReview = true;
        db.Payments.Add(payment);

        // RecordedAsync ran first; a concurrent call keeping the same id meets the unique gateway reference (deep review 6).
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private Payment TopUpPayment(long walletId, long userId, string reference, decimal amount, TapLookup lookup) => new()
    {
        Purpose = "wallet_topup",
        WalletId = walletId,
        UserId = userId,
        Method = "card",
        Currency = lookup.Charge?.Currency ?? lookup.Currency,
        Amount = amount,
        Status = "captured",
        GatewayProvider = "tap",
        GatewayReference = reference,
        IdempotencyKey = "tap:" + reference,
        NeedsReview = lookup.NeedsReview,
        GatewayResponse = lookup.Charge?.Raw,
        CapturedAt = clock.GetUtcNow().UtcDateTime,
    };

    /// <summary>The top-up payment (flagged for review when unverified), the credit and its ledger movement, in one transaction.</summary>
    private async Task<WalletTransaction> TopUpAsync(long userId, string reference, decimal amount, TapLookup lookup, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var wallet = await WalletAsync(userId, cancellationToken).ConfigureAwait(false);
        var payment = TopUpPayment(wallet.Id, userId, reference, amount, lookup);
        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var after = await CreditAsync(wallet.Id, amount, cancellationToken).ConfigureAwait(false);
        var movement = new WalletTransaction
        {
            UserId = userId,
            WalletId = wallet.Id,
            Type = "charge",
            BalanceBefore = OrderMath.Less(after, amount),
            BalanceAfter = after,
            Amount = amount,
            TransactionId = reference,
            PaymentId = payment.Id,
        };
        db.WalletTransactions.Add(movement);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return movement;
    }

    public async ValueTask<WithdrawalOutcome> Handle(RequestWithdrawal request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body;
        var userId = request.UserId;

        // Laravel's request refuses before validating: the balance against the amount as sent, then another pending request.
        if (!Covers(await BalanceAsync(userId, cancellationToken).ConfigureAwait(false), body.Value("amount")))
        {
            return new WithdrawalOutcome(null, "api.messages.no_balance_withdrawal", []);
        }

        if (await db.Withdrawals.AnyAsync(w => w.UserId == userId && w.Status == "pending", cancellationToken).ConfigureAwait(false))
        {
            return new WithdrawalOutcome(null, "api.messages.you_have_another_withdrawals_request_still_pending", []);
        }

        await LaravelValidator.ValidateAsync(body, request.AsProvider
            ?
            [
                new("amount", "required|numeric|min:1"), new("iban", "required|max:225"), new("bank_name", "required|max:225"), new("city", "nullable|max:225"),
                new("branch", "nullable|max:225"), new("account_number", "required|max:225"),
            ]
            :
            [
                new("amount", "required|numeric|min:1"), new("iban", "required|regex:/^([A-Z]{2})[0-9]/|min:15|max:33"), new("bank_name", "required|max:225"),
                new("city", "nullable|max:225"), new("branch", "nullable|max:225"), new("account_number", "required|min:9|max:18"),
            ], request.Locale, cancellationToken).ConfigureAwait(false);

        string? Field(string key) => body.Value(key) is { } value ? PhpInput.Text(value) : null;
        var withdrawal = new Withdrawal
        {
            UserId = userId,
            Amount = (decimal)PhpInput.Number(body.Value("amount")),
            BankData = JsonSerializer.Serialize(new Dictionary<string, string?>
            {
                ["iban"] = Field("iban"),
                ["bank_name"] = Field("bank_name"),
                ["city"] = Field("city"),
                ["branch"] = Field("branch"),
                ["account_number"] = Field("account_number"),
            }),
        };
        db.Withdrawals.Add(withdrawal);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        // F-05 decision 8 (F228): a provider's request tells the staff as a client's does.
        var staff = await db.Users.AsNoTracking().Where(u => u.AccountType == AccountTypes.Staff).OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new WithdrawalOutcome(withdrawal, null, staff);
    }

    public async ValueTask<WalletHistory> Handle(ShowUserWallet request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var wallet = await OwnedWalletAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        var userId = wallet.UserId;
        var transactions = await db.WalletTransactions.AsNoTracking().Where(t => t.UserId == userId).OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Skip((request.Page - 1) * PerPage).Take(PerPage).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new WalletHistory(transactions, wallet.Balance);
    }

    public async ValueTask<WalletAdjustment> Handle(AdjustWallet request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // The form request validates before the controller looks the user up.
        var body = request.Body;
        await LaravelValidator.ValidateAsync(body,
            [new("type", "required|in:withdrawal,charge"), new("amount", "required|numeric|min:1|max:" + await MaxChargeAsync(cancellationToken).ConfigureAwait(false))],
            request.Locale, cancellationToken).ConfigureAwait(false);
        var wallet = await OwnedWalletAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        var type = PhpInput.Text(body.Value("type"));
        var sent = PhpInput.Text(body.Value("amount"));
        var amount = (decimal)PhpInput.Number(body.Value("amount"));
        var walletId = wallet.Id;

        // Decision 4: the debit is conditional on the balance in the same statement, so two debits cannot overdraw.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var changed = type == "charge"
            ? await db.Wallets.Where(w => w.Id == walletId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance + amount), cancellationToken).ConfigureAwait(false)
            : await db.Wallets.Where(w => w.Id == walletId && w.Balance >= amount)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance - amount), cancellationToken).ConfigureAwait(false);
        if (changed == 0)
        {
            return new WalletAdjustment(type, sent, InsufficientBalance: true);
        }

        var after = await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = wallet.UserId,
            WalletId = walletId,
            Type = type,
            BalanceBefore = type == "charge" ? OrderMath.Less(after, amount) : after + amount,
            BalanceAfter = after,
            Amount = amount,

            // Laravel's bank data: the validated input without amount, type and city — nothing left ("[]").
            BankData = type == "withdrawal" ? "[]" : null,
            AddedByUserId = request.StaffId,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new WalletAdjustment(type, sent, InsufficientBalance: false);
    }

    /// <summary><c>setting('max_charge') ?: 10000</c>.</summary>
    private async Task<string> MaxChargeAsync(CancellationToken cancellationToken)
    {
        var value = await settings.GetAsync("max_charge", "", cancellationToken).ConfigureAwait(false);
        return PhpInput.Truthy(value) ? PhpInput.Text(value) : "10000";
    }

    /// <summary><c>(float) $balance &gt;= $this-&gt;amount</c>: no amount passes (validation then requires it); PHP 8 compares a non-numeric one as text.</summary>
    private static bool Covers(decimal balance, object? amount) => amount switch
    {
        null => true,
        _ when PhpInput.IsNumeric(PhpInput.Text(amount)) => balance >= (decimal)PhpInput.Number(amount),
        _ => string.CompareOrdinal(balance.ToString(CultureInfo.InvariantCulture), PhpInput.Text(amount)) >= 0,
    };

    private async Task<decimal> BalanceAsync(long userId, CancellationToken cancellationToken) =>
        await db.Wallets.Where(w => w.UserId == userId).Select(w => (decimal?)w.Balance).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? 0;

    /// <summary><c>User::whereHas('wallet')-&gt;findOrFail($id)</c>: the wallet of an existing user, else 404.</summary>
    private async Task<Wallet> OwnedWalletAsync(string id, CancellationToken cancellationToken)
    {
        var key = long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;
        return await db.Wallets.AsNoTracking().Where(w => w.UserId == key && db.Users.Any(u => u.Id == key)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
    }

    /// <summary><c>firstOrCreate</c> of the user's wallet.</summary>
    private async Task<Wallet> WalletAsync(long userId, CancellationToken cancellationToken)
    {
        if (await db.Wallets.FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken).ConfigureAwait(false) is { } wallet)
        {
            return wallet;
        }

        wallet = new Wallet { UserId = userId };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return wallet;
    }

    /// <summary>Adds to the balance in one statement and reads the result.</summary>
    private async Task<decimal> CreditAsync(long walletId, decimal amount, CancellationToken cancellationToken)
    {
        await db.Wallets.Where(w => w.Id == walletId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance + amount), cancellationToken).ConfigureAwait(false);
        return await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
    }
}
