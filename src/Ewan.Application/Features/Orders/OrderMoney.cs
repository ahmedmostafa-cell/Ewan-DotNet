using System.Globalization;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Coupons;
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
            var (variantId, quantity) = (item.ProviderListingVariantId, item.Quantity);
            await db.ProviderListingVariants.Where(v => v.Id == variantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity + quantity), cancellationToken).ConfigureAwait(false);
            var productVariantId = await db.ProviderListingVariants.Where(v => v.Id == variantId).Select(v => v.ProductVariantId)
                .FirstAsync(cancellationToken).ConfigureAwait(false);
            await db.ProductVariants.IgnoreQueryFilters().Where(v => v.Id == productVariantId)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Quantity, v => v.Quantity + quantity), cancellationToken).ConfigureAwait(false);
        }

        await RefundAsync(db, orderId, clientId, reason, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// S-044 decision 4 (R-01 §7.6/§8.4): every captured allocation of the order not yet refunded is refunded to the client's wallet
    /// as a <c>charge</c>; nothing was captured, nothing is credited.
    /// </summary>
    private static async Task RefundAsync(IAppDb db, long orderId, long userId, string reason, CancellationToken cancellationToken)
    {
        var allocations = await db.PaymentAllocations.AsNoTracking().Where(a => a.OrderId == orderId)
            .Join(db.Payments.Where(p => p.Status == "captured"), a => a.PaymentId, p => p.Id, (a, p) => a)
            .Where(a => !db.Refunds.Any(r => r.PaymentAllocationId == a.Id))
            .OrderBy(a => a.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (allocations.Count == 0)
        {
            return;
        }

        var wallet = await db.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken).ConfigureAwait(false);
        if (wallet is null)
        {
            wallet = new Wallet { UserId = userId };
            db.Wallets.Add(wallet);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var walletId = wallet.Id;
        foreach (var allocation in allocations)
        {
            // An atomic credit: a concurrent wallet movement is never overwritten.
            var amount = allocation.Amount;
            await db.Wallets.Where(w => w.Id == walletId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Balance, w => w.Balance + amount), cancellationToken)
                .ConfigureAwait(false);
            var after = await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync(cancellationToken).ConfigureAwait(false);
            db.Refunds.Add(new Refund
            {
                PaymentId = allocation.PaymentId,
                PaymentAllocationId = allocation.Id,
                OrderId = orderId,
                Amount = amount,
                Reason = reason,
                Status = "succeeded",
                OperationKey = string.Create(CultureInfo.InvariantCulture, $"{reason}:{orderId}:{allocation.Id}"),
            });
            db.WalletTransactions.Add(new WalletTransaction
            {
                UserId = userId,
                WalletId = walletId,
                Type = "charge",
                BalanceBefore = after - amount,
                BalanceAfter = after,
                Amount = amount,
                OrderId = orderId,
                PaymentId = allocation.PaymentId,
            });
        }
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

        var today = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, CouponHandlers.Riyadh).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (Day(f.ToDate ?? today) is not { } to)
        {
            return query.Where(o => false);
        }

        var (start, end) = (Day(f.FromDate!) is { } from ? Utc(from) : DateTime.MinValue, Utc(to.AddDays(1)));
        return query.Where(o => o.CreatedAt >= start && o.CreatedAt < end);
    }

    private static DateOnly? Day(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? DateOnly.FromDateTime(parsed) : null;

    private static DateTime Utc(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), CouponHandlers.Riyadh);

    internal static IQueryable<Order> Page(IQueryable<Order> query, int page) =>
        query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id).Skip((page - 1) * OrderFilter.PerPage).Take(OrderFilter.PerPage);
}
