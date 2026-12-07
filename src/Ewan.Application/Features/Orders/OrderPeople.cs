using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Orders;

/// <summary>The clients and providers printed on orders (S-045, S-046, S-047).</summary>
internal static class OrderPeople
{
    /// <summary>
    /// <c>Dashboard/Client/SimpleClientResource</c> (≡ <c>SimpleProviderResource</c>) of each live user: <c>number_of_orders</c>
    /// counts a client's orders, any other account's orders as provider. A deleted user is absent.
    /// </summary>
    internal static async Task<Dictionary<long, ClientView>> LoadAsync(IAppDb db, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var userIds = ids.Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var asClient = await db.Orders.AsNoTracking().Where(o => userIds.Contains(o.UserId)).GroupBy(o => o.UserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var asProvider = await db.Orders.AsNoTracking().Where(o => userIds.Contains(o.ProviderUserId)).GroupBy(o => o.ProviderUserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var countryIds = users.Select(u => u.CountryId).OfType<long>().Distinct().ToList();
        var countries = (await db.Countries.AsNoTracking().Include(c => c.Translations).Where(c => countryIds.Contains(c.Id)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => c.Id, CountryView.From);
        return users.ToDictionary(u => u.Id, u => new ClientView(u.Id, u.FullName, u.Email, u.PhoneCode, u.Phone, u.AvatarFile,
            (u.AccountType == AccountTypes.Client ? asClient : asProvider).GetValueOrDefault(u.Id), u.AccountType, u.IsActive, countries.GetValueOrDefault(u.CountryId ?? 0)));
    }

    /// <summary>Each order alone, as the provider <c>OrderResource</c> prints it, with its client (a deleted client prints null).</summary>
    internal static async Task<IReadOnlyList<ProviderOrderView>> ProviderViewsAsync(IAppDb db, IReadOnlyList<Order> orders, long viewerId, CancellationToken cancellationToken)
    {
        var people = await LoadAsync(db, orders.Select(o => o.UserId), cancellationToken).ConfigureAwait(false);
        var views = new List<ProviderOrderView>();
        foreach (var order in orders)
        {
            views.Add(new ProviderOrderView(await ClientOrderLoader.LoadAsync(db, [order], viewerId, cancellationToken).ConfigureAwait(false),
                people.GetValueOrDefault(order.UserId)));
        }

        return views;
    }
}
