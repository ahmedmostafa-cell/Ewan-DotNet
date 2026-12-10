using System.Linq.Expressions;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;

namespace Ewan.Application.Features.Auth;

/// <summary>Why an app account (client or provider) may not use the API: the two refusals login gives.</summary>
public enum AccountRefusal
{
    /// <summary>403 <c>account_is_not_activated</c>: deactivated by an admin, or a self-registered store awaiting approval (Q-02 E6).</summary>
    Inactive,

    /// <summary>403 <c>account_banned_by_admin</c>.</summary>
    Banned,
}

/// <summary>
/// Q-02: the one declaration of an account's standing. Login refuses an inactive or banned app account (Laravel's order:
/// inactive first); the same rule now holds on every authenticated app request (QC F203: Laravel checked it at login only,
/// so a session outlived a ban). Staff are left to the dashboard gate, which already refuses them per request (R-03).
/// Clients only see stores whose owner is in good standing (E6: a self-registered store stays hidden until approved).
/// </summary>
public static class AccountStanding
{
    /// <summary>An account that may sign in: active and not banned.</summary>
    public static readonly Expression<Func<User, bool>> InGoodStanding = u => u.IsActive && !u.IsBanned;

    /// <summary>The refusal for <paramref name="user"/>, or null when it may proceed (staff: always null here).</summary>
    public static AccountRefusal? Of(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.AccountType == AccountTypes.Staff)
        {
            return null;
        }

        if (!user.IsActive)
        {
            return AccountRefusal.Inactive;
        }

        return user.IsBanned ? AccountRefusal.Banned : null;
    }

    /// <summary>The stores clients may see: their owner's account is in good standing.</summary>
    public static IQueryable<Provider> Listed(this IQueryable<Provider> stores, IAppDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var owners = db.Users.Where(InGoodStanding);
        return stores.Where(p => owners.Any(u => u.Id == p.UserId));
    }

    /// <summary>
    /// Q-06 (Q02-N2): the listings clients may see and buy: the selling store's owner is in good standing (Laravel had no
    /// filter, so a banned or unapproved store's products stayed on sale).
    /// </summary>
    public static IQueryable<ProviderListing> OnSale(this IQueryable<ProviderListing> listings, IAppDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var owners = db.Users.Where(InGoodStanding);
        return listings.Where(l => owners.Any(u => u.Id == l.ProviderUserId));
    }

    /// <summary>Q-06 (Q02-N2): the variants of listings on sale.</summary>
    public static IQueryable<ProviderListingVariant> OnSale(this IQueryable<ProviderListingVariant> variants, IAppDb db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var listings = db.ProviderListings.OnSale(db);
        return variants.Where(v => listings.Any(l => l.Id == v.ProviderListingId));
    }
}
