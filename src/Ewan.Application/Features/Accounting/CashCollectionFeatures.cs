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

public sealed record PersonBrief(long Id, string Name);

public sealed record CourierBrief(long Id, string Name, string Phone);

/// <summary>F-05 decision 1: a delivered cash order whose cash nobody has recorded yet.</summary>
public sealed record PendingCash(long OrderId, decimal Expected, DateTime? DeliveredAt, CourierBrief? Courier, PersonBrief Client, PersonBrief Provider);

public sealed record PendingCashPage(IReadOnlyList<PendingCash> Items, long Total, decimal Expected, int PerPage, int Page);

/// <summary>F-05 decision 4: a live collection row.</summary>
public sealed record CashView(CashCollection Row, CourierBrief? Courier, PersonBrief RecordedBy);

public sealed record CashPage(IReadOnlyList<CashView> Items, long Total, decimal Expected, decimal Collected, int PerPage, int Page);

public sealed record PendingCashQuery(string? Courier, int Page) : IRequest<PendingCashPage>
{
    public const int PerPage = 15;
}

public sealed record CashCollectionQuery(IValidationData Input, string? Courier, int Page, string Locale) : IRequest<CashPage>;

public sealed record RecordCash(IValidationData Input, long StaffId, string Locale) : IRequest<CashView>;

public sealed record CorrectCash(string CollectionId, IValidationData Input, long StaffId, string Locale) : IRequest<CashView>;

public sealed class CashCollectionHandlers(IAppDb db, TimeProvider clock) :
    IRequestHandler<PendingCashQuery, PendingCashPage>,
    IRequestHandler<CashCollectionQuery, CashPage>,
    IRequestHandler<RecordCash, CashView>,
    IRequestHandler<CorrectCash, CashView>
{
    private static readonly string[] Collectable = ["delivered", "finished"];
    private const string Amount = @"required|numeric|min:0|regex:/^\d+(\.\d{1,2})?$/";

    public async ValueTask<PendingCashPage> Handle(PendingCashQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Courier(Uncollected(), request.Courier);
        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var expected = await query.SumAsync(o => o.Total, cancellationToken).ConfigureAwait(false);
        var page = await query.OrderBy(o => o.DeliveredAt).ThenBy(o => o.Id).Skip((request.Page - 1) * PendingCashQuery.PerPage).Take(PendingCashQuery.PerPage)
            .Select(o => new PendingCash(o.Id, o.Total, o.DeliveredAt,
                db.DeliveryAgents.Where(a => a.Id == o.DeliveryAgentId).Select(a => new CourierBrief(a.Id, a.Name, a.Phone)).FirstOrDefault(),
                db.Users.IgnoreQueryFilters().Where(u => u.Id == o.UserId).Select(u => new PersonBrief(u.Id, u.FullName)).First(),
                db.Users.IgnoreQueryFilters().Where(u => u.Id == o.ProviderUserId).Select(u => new PersonBrief(u.Id, u.FullName)).First()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PendingCashPage(page, total, expected, PendingCashQuery.PerPage, request.Page);
    }

    public async ValueTask<CashPage> Handle(CashCollectionQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await LaravelValidator.ValidateAsync(request.Input, [new("from", "nullable|date"), new("to", "nullable|date")], request.Locale, cancellationToken).ConfigureAwait(false);
        var from = request.Input.Value("from") is { } f ? PhpInput.Text(f) : "";
        var to = request.Input.Value("to") is { } t ? PhpInput.Text(t) : null;
        var (start, end) = from.Length == 0 && to is null ? (DateTime.MinValue, DateTime.MaxValue) : OrderQueries.Window(clock, from, to)!.Value;
        var query = Live().Where(c => c.CollectedAt >= start && c.CollectedAt < end);
        if (PhpInput.Truthy(request.Courier))
        {
            var courier = request.Courier == "none" ? (long?)null : OrderQueries.Key(request.Courier!);
            query = query.Where(c => c.DeliveryAgentId == courier);
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var expected = await query.SumAsync(c => c.ExpectedAmount, cancellationToken).ConfigureAwait(false);
        var collected = await query.SumAsync(c => c.CollectedAmount, cancellationToken).ConfigureAwait(false);
        var rows = await query.OrderByDescending(c => c.CollectedAt).ThenByDescending(c => c.Id).Skip((request.Page - 1) * PendingCashQuery.PerPage).Take(PendingCashQuery.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CashPage(await ViewsAsync(rows, cancellationToken).ConfigureAwait(false), total, expected, collected, PendingCashQuery.PerPage, request.Page);
    }

    public async ValueTask<CashView> Handle(RecordCash request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var orderId = input.Value("order_id") is { } raw ? OrderQueries.Key(PhpInput.Text(raw)) : -1;
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken).ConfigureAwait(false);
        await LaravelValidator.ValidateAsync(input,
            [new("order_id", "required|custom"), new("collected_amount", Amount), new("note", "nullable|string|max:1000")], request.Locale, cancellationToken,
            custom: async (_, _, ct) =>
                order is not null && order.PayType == "cash" && Collectable.Contains(order.Status) && !await Live().AnyAsync(c => c.OrderId == orderId, ct).ConfigureAwait(false)
                    ? null
                    : Text("dashboard.messages.cash_not_collectable", request.Locale)).ConfigureAwait(false);
        var amount = Money(input);
        Refuse(amount != order!.Total && input.Value("note") is null, "note", "dashboard.messages.cash_note_required", request.Locale);

        // Decision 2: lock the order first, so a second submission waits and then finds the first one's row.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(s => s.SetProperty(o => o.UpdatedAt, o => o.UpdatedAt), cancellationToken).ConfigureAwait(false);
        Refuse(await Live().AnyAsync(c => c.OrderId == orderId, cancellationToken).ConfigureAwait(false), "order_id", "dashboard.messages.cash_not_collectable", request.Locale);
        var row = new CashCollection
        {
            OrderId = orderId,
            ExpectedAmount = order.Total,
            CollectedAmount = amount,
            DeliveryAgentId = order.DeliveryAgentId,
            CollectedAt = clock.GetUtcNow().UtcDateTime,
            RecordedByUserId = request.StaffId,
            Note = input.Value("note") as string,
        };
        db.CashCollections.Add(row);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (await ViewsAsync([row], cancellationToken).ConfigureAwait(false))[0];
    }

    public async ValueTask<CashView> Handle(CorrectCash request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = OrderQueries.Key(request.CollectionId);
        var original = await db.CashCollections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input, [new("collected_amount", Amount), new("note", "required|string|max:1000")], request.Locale, cancellationToken).ConfigureAwait(false);

        // Decision 3: rows are never edited; the correction points to the live row it replaces, which the order lock keeps unique.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var orderId = original.OrderId;
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(s => s.SetProperty(o => o.UpdatedAt, o => o.UpdatedAt), cancellationToken).ConfigureAwait(false);
        Refuse(await db.CashCollections.AnyAsync(c => c.CorrectsCollectionId == id, cancellationToken).ConfigureAwait(false), "collection",
            "dashboard.messages.cash_already_corrected", request.Locale);
        var row = new CashCollection
        {
            OrderId = orderId,
            ExpectedAmount = original.ExpectedAmount,
            CollectedAmount = Money(input),
            DeliveryAgentId = original.DeliveryAgentId,
            CollectedAt = clock.GetUtcNow().UtcDateTime,
            RecordedByUserId = request.StaffId,
            Note = PhpInput.Text(input.Value("note")),
            CorrectsCollectionId = id,
        };
        db.CashCollections.Add(row);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (await ViewsAsync([row], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <summary>R-01 §7.8: a row no later row corrects.</summary>
    private IQueryable<CashCollection> Live() => db.CashCollections.AsNoTracking().Where(c => !db.CashCollections.Any(n => n.CorrectsCollectionId == c.Id));

    /// <summary>Decision 1: delivered or finished cash orders without a live collection.</summary>
    private IQueryable<Order> Uncollected() => db.Orders.AsNoTracking()
        .Where(o => o.PayType == "cash" && Collectable.Contains(o.Status) && !Live().Any(c => c.OrderId == o.Id));

    private static IQueryable<Order> Courier(IQueryable<Order> query, string? courier)
    {
        if (!PhpInput.Truthy(courier))
        {
            return query;
        }

        var id = courier == "none" ? (long?)null : OrderQueries.Key(courier!);
        return query.Where(o => o.DeliveryAgentId == id);
    }

    private async Task<List<CashView>> ViewsAsync(List<CashCollection> rows, CancellationToken cancellationToken)
    {
        var courierIds = rows.Select(r => r.DeliveryAgentId).ToList();
        var staffIds = rows.Select(r => r.RecordedByUserId).ToList();
        var couriers = await db.DeliveryAgents.AsNoTracking().Where(a => courierIds.Contains(a.Id)).Select(a => new CourierBrief(a.Id, a.Name, a.Phone))
            .ToDictionaryAsync(a => a.Id, cancellationToken).ConfigureAwait(false);
        var staff = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => staffIds.Contains(u.Id)).Select(u => new PersonBrief(u.Id, u.FullName))
            .ToDictionaryAsync(u => u.Id, cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new CashView(r, couriers.GetValueOrDefault(r.DeliveryAgentId ?? 0), staff[r.RecordedByUserId]))];
    }

    private static decimal Money(IValidationData input) =>
        decimal.Parse(PhpInput.Text(input.Value("collected_amount")), System.Globalization.CultureInfo.InvariantCulture);

    private static string Text(string key, string locale) => LaravelTranslator.Default.Get(key, locale);

    private static void Refuse(bool refused, string key, string message, string locale)
    {
        if (refused)
        {
            throw new LaravelValidationException([new(key, [Text(message, locale)])]);
        }
    }
}
