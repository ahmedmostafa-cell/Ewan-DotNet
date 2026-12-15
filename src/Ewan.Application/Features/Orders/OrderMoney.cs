using System.Globalization;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Coupons;
using Ewan.Application.Orders;
using Ewan.Application.Payments;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>What leaves an order when it is cancelled or rejected: its stock goes back, its captured money is refunded.</summary>
internal static class OrderMoney
{
    /// <summary>Restocks the order's lines (listing and product variant) and refunds its captured, unrefunded allocations.</summary>
    internal static async Task ReleaseAsync(IAppDb db, long orderId, long clientId, string reason, CancellationToken cancellationToken)
    {
        var items = await db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var item in items)
        {
            await RestockAsync(db, item.ProviderListingVariantId, item.Quantity, cancellationToken).ConfigureAwait(false);
        }

        await RefundAsync(db, orderId, clientId, null, reason, string.Create(CultureInfo.InvariantCulture, $"{reason}:{orderId}"), null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Puts <paramref name="quantity"/> back on the listing variant and on its product variant (atomic increments).</summary>
    internal static async Task RestockAsync(IAppDb db, long variantId, int quantity, CancellationToken cancellationToken)
    {
        await db.ProviderListingVariants.Where(v => v.Id == variantId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity + quantity), cancellationToken).ConfigureAwait(false);
        var productVariantId = await db.ProviderListingVariants.Where(v => v.Id == variantId).Select(v => v.ProductVariantId)
            .FirstAsync(cancellationToken).ConfigureAwait(false);
        await db.ProductVariants.IgnoreQueryFilters().Where(v => v.Id == productVariantId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity + quantity), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// S-044 decision 4 (R-01 §7.6/§8.4): the order's captured allocations are refunded to the client's wallet as a <c>charge</c>, each
    /// up to what it has left after earlier refunds — all of it, or at most <paramref name="limit"/> in total (a return, S-047);
    /// nothing captured, nothing credited. Each refund's operation key is <paramref name="key"/> and the allocation id. Returns the amount credited.
    /// </summary>
    internal static async Task<decimal> RefundAsync(IAppDb db, long orderId, long userId, decimal? limit, string reason, string key, long? returnId,
        CancellationToken cancellationToken)
    {
        var allocations = (await db.PaymentAllocations.AsNoTracking().Where(a => a.OrderId == orderId)
            .Join(db.Payments.Where(p => p.Status == "captured"), a => a.PaymentId, p => p.Id, (a, p) => new { Allocation = a, p.Method })
            .Select(a => new { a.Allocation, a.Method, Refunded = db.Refunds.Where(r => r.PaymentAllocationId == a.Allocation.Id).Sum(r => (decimal?)r.Amount) ?? 0 })
            .OrderBy(a => a.Allocation.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(a => (a.Allocation, a.Method, Left: a.Allocation.Amount - a.Refunded)).Where(a => a.Left > 0).ToList();
        var wanted = limit ?? allocations.Sum(a => a.Left);
        if (allocations.Count == 0)
        {
            return 0;
        }

        var walletId = await WalletIdAsync(db, userId, cancellationToken).ConfigureAwait(false);
        var credited = 0m;
        foreach (var (allocation, method, left) in allocations)
        {
            // An atomic credit: a concurrent wallet movement is never overwritten.
            var amount = Math.Min(left, wanted - credited);
            if (amount <= 0)
            {
                break;
            }

            credited += amount;
            var operationKey = string.Create(CultureInfo.InvariantCulture, $"{key}:{allocation.Id}");

            // F-06 decision 6 (Tabby, F-07 Tamara): instalment money goes back to the gateway (sent by the refund worker), never to the wallet.
            if (InstallmentMethods.All.Contains(method))
            {
                db.Refunds.Add(new Refund
                {
                    PaymentId = allocation.PaymentId,
                    PaymentAllocationId = allocation.Id,
                    OrderId = orderId,
                    ReturnId = returnId,
                    Amount = amount,
                    Reason = reason,
                    Status = "requested",
                    OperationKey = operationKey,
                });
                continue;
            }

            await CreditAsync(db, walletId, userId, amount, orderId, allocation.PaymentId, cancellationToken).ConfigureAwait(false);
            db.Refunds.Add(new Refund
            {
                PaymentId = allocation.PaymentId,
                PaymentAllocationId = allocation.Id,
                OrderId = orderId,
                ReturnId = returnId,
                Amount = amount,
                Reason = reason,
                Status = "succeeded",
                OperationKey = operationKey,
            });
        }

        return credited;
    }

    /// <summary>
    /// G-08 decision 3 (front-end question on cash returns): a cash order has no captured payment, so <see cref="RefundAsync"/> finds
    /// nothing; the client paid the courier on delivery, so an accepted return line of a cash order credits the wallet directly.
    /// </summary>
    internal static async Task CreditCashReturnAsync(IAppDb db, long orderId, long userId, decimal amount, CancellationToken cancellationToken)
    {
        var walletId = await WalletIdAsync(db, userId, cancellationToken).ConfigureAwait(false);
        await CreditAsync(db, walletId, userId, amount, orderId, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The client's wallet id, creating an empty wallet when the client has none yet.</summary>
    private static async Task<long> WalletIdAsync(IAppDb db, long userId, CancellationToken cancellationToken)
    {
        var wallet = await db.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken).ConfigureAwait(false);
        if (wallet is null)
        {
            wallet = new Wallet { UserId = userId };
            db.Wallets.Add(wallet);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return wallet.Id;
    }

    /// <summary>An atomic credit (a concurrent wallet movement is never overwritten) and its <c>charge</c> transaction.</summary>
    private static async Task CreditAsync(IAppDb db, long walletId, long userId, decimal amount, long orderId, long? paymentId, CancellationToken cancellationToken)
    {
        await db.Wallets.Where(w => w.Id == walletId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance + amount), cancellationToken)
            .ConfigureAwait(false);
        var after = await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
        db.WalletTransactions.Add(new WalletTransaction
        {
            UserId = userId,
            WalletId = walletId,
            Type = "charge",
            BalanceBefore = OrderMath.Less(after, amount),
            BalanceAfter = after,
            Amount = amount,
            OrderId = orderId,
            PaymentId = paymentId,
        });
    }
}

/// <summary>The order lists' shared filters and order (S-044, S-045).</summary>
internal static class OrderQueries
{
    /// <summary>A route id; a non-numeric one finds nothing (Laravel's <c>firstOrFail</c> 404).</summary>
    internal static long Key(string id) => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1;

    internal static IQueryable<Order> Exact(IQueryable<Order> query, string status) => query.Where(o => o.Status == status);

    internal static IQueryable<Order> Provider(IQueryable<Order> query, OrderFilter f)
    {
        if (!PhpInput.Truthy(f.ProviderId))
        {
            return query;
        }

        var providerId = PhpInput.IntVal(f.ProviderId!);
        return query.Where(o => o.ProviderUserId == providerId);
    }

    /// <summary>
    /// <c>whereDate(created_at) &gt;= from_date</c> and <c>&lt;= to_date ?? today</c>, in Riyadh days. MySQL reads an unreadable
    /// date as <c>0000-00-00</c>: as <c>from_date</c> it bounds nothing, as <c>to_date</c> it matches nothing (decision 2).
    /// </summary>
    internal static IQueryable<Order> Dated(TimeProvider clock, IQueryable<Order> query, OrderFilter f)
    {
        if (!PhpInput.Truthy(f.FromDate))
        {
            return query;
        }

        if (Window(clock, f.FromDate!, f.ToDate) is not { } window)
        {
            return query.Where(o => false);
        }

        var (start, end) = window;
        return query.Where(o => o.CreatedAt >= start && o.CreatedAt < end);
    }

    /// <summary>
    /// The UTC bounds of <c>whereDate(created_at) &gt;= from</c> and <c>&lt;= to ?? today</c> (Riyadh days); null when <c>to</c> is
    /// unreadable (matches nothing), an unreadable <c>from</c> bounds nothing.
    /// </summary>
    internal static (DateTime Start, DateTime End)? Window(TimeProvider clock, string from, string? to)
    {
        var today = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, CouponHandlers.Riyadh).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Day(to ?? today) is not { } last ? null : (Day(from) is { } first ? Utc(first) : DateTime.MinValue, Utc(last.AddDays(1)));
    }

    private static DateOnly? Day(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? DateOnly.FromDateTime(parsed) : null;

    private static DateTime Utc(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), CouponHandlers.Riyadh);

    /// <summary>One page of an order list: newest first by <c>created_at</c> then id, or oldest first (G-05 decision 3, D16).</summary>
    internal static IQueryable<Order> Page(IQueryable<Order> query, int page, bool oldestFirst = false) =>
        (oldestFirst ? query.OrderBy(o => o.CreatedAt).ThenBy(o => o.Id) : query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id))
            .Skip((page - 1) * OrderFilter.PerPage).Take(OrderFilter.PerPage);
}
