using System.Collections;
using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.SideEffects;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Cities;

/// <summary>A city with its country (CityResource nests <c>SimpleCountryResource($this-&gt;country)</c>).</summary>
public sealed record CityDetail(CityView City, CountryView Country);

/// <summary>A district as the district resources read it (with its city).</summary>
public sealed record DistrictView(
    long Id,
    CityView City,
    string? ShortName,
    string? PostalCode,
    IReadOnlyList<(double Lat, double Lng)> Area,
    IReadOnlyDictionary<string, (string? Name, string? Slug)> Texts,
    DateTime CreatedAtUtc)
{
    internal static DistrictView From(District district, CityView city) => new(
        district.Id, city, district.ShortName, district.PostalCode, PhpInput.Points(district.Area),
        district.Translations.ToDictionary(t => t.Locale, t => (t.Name, t.Slug), StringComparer.Ordinal), district.CreatedAt);
}

/// <summary>One page of cities (<c>paginate(10)</c>).</summary>
public sealed record CityPage(IReadOnlyList<CityView> Items, long Total, int PerPage, int Page);

/// <summary>Client/provider <c>City::where('country_id', $id)-&gt;latest()-&gt;get()</c> (no 404 for an unknown country).</summary>
public sealed record CitiesOfCountry(long CountryId) : IRequest<IReadOnlyList<CityView>>;

/// <summary><c>City::latest()-&gt;get()</c> — client <c>all_cities</c> and dashboard <c>cities_without_pagination</c>.</summary>
public sealed record AllCities : IRequest<IReadOnlyList<CityView>>;

/// <summary>Dashboard index: keyword over any locale's name or slug; <c>latest()-&gt;paginate(10)</c>.</summary>
public sealed record CityPageQuery(string? Keyword, int Page, long? CountryId = null) : IRequest<CityPage>
{
    public const int PerPage = 10;
}

/// <summary><c>City::findOrFail($id)</c> with its country.</summary>
public sealed record FindCity(long Id) : IRequest<CityDetail>;

/// <summary><c>$city-&gt;districts</c> (route-model binding: 404 when the city is missing).</summary>
public sealed record CityDistricts(long CityId) : IRequest<IReadOnlyList<DistrictView>>;

/// <summary>Dashboard store (<see cref="Id"/> null) / update: CityRequest then <c>create|update($request-&gt;validated())</c>.</summary>
public sealed record SaveCity(long? Id, IValidationData Input, string Locale) : IRequest<CityDetail>;

/// <summary>Dashboard destroy: false when the city is still in use (FK restrict, FE-4).</summary>
public sealed record DestroyCity(long Id) : IRequest<bool>;

public sealed class CityHandlers(IAppDb db, IDbErrors errors, ISettings settings) :
    IRequestHandler<CitiesOfCountry, IReadOnlyList<CityView>>,
    IRequestHandler<AllCities, IReadOnlyList<CityView>>,
    IRequestHandler<CityPageQuery, CityPage>,
    IRequestHandler<FindCity, CityDetail>,
    IRequestHandler<CityDistricts, IReadOnlyList<DistrictView>>,
    IRequestHandler<SaveCity, CityDetail>,
    IRequestHandler<DestroyCity, bool>
{
    /// <summary>CityRequest::rules() in declaration order; <c>shipping_price</c> is required when Rule::requiredIf holds.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update, bool shippingPriceRequired)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("country_id", $"{status}|exists:countries,id"),
            new("short_name", "nullable|string"),
            new("is_shipping", "nullable|in:0,1"),
            new("shipping_price", shippingPriceRequired ? "numeric|required" : "numeric"),
            new("postal_code", "nullable|numeric|min:4"),
            new("area", "nullable|array|min:4"),
            new("area.*", "nullable|array"),
            new("area.*.lat", "nullable|numeric"),
            new("area.*.lng", "nullable|numeric"),
        };
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            rules.Add(new($"{locale}.name", $"{status}|string|between:2,45"));
            rules.Add(new($"{locale}.slug", "nullable|string|between:2,45"));
        }

        return rules;
    }

    public async ValueTask<IReadOnlyList<CityView>> Handle(CitiesOfCountry request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ListAsync(Latest(Cities().Where(c => c.CountryId == request.CountryId)), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<CityView>> Handle(AllCities request, CancellationToken cancellationToken) =>
        await ListAsync(Latest(Cities()), cancellationToken).ConfigureAwait(false);

    public async ValueTask<CityPage> Handle(CityPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Cities();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(c => c.Translations.Any(t => t.Name!.Contains(keyword) || t.Slug!.Contains(keyword)));
        }

        // Z-01 (QC F422): the dashboard list filters by country.
        if (request.CountryId is { } countryId)
        {
            query = query.Where(c => c.CountryId == countryId);
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await ListAsync(Latest(query).Skip((request.Page - 1) * CityPageQuery.PerPage).Take(CityPageQuery.PerPage), cancellationToken).ConfigureAwait(false);
        return new CityPage(items, total, CityPageQuery.PerPage, request.Page);
    }

    public async ValueTask<CityDetail> Handle(FindCity request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DetailAsync(request.Id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<DistrictView>> Handle(CityDistricts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var city = await Cities().FirstOrDefaultAsync(c => c.Id == request.CityId, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var view = CityView.From(city);
        var districts = await db.Districts.AsNoTracking().Include(d => d.Translations).Where(d => d.CityId == request.CityId).OrderBy(d => d.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return districts.Select(d => DistrictView.From(d, view)).ToList();
    }

    public async ValueTask<CityDetail> Handle(SaveCity request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var shippingPriceRequired = await settings.GetAsync("shipping_on", "", cancellationToken).ConfigureAwait(false) is "city"
                                    && PhpInput.Truthy(input.Value("is_shipping"));
        await LaravelValidator.ValidateAsync(input, Rules(request.Id is not null, shippingPriceRequired), request.Locale, cancellationToken,
            exists: async (_, value, _, ct) => long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var countryId)
                                               && await db.Countries.AnyAsync(c => c.Id == countryId, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        // Q-05 (S025-I7): validated before the row is looked up, as Laravel's FormRequest ran before the controller's find.
        City city;
        if (request.Id is { } id)
        {
            city = await db.Cities.Include(c => c.Translations).FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            city = new City { IsShipping = true }; // cities.is_shipping defaults to 1
            db.Cities.Add(city);
        }

        Apply(city, input);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(city.Id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(DestroyCity request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var city = await db.Cities.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        db.Cities.Remove(city);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException failure) when (errors.IsRestrictViolation(failure))
        {
            return false;
        }
    }

    /// <summary>The validated keys applied to the model (S-017 FR-003).</summary>
    private static void Apply(City city, IValidationData input)
    {
        if (input.Value("country_id") is { } country)
        {
            city.CountryId = long.Parse(PhpInput.Text(country).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        if (input.Has("short_name"))
        {
            city.ShortName = input.Value("short_name") as string;
        }

        if (input.Value("is_shipping") is { } shipping)
        {
            city.IsShipping = PhpInput.Truthy(shipping);
        }

        if (input.Value("shipping_price") is { } price)
        {
            city.ShippingPrice = (decimal)PhpInput.Number(price);
        }

        if (input.Has("postal_code"))
        {
            city.PostalCode = input.Value("postal_code") is { } postal ? PhpInput.Text(postal) : null;
        }

        if (input.Value("area") is IDictionary points)
        {
            city.Area = PhpInput.Polygon(points); // setAreaAttribute ignores a null area (an empty one fails min:4)
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var name = input.Value($"{locale}.name") as string;
            var hasSlug = input.Has($"{locale}.slug");
            if (name is null && !hasSlug)
            {
                continue;
            }

            var translation = city.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                translation = new CityTranslation { Locale = locale };
                city.Translations.Add(translation);
            }

            translation.Name = name ?? translation.Name; // non-nullable: an explicit null keeps it (FE-4)
            if (hasSlug)
            {
                translation.Slug = input.Value($"{locale}.slug") as string;
            }
        }
    }

    private async Task<CityDetail> DetailAsync(long id, CancellationToken cancellationToken)
    {
        var city = await Cities().FirstOrDefaultAsync(c => c.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var country = await db.Countries.AsNoTracking().Include(c => c.Translations).FirstAsync(c => c.Id == city.CountryId, cancellationToken).ConfigureAwait(false);
        return new CityDetail(CityView.From(city), CountryView.From(country));
    }

    private static async Task<IReadOnlyList<CityView>> ListAsync(IQueryable<City> query, CancellationToken cancellationToken) =>
        (await query.ToListAsync(cancellationToken).ConfigureAwait(false)).Select(x => CityView.From(x)).ToList();

    private IQueryable<City> Cities() => db.Cities.AsNoTracking().Include(c => c.Translations);

    private static IQueryable<City> Latest(IQueryable<City> query) => query.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id);
}
