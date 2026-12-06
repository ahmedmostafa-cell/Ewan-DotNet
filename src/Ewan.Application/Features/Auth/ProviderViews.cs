using System.Globalization;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Auth;

/// <summary>
/// <c>is_pay_his_arrears</c> of the provider resources: <c>!(auth()-&gt;user()-&gt;wallet-&gt;balance &lt;= setting('min_provider_wallet'))</c>
/// for the authenticated user (not the resource's), under PHP 8 loose comparison. Null when nobody is authenticated.
/// </summary>
public sealed record ProviderArrears(long? AuthUserId) : IRequest<bool>;

/// <summary>A provider's store as ProviderResource reads it, or null when the account has none.</summary>
public sealed record FindProviderStore(long UserId) : IRequest<ProviderStoreView?>;

/// <summary>The store with its country (client CountryResource) and the city/district names per locale.</summary>
public sealed record ProviderStoreView(
    Provider Provider,
    CountryView? Country,
    IReadOnlyDictionary<string, string?>? CityNames,
    IReadOnlyDictionary<string, string?>? DistrictNames);

public static class ProviderArrearsRule
{
    /// <summary>
    /// The comparison itself. A missing wallet reads as null, which is "less or equal" to anything here (null vs a string
    /// compares as ""; null vs false as booleans); an absent setting (<c>false</c>) compares the balance as a boolean;
    /// a numeric setting compares numerically, any other string as PHP's float-to-string text.
    /// </summary>
    public static bool IsPaying(decimal? balance, object? minimum) => balance is { } money && minimum switch
    {
        string text when PhpInput.IsNumeric(text) => (double)money > PhpInput.Number(text),
        string text => string.CompareOrdinal(((double)money).ToString(CultureInfo.InvariantCulture), text) > 0,
        _ => money != 0,
    };
}

public sealed class ProviderViewHandlers(IAppDb db, ISettings settings) :
    IRequestHandler<ProviderArrears, bool>,
    IRequestHandler<FindProviderStore, ProviderStoreView?>
{
    public async ValueTask<bool> Handle(ProviderArrears request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.AuthUserId is not { } id)
        {
            return false;
        }

        var balance = await db.Wallets.Where(w => w.UserId == id).Select(w => (decimal?)w.Balance).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return ProviderArrearsRule.IsPaying(balance, await settings.GetAsync("min_provider_wallet", "", cancellationToken).ConfigureAwait(false));
    }

    public async ValueTask<ProviderStoreView?> Handle(FindProviderStore request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var provider = await db.Providers.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken).ConfigureAwait(false);
        if (provider is null)
        {
            return null;
        }

        var country = await db.Countries.AsNoTracking().Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == provider.CountryId, cancellationToken).ConfigureAwait(false);
        var city = await db.Cities.AsNoTracking().Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == provider.CityId, cancellationToken).ConfigureAwait(false);
        var district = await db.Districts.AsNoTracking().Include(d => d.Translations).FirstOrDefaultAsync(d => d.Id == provider.DistrictId, cancellationToken).ConfigureAwait(false);
        return new ProviderStoreView(
            provider,
            country is null ? null : CountryView.From(country),
            city?.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal),
            district?.Translations.ToDictionary(t => t.Locale, t => t.Name, StringComparer.Ordinal));
    }
}
