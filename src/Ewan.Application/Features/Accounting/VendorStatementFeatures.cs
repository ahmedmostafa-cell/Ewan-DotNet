using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Accounting;

/// <summary>F-04 decision 1: a vendor's figures for a period; <see cref="Balance"/> is all-time (owed to the vendor now).</summary>
public sealed record VendorFigures(
    int OrdersCount, decimal OrdersTotal, int DeliveredCount, decimal Sales, decimal Commission, decimal Returns, decimal CashCollected, decimal Paid, decimal Balance);

public sealed record VendorBrief(long Id, string Name, string? StoreName, string PhoneCode, string Phone);

public sealed record VendorRow(VendorBrief Vendor, VendorFigures Figures);

public sealed record VendorPage(IReadOnlyList<VendorRow> Items, long Total, int PerPage, int Page);

public sealed record LedgerLine(VendorLedgerEntry Entry, VendorPayout? Payout);

public sealed record VendorStatement(VendorRow Row, IReadOnlyList<LedgerLine> Entries, long EntriesTotal, int PerPage, int Page);

/// <summary>The period of decisions 1–2: <c>from</c>/<c>to</c> Riyadh dates, both optional.</summary>
public sealed record StatementPeriod(string? From, string? To);

public sealed record VendorPageQuery(IValidationData Input, string? Keyword, bool HasBalance, int Page, string Locale) : IRequest<VendorPage>
{
    public const int PerPage = 15;
}

public sealed record VendorStatementQuery(string ProviderId, IValidationData Input, int Page, string Locale) : IRequest<VendorStatement>
{
    public const int PerPage = 20;
}

/// <summary>F-04 decision 3: the accountant records a payout to the vendor.</summary>
public sealed record RecordVendorPayout(string ProviderId, IValidationData Input, long StaffId, string Locale) : IRequest<VendorRow>;

public sealed class VendorStatementHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<VendorPageQuery, VendorPage>,
    IRequestHandler<VendorStatementQuery, VendorStatement>,
    IRequestHandler<RecordVendorPayout, VendorRow>
{
    private static readonly string[] NotTaken = ["client_cancel", "provider_cancel", "provider_reject"];
    private static readonly KeyValuePair<string, string>[] PeriodRules = [new("from", "nullable|date"), new("to", "nullable|date")];

    public async ValueTask<VendorPage> Handle(VendorPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (start, end) = await PeriodAsync(request.Input, request.Locale, cancellationToken).ConfigureAwait(false);
        var vendors = Vendors();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            vendors = vendors.Where(u => u.FullName.Contains(keyword) || u.Phone.Contains(keyword) || (u.Provider != null && u.Provider.StoreName!.Contains(keyword)));
        }

        if (request.HasBalance)
        {
            vendors = vendors.Where(u => db.VendorLedgerEntries.Where(e => e.ProviderUserId == u.Id).Sum(e => (decimal?)e.Amount) > 0);
        }

        var total = await vendors.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var page = await vendors
            .OrderByDescending(u => db.VendorLedgerEntries.Where(e => e.ProviderUserId == u.Id).Sum(e => (decimal?)e.Amount) ?? 0).ThenBy(u => u.Id)
            .Skip((request.Page - 1) * VendorPageQuery.PerPage).Take(VendorPageQuery.PerPage)
            .Select(Brief()).ToListAsync(cancellationToken).ConfigureAwait(false);
        var figures = await FiguresAsync([.. page.Select(v => v.Id)], start, end, cancellationToken).ConfigureAwait(false);
        return new VendorPage([.. page.Select(v => new VendorRow(v, figures[v.Id]))], total, VendorPageQuery.PerPage, request.Page);
    }

    public async ValueTask<VendorStatement> Handle(VendorStatementQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var vendor = await VendorAsync(request.ProviderId, cancellationToken).ConfigureAwait(false);
        var (start, end) = await PeriodAsync(request.Input, request.Locale, cancellationToken).ConfigureAwait(false);
        var id = vendor.Id;
        var entries = db.VendorLedgerEntries.AsNoTracking().Where(e => e.ProviderUserId == id && e.CreatedAt >= start && e.CreatedAt < end);
        var total = await entries.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var lines = await entries.OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Skip((request.Page - 1) * VendorStatementQuery.PerPage).Take(VendorStatementQuery.PerPage)
            .Select(e => new LedgerLine(e, db.VendorPayouts.FirstOrDefault(p => p.Id == e.VendorPayoutId)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var figures = await FiguresAsync([id], start, end, cancellationToken).ConfigureAwait(false);
        return new VendorStatement(new VendorRow(vendor, figures[id]), lines, total, VendorStatementQuery.PerPage, request.Page);
    }

    public async ValueTask<VendorRow> Handle(RecordVendorPayout request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var vendor = await VendorAsync(request.ProviderId, cancellationToken).ConfigureAwait(false);
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input,
        [
            new("amount", @"required|numeric|gt:0|regex:/^\d+(\.\d{1,2})?$/"),
            new("method", "required|string|in:bank_transfer,cash"),
            new("reference", "nullable|string|max:255"),
            new("note", "nullable|string|max:1000"),
        ], request.Locale, cancellationToken).ConfigureAwait(false);
        var amount = decimal.Parse(PhpInput.Text(input.Value("amount")), System.Globalization.CultureInfo.InvariantCulture);
        var id = vendor.Id;

        // Decision 3: lock the vendor's row first, so a second payout waits and then sees the first one's ledger entry.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Users.IgnoreQueryFilters().Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.UpdatedAt, u => u.UpdatedAt), cancellationToken)
            .ConfigureAwait(false);
        var balance = await db.VendorLedgerEntries.Where(e => e.ProviderUserId == id).SumAsync(e => e.Amount, cancellationToken).ConfigureAwait(false);
        if (amount > balance)
        {
            throw new LaravelValidationException([new("amount", [LaravelTranslator.Default.Get("dashboard.messages.payout_over_balance", request.Locale)])]);
        }

        var payout = new VendorPayout
        {
            ProviderUserId = id,
            Amount = amount,
            Method = PhpInput.Text(input.Value("method")),
            RecordedByUserId = request.StaffId,
            Reference = input.Value("reference") as string,
            Note = input.Value("note") as string,
        };
        db.VendorPayouts.Add(payout);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        db.VendorLedgerEntries.Add(new VendorLedgerEntry
        {
            ProviderUserId = id,
            Type = "payout",
            Amount = -amount,
            VendorPayoutId = payout.Id,
            SourceKey = $"payout:{payout.Id}",
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var figures = await FiguresAsync([id], DateTime.MinValue, DateTime.MaxValue, cancellationToken).ConfigureAwait(false);
        return new VendorRow(vendor, figures[id]);
    }

    /// <summary>Providers, deleted ones only when they have ledger rows (their earnings stay accountable).</summary>
    private IQueryable<User> Vendors() => db.Users.IgnoreQueryFilters().AsNoTracking()
        .Where(u => u.AccountType == AccountTypes.Provider && (u.DeletedAt == null || db.VendorLedgerEntries.Any(e => e.ProviderUserId == u.Id)));

    private static System.Linq.Expressions.Expression<Func<User, VendorBrief>> Brief() =>
        u => new VendorBrief(u.Id, u.FullName, u.Provider != null ? u.Provider.StoreName : null, u.PhoneCode, u.Phone);

    private async Task<VendorBrief> VendorAsync(string providerId, CancellationToken cancellationToken)
    {
        var id = OrderQueries.Key(providerId);
        return await Vendors().Where(u => u.Id == id).Select(Brief()).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
    }

    /// <summary>Decision 1: validated <c>from</c>/<c>to</c> → UTC bounds; no dates = all time.</summary>
    private async Task<(DateTime Start, DateTime End)> PeriodAsync(IValidationData input, string locale, CancellationToken cancellationToken)
    {
        await LaravelValidator.ValidateAsync(input, PeriodRules, locale, cancellationToken).ConfigureAwait(false);
        var from = input.Value("from") is { } f ? PhpInput.Text(f) : "";
        var to = input.Value("to") is { } t ? PhpInput.Text(t) : null;
        return from.Length == 0 && to is null ? (DateTime.MinValue, DateTime.MaxValue) : OrderQueries.Window(clock, from, to)!.Value;
    }

    /// <summary>Decision 1: the figures of each vendor in <paramref name="ids"/>, a few grouped queries in all.</summary>
    private async Task<Dictionary<long, VendorFigures>> FiguresAsync(List<long> ids, DateTime start, DateTime end, CancellationToken cancellationToken)
    {
        var orders = await db.Orders.AsNoTracking()
            .Where(o => ids.Contains(o.ProviderUserId) && o.CreatedAt >= start && o.CreatedAt < end && !NotTaken.Contains(o.Status))
            .GroupBy(o => o.ProviderUserId).Select(g => new { g.Key, Count = g.Count(), Total = g.Sum(o => o.Total) })
            .ToDictionaryAsync(g => g.Key, cancellationToken).ConfigureAwait(false);
        var ledger = await db.VendorLedgerEntries.AsNoTracking()
            .Where(e => ids.Contains(e.ProviderUserId) && e.CreatedAt >= start && e.CreatedAt < end)
            .GroupBy(e => new { e.ProviderUserId, e.Type }).Select(g => new { g.Key.ProviderUserId, g.Key.Type, Count = g.Count(), Sum = g.Sum(e => e.Amount) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var balances = await db.VendorLedgerEntries.AsNoTracking().Where(e => ids.Contains(e.ProviderUserId))
            .GroupBy(e => e.ProviderUserId).Select(g => new { g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(g => g.Key, g => g.Sum, cancellationToken).ConfigureAwait(false);

        // A correction row replaces the row it corrects (R-01 §7.8): only rows no later row corrects count.
        var cash = await db.CashCollections.AsNoTracking()
            .Where(c => c.CollectedAt >= start && c.CollectedAt < end && !db.CashCollections.Any(n => n.CorrectsCollectionId == c.Id))
            .Join(db.Orders.Where(o => ids.Contains(o.ProviderUserId)), c => c.OrderId, o => o.Id, (c, o) => new { o.ProviderUserId, c.CollectedAmount })
            .GroupBy(x => x.ProviderUserId).Select(g => new { g.Key, Sum = g.Sum(x => x.CollectedAmount) })
            .ToDictionaryAsync(g => g.Key, g => g.Sum, cancellationToken).ConfigureAwait(false);

        return ids.ToDictionary(id => id, id =>
        {
            var rows = ledger.Where(l => l.ProviderUserId == id).ToList();
            decimal Sum(params string[] types) => rows.Where(r => types.Contains(r.Type)).Sum(r => r.Sum);
            var taken = orders.GetValueOrDefault(id);
            return new VendorFigures(
                taken?.Count ?? 0, taken?.Total ?? 0, rows.Where(r => r.Type == "sale").Sum(r => r.Count), Sum("sale"), Sum("commission", "commission_reversal"),
                Sum("sale_reversal"), cash.GetValueOrDefault(id), -Sum("payout"), balances.GetValueOrDefault(id));
        });
    }
}
