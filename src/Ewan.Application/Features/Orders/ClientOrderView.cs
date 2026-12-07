using Ewan.Application.Features.Account;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Products;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>
/// An order as the client <c>OrderResource</c> prints it. For a checkout projection (S-043 decision 1) <see cref="Order"/> is
/// the representative order, <see cref="Lines"/> the checkout's items and <see cref="Prices"/> the checkout's sums.
/// </summary>
public sealed record ClientOrderView(
    Order Order, AddressView? Address, IReadOnlyList<ClientOrderLine> Lines, ClientCatalog Catalog, IReadOnlySet<string> History, ClientOrderPrices Prices);

/// <summary>An order line with its listing variant and the viewer's rating of it in that order.</summary>
public sealed record ClientOrderLine(OrderItem Item, ClientVariantView Variant, ClientListingView Listing, int? Rate);

/// <summary><c>OrderPriceResource</c>'s figures.</summary>
public sealed record ClientOrderPrices(
    long Id, decimal CouponPrice, decimal VatPercentage, decimal VatPrice, decimal ItemsTotal, decimal AppPercentage, decimal AppPrice, decimal Shipping, decimal Total);

internal static class ClientOrderLoader
{
    /// <summary>
    /// The view of <paramref name="orders"/>' last order (an order alone, or a checkout's representative), with the lines
    /// and summed prices of all of them.
    /// </summary>
    internal static async Task<ClientOrderView> LoadAsync(IAppDb db, IReadOnlyList<Order> orders, long viewerId, CancellationToken cancellationToken)
    {
        var order = orders[^1];
        var ids = orders.Select(o => o.Id).ToList();
        var items = await db.OrderItems.AsNoTracking().Where(i => ids.Contains(i.OrderId)).OrderBy(i => i.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var variantIds = items.Select(i => i.ProviderListingVariantId).Distinct().ToList();
        var listingOf = await db.ProviderListingVariants.AsNoTracking().Where(v => variantIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => v.ProviderListingId, cancellationToken).ConfigureAwait(false);
        var (listings, catalog) = await ClientCatalogLoader.ListingsAsync(db, listingOf.Values.Distinct().ToList(), new CatalogViewer(viewerId, null), false, cancellationToken)
            .ConfigureAwait(false);
        var rates = (await db.Ratings.AsNoTracking().Where(r => r.UserId == viewerId && ids.Contains(r.OrderId)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(r => (r.OrderId, r.ProviderListingVariantId));

        // Order lines keep their variant (restrict FK), and listings are loaded whatever their state.
        var lines = items.Select(i =>
        {
            var listing = listings.Single(l => l.Id == listingOf[i.ProviderListingVariantId]);
            var rate = rates[(i.OrderId, i.ProviderListingVariantId)].FirstOrDefault()?.Rate;
            return new ClientOrderLine(i, listing.Variants.Single(v => v.Id == i.ProviderListingVariantId), listing, rate);
        }).ToList();

        // The timeline marks done what Laravel's order_status_times holds: the client's own steps (S-045 decision 6).
        var (orderId, clientId) = (order.Id, order.UserId);
        var history = (await db.OrderStatusHistory.AsNoTracking().Where(h => h.OrderId == orderId && h.ChangedByUserId == clientId).Select(h => h.Status).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        // An address deleted since (orders.address_id is set null) prints null.
        var addressId = order.AddressId;
        var address = await db.Addresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == addressId, cancellationToken).ConfigureAwait(false);
        var view = address is null ? null : await ClientAddressHandlers.LoadViewAsync(db, address, null, null, cancellationToken).ConfigureAwait(false);
        var prices = new ClientOrderPrices(order.Id, orders.Sum(o => o.Discount), order.VatPercentage, orders.Sum(o => o.VatPrice), orders.Sum(o => o.ItemsTotal),
            order.AppPercentage, orders.Sum(o => o.AppPrice), orders.Sum(o => o.ShippingPrice), orders.Sum(o => o.Total));
        return new ClientOrderView(order, view, lines, catalog, history, prices);
    }
}
