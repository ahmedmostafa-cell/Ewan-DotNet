using Ewan.Application.Errors;
using Ewan.Application.Persistence;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Countries;

/// <summary>One locale's translated fields of a country (null when that translation or field is missing).</summary>
public sealed record CountryText(string? Name, string? Nationality, string? Slug, string? Currency);

/// <summary>A country as the client, provider and dashboard resources read it (S-016).</summary>
public sealed record CountryView(
    long Id,
    string PhoneCode,
    string? ShortName,
    string Continent,
    int? PhoneNumberLimit,
    string? ImageFile,
    DateTime CreatedAtUtc,
    IReadOnlyList<(double Lat, double Lng)> Area,
    IReadOnlyDictionary<string, CountryText> Texts)
{
    /// <summary>The request locale's translation only (<c>translatable.use_fallback = false</c>).</summary>
    public CountryText Text(string locale) => Texts.GetValueOrDefault(locale) ?? new CountryText(null, null, null, null);

    internal static CountryView From(Country country) => new(
        country.Id,
        country.PhoneCode,
        country.ShortName,
        country.Continent,
        country.PhoneNumberLimit,
        country.ImageFile,
        country.CreatedAt,
        Common.PhpInput.Points(country.Area),
        country.Translations.ToDictionary(t => t.Locale, t => new CountryText(t.Name, t.Nationality, t.Slug, t.Currency), StringComparer.Ordinal));
}

/// <summary>A city as the city resources read it (S-016 SimpleCity, S-017 City/app resources).</summary>
public sealed record CityView(
    long Id,
    long CountryId,
    string? ShortName,
    string? PostalCode,
    bool IsShipping,
    decimal ShippingPrice,
    DateTime CreatedAtUtc,
    IReadOnlyList<(double Lat, double Lng)> Area,
    IReadOnlyDictionary<string, (string? Name, string? Slug)> Texts)
{
    internal static CityView From(City city) => new(
        city.Id, city.CountryId, city.ShortName, city.PostalCode, city.IsShipping, city.ShippingPrice, city.CreatedAt,
        Common.PhpInput.Points(city.Area),
        city.Translations.ToDictionary(t => t.Locale, t => (t.Name, t.Slug), StringComparer.Ordinal));
}

/// <summary>One page of countries (<c>paginate()</c>, 15 per page).</summary>
public sealed record CountryPage(IReadOnlyList<CountryView> Items, long Total, int PerPage, int Page);

/// <summary><c>Country::latest()-&gt;get()</c> — client, provider and dashboard <c>countries_without_pagination</c>.</summary>
public sealed record AllCountries : IRequest<IReadOnlyList<CountryView>>;

/// <summary>Dashboard index: keyword over any locale's name, currency or slug; <c>latest()-&gt;paginate()</c>.</summary>
public sealed record CountryPageQuery(string? Keyword, int Page) : IRequest<CountryPage>
{
    public const int PerPage = 15;
}

/// <summary><c>Country::findOrFail($id)</c>.</summary>
public sealed record FindCountry(long Id) : IRequest<CountryView>;

/// <summary><c>$country-&gt;cities</c> (route-model binding: 404 when the country is missing).</summary>
public sealed record CountryCities(long CountryId) : IRequest<IReadOnlyList<CityView>>;

public sealed class CountryQueryHandlers(IAppDb db) :
    IRequestHandler<AllCountries, IReadOnlyList<CountryView>>,
    IRequestHandler<CountryPageQuery, CountryPage>,
    IRequestHandler<FindCountry, CountryView>,
    IRequestHandler<CountryCities, IReadOnlyList<CityView>>
{
    public async ValueTask<IReadOnlyList<CountryView>> Handle(AllCountries request, CancellationToken cancellationToken) =>
        (await Latest(Countries()).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(x => CountryView.From(x)).ToList();

    public async ValueTask<CountryPage> Handle(CountryPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Countries();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(c => c.Translations.Any(t => t.Name!.Contains(keyword) || t.Currency!.Contains(keyword) || t.Slug!.Contains(keyword)));
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await Latest(query).Skip((request.Page - 1) * CountryPageQuery.PerPage).Take(CountryPageQuery.PerPage)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new CountryPage(items.Select(c => CountryView.From(c)).ToList(), total, CountryPageQuery.PerPage, request.Page);
    }

    public async ValueTask<CountryView> Handle(FindCountry request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var country = await Countries().FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false);
        return country is null ? throw new ModelNotFoundException() : CountryView.From(country);
    }

    public async ValueTask<IReadOnlyList<CityView>> Handle(CountryCities request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.Countries.AnyAsync(c => c.Id == request.CountryId, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelNotFoundException();
        }

        var cities = await db.Cities.AsNoTracking().Include(c => c.Translations).Where(c => c.CountryId == request.CountryId).OrderBy(c => c.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return cities.Select(x => CityView.From(x)).ToList();
    }

    private IQueryable<Country> Countries() => db.Countries.AsNoTracking().Include(c => c.Translations);

    private static IQueryable<Country> Latest(IQueryable<Country> query) => query.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id);
}
