using Ewan.Application.Orders;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;

namespace Ewan.Application.Features.Orders;

/// <summary>What every path to <c>delivered</c> records besides the status (S-045 provider, F-03 client confirmation and admin override).</summary>
internal static class OrderDelivery
{
    /// <summary>The statuses in which the courier holds the order and its receipt can be confirmed (F-03 decision 2).</summary>
    public static readonly string[] WithCourier = ["exit_from_the_store", "in_the_way"];

    /// <summary>S-045 decision 3: the vendor's earnings on delivery, once per order (unique source keys).</summary>
    public static void VendorEarnings(IAppDb db, Order order)
    {
        var (orderId, providerId) = (order.Id, order.ProviderUserId);
        var commission = OrderMath.Round(order.AppPercentage * order.ItemsTotal / 100);
        db.VendorLedgerEntries.Add(new VendorLedgerEntry { ProviderUserId = providerId, Type = "sale", Amount = order.ItemsTotal, OrderId = orderId, SourceKey = $"order:{orderId}:sale" });
        db.VendorLedgerEntries.Add(new VendorLedgerEntry { ProviderUserId = providerId, Type = "commission", Amount = -commission, OrderId = orderId, SourceKey = $"order:{orderId}:commission" });
    }
}
