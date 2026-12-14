using Ewan.Application.Features.Categories;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.People;

/// <summary>The dashboard user rows (S-033), shared with the product resources that nest SimpleProviderResource (S-036).</summary>
public static class PeopleViews
{
    /// <summary><c>SimpleClientResource</c> data: orders counted as client for a client, as provider otherwise.</summary>
    public static async Task<IReadOnlyList<ClientView>> LoadAsync(IAppDb db, IReadOnlyList<User> users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(users);
        var ids = users.Select(u => u.Id).ToList();
        var asClient = await db.Orders.AsNoTracking().Where(o => ids.Contains(o.UserId)).GroupBy(o => o.UserId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var asProvider = await db.Orders.AsNoTracking().Where(o => ids.Contains(o.ProviderUserId)).GroupBy(o => o.ProviderUserId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken).ConfigureAwait(false);
        var countryIds = users.Select(u => u.CountryId).OfType<long>().Distinct().ToList();
        var countries = (await db.Countries.AsNoTracking().Include(c => c.Translations).Where(c => countryIds.Contains(c.Id)).ToListAsync(cancellationToken)
            .ConfigureAwait(false)).ToDictionary(c => c.Id, CountryView.From);
        return users.Select(u => new ClientView(u.Id, u.FullName, u.Email, u.PhoneCode, u.Phone, u.AvatarFile,
            (u.AccountType == AccountTypes.Client ? asClient : asProvider).GetValueOrDefault(u.Id), u.AccountType, u.IsActive,
            countries.GetValueOrDefault(u.CountryId ?? 0), u.IsBanned, u.BanReason)).ToList();
    }
}
