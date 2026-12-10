using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Application.Errors;
using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Wallets;

/// <summary><c>GET dashboard/withdrawals</c>: the <c>status</c> filter when given, newest first, 10 a page (decision 1).</summary>
public sealed record ListWithdrawals(string? Status, int Page) : IRequest<WithdrawalPage>;

/// <summary>One page of requests and the total.</summary>
public sealed record WithdrawalPage(IReadOnlyList<WithdrawalView> Items, int Total, int Page);

/// <summary><c>GET dashboard/withdrawals/{id}</c>; 404 for an unknown id.</summary>
public sealed record ShowWithdrawal(string Id) : IRequest<WithdrawalView>;

/// <summary>A request, its bank details and its requester (<c>Dashboard/Client/SimpleClientResource</c>; null once deleted).</summary>
public sealed record WithdrawalView(Withdrawal Withdrawal, WithdrawalBank Bank, ClientView? Client);

/// <summary>The bank details the requester sent (S-049 stores them as JSON); a missing value is null.</summary>
public sealed record WithdrawalBank(string? BankName, string? Branch, string? AccountNumber, string? Iban, string? City);

/// <summary><c>POST dashboard/change_status/{id}</c>: accept (debit) or reject a pending request (decisions 3–5).</summary>
public sealed record DecideWithdrawal(string Id, IValidationData Body, long StaffId, string Locale) : IRequest<WithdrawalDecision>;

/// <summary>The status decided, or Laravel's failure: <see cref="InsufficientBalance"/> or <see cref="Failed"/> (no wallet / requester gone).</summary>
/// <param name="Decided">F-05 decision 7: the decided request and the requester's locale, for the notice (null when the decision failed).</param>
public sealed record WithdrawalDecision(string Status, bool InsufficientBalance, bool Failed, Withdrawal? Decided = null, string RequesterLocale = "en");

/// <summary>F-05 decision 6 (F206): the signed-in account's own requests, newest first.</summary>
public sealed record MyWithdrawals(long UserId, int Page) : IRequest<WithdrawalPage>;

/// <summary>S-050 dashboard withdrawals (R-01 §8.6: a withdrawal debits the deposit wallet only).</summary>
public sealed class WithdrawalHandlers(IAppDb db) :
    IRequestHandler<ListWithdrawals, WithdrawalPage>,
    IRequestHandler<ShowWithdrawal, WithdrawalView>,
    IRequestHandler<DecideWithdrawal, WithdrawalDecision>,
    IRequestHandler<MyWithdrawals, WithdrawalPage>
{
    public const int PerPage = 10;

    public async ValueTask<WithdrawalPage> Handle(ListWithdrawals request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.Withdrawals.AsNoTracking();
        if (!string.IsNullOrEmpty(request.Status) && request.Status != "0")
        {
            var status = request.Status;
            query = query.Where(w => w.Status == status);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Skip((request.Page - 1) * PerPage).Take(PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new WithdrawalPage(await ViewsAsync(rows, cancellationToken).ConfigureAwait(false), total, request.Page);
    }

    public async ValueTask<WithdrawalPage> Handle(MyWithdrawals request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        var query = db.Withdrawals.AsNoTracking().Where(w => w.UserId == userId);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Skip((request.Page - 1) * PerPage).Take(PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new WithdrawalPage([.. rows.Select(w => new WithdrawalView(w, Bank(w.BankData), null))], total, request.Page);
    }

    public async ValueTask<WithdrawalView> Handle(ShowWithdrawal request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = Key(request.Id);
        var row = await db.Withdrawals.AsNoTracking().FirstOrDefaultAsync(w => w.Id == key, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return (await ViewsAsync([row], cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<WithdrawalDecision> Handle(DecideWithdrawal request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The form request validates before the controller looks the request up (pending only, else 404).
        var body = request.Body;
        await LaravelValidator.ValidateAsync(body,
            [new("status", "required|in:accepted,rejected"), new("rejected_reason", "nullable|string|min:3|max:255|required_if:status,rejected")],
            request.Locale, cancellationToken).ConfigureAwait(false);
        var key = Key(request.Id);
        var status = PhpInput.Text(body.Value("status"));
        var reason = status == "rejected" ? PhpInput.Text(body.Value("rejected_reason")) : null;
        var staffId = request.StaffId;

        // Decision 3: the request is decided once — a conditional status change first (Laravel's where status pending … findOrFail → 404);
        // a later refusal rolls it back with the transaction. Decision 5: the reason is stored (R-01 note) and the reviewer recorded.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await db.Withdrawals.Where(w => w.Id == key && w.Status == "pending")
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, status).SetProperty(w => w.Note, reason).SetProperty(w => w.ReviewedByUserId, staffId), cancellationToken)
                .ConfigureAwait(false) == 0)
        {
            throw new ModelNotFoundException();
        }

        if (reason is not null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return await DecidedAsync(key, status, cancellationToken).ConfigureAwait(false);
        }

        var withdrawal = await db.Withdrawals.AsNoTracking().FirstAsync(w => w.Id == key, cancellationToken).ConfigureAwait(false);

        // Laravel reads optional($withdrawal->user)->wallet inside its try: no live requester or no wallet fails (decision 4).
        var userId = withdrawal.UserId;
        var walletId = await db.Wallets.AsNoTracking().Where(w => w.UserId == userId && db.Users.Any(u => u.Id == userId)).Select(w => (long?)w.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (walletId is not { } wallet)
        {
            return new WithdrawalDecision(status, InsufficientBalance: false, Failed: true);
        }

        // Decision 3: the debit is conditional on the balance in the same statement, so two acceptances cannot overdraw.
        var amount = withdrawal.Amount;
        if (await db.Wallets.Where(w => w.Id == wallet && w.Balance >= amount).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance - amount), cancellationToken)
                .ConfigureAwait(false) == 0)
        {
            return new WithdrawalDecision(status, InsufficientBalance: true, Failed: false);
        }

        var after = await db.Wallets.AsNoTracking().Where(w => w.Id == wallet).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
        var bank = Bank(withdrawal.BankData);
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = userId,
            WalletId = wallet,
            Type = "withdrawal",
            BalanceBefore = after + amount,
            BalanceAfter = after,
            Amount = amount,

            // Laravel's bank_data: bank_name, branch, account_number, iban (json_encode).
            BankData = JsonSerializer.Serialize(new Dictionary<string, string?>
            {
                ["bank_name"] = bank.BankName,
                ["branch"] = bank.Branch,
                ["account_number"] = bank.AccountNumber,
                ["iban"] = bank.Iban,
            }),
            AddedByUserId = staffId,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await DecidedAsync(key, status, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>F-05 decision 7: the decided request and its requester's locale.</summary>
    private async Task<WithdrawalDecision> DecidedAsync(long key, string status, CancellationToken cancellationToken)
    {
        var decided = await db.Withdrawals.AsNoTracking().FirstAsync(w => w.Id == key, cancellationToken).ConfigureAwait(false);
        var userId = decided.UserId;
        var locale = await db.Users.IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => u.Locale).FirstAsync(cancellationToken).ConfigureAwait(false);
        return new WithdrawalDecision(status, InsufficientBalance: false, Failed: false, decided, locale);
    }

    /// <summary>The bank details stored by the request (S-049; Laravel's empty-string middleware already turned "" into null).</summary>
    internal static WithdrawalBank Bank(string? json)
    {
        var data = json is null ? null : JsonNode.Parse(json) as JsonObject;
        string? Field(string name) => data?[name]?.GetValue<string>();
        return new WithdrawalBank(Field("bank_name"), Field("branch"), Field("account_number"), Field("iban"), Field("city"));
    }

    private static long Key(string id) => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var key) ? key : -1;

    private async Task<IReadOnlyList<WithdrawalView>> ViewsAsync(IReadOnlyList<Withdrawal> rows, CancellationToken cancellationToken)
    {
        var people = await OrderPeople.LoadAsync(db, rows.Select(w => w.UserId), cancellationToken).ConfigureAwait(false);
        return rows.Select(w => new WithdrawalView(w, Bank(w.BankData), people.GetValueOrDefault(w.UserId))).ToList();
    }
}
