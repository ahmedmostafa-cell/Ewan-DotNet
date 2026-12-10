using System.Collections;
using System.Globalization;
using Ewan.Application.Errors;
using Ewan.Application.Features.Cities;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Countries;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Districts;

/// <summary>One page of districts (<c>paginate(10)</c>).</summary>
public sealed record DistrictPage(IReadOnlyList<DistrictView> Items, long Total, int PerPage, int Page);

/// <summary>Provider <c>District::where('city_id', $id)-&gt;latest()-&gt;get()</c> (no 404 for an unknown city).</summary>
public sealed record DistrictsOfCity(long CityId) : IRequest<IReadOnlyList<DistrictView>>;

/// <summary>Dashboard <c>districts_without_pagination</c>: <c>District::latest()-&gt;get()</c>.</summary>
public sealed record AllDistricts : IRequest<IReadOnlyList<DistrictView>>;

/// <summary>Dashboard index: keyword over any locale's name or slug, optional <c>city_id</c>; <c>latest()-&gt;paginate(10)</c>.</summary>
public sealed record DistrictPageQuery(string? Keyword, string? CityId, int Page) : IRequest<DistrictPage>
{
    public const int PerPage = 10;
}

/// <summary><c>District::findOrFail($id)</c> with its city.</summary>
public sealed record FindDistrict(long Id) : IRequest<DistrictView>;

/// <summary>Dashboard store (<see cref="Id"/> null) / update: DistrictRequest then <c>create|update($request-&gt;validated())</c>.</summary>
public sealed record SaveDistrict(long? Id, IValidationData Input, string Locale) : IRequest<DistrictView>;

/// <summary>Dashboard destroy: false when the district is still in use (FK restrict, FE-5).</summary>
public sealed record DestroyDistrict(long Id) : IRequest<bool>;

public sealed class DistrictHandlers(IAppDb db, IDbErrors errors) :
    IRequestHandler<DistrictsOfCity, IReadOnlyList<DistrictView>>,
    IRequestHandler<AllDistricts, IReadOnlyList<DistrictView>>,
    IRequestHandler<DistrictPageQuery, DistrictPage>,
    IRequestHandler<FindDistrict, DistrictView>,
    IRequestHandler<SaveDistrict, DistrictView>,
    IRequestHandler<DestroyDistrict, bool>
{
    /// <summary>
    /// DistrictRequest::rules(). <c>$status</c> is nullable on update: Laravel tested <c>isset($this-&gt;districts)</c> while
    /// the route parameter is <c>{district}</c>, so its updates required every field (bug fixed, FE-5).
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Rules(bool update)
    {
        var status = update ? "nullable" : "required";
        var rules = new List<KeyValuePair<string, string>>
        {
            new("city_id", $"{status}|exists:cities,id"),
            new("short_name", "nullable|string"),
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

    public async ValueTask<IReadOnlyList<DistrictView>> Handle(DistrictsOfCity request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ListAsync(Latest(Districts().Where(d => d.CityId == request.CityId)), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<DistrictView>> Handle(AllDistricts request, CancellationToken cancellationToken) =>
        await ListAsync(Latest(Districts()), cancellationToken).ConfigureAwait(false);

    public async ValueTask<DistrictPage> Handle(DistrictPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Districts();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(d => d.Translations.Any(t => t.Name!.Contains(keyword) || t.Slug!.Contains(keyword)));
        }

        if (PhpInput.Truthy(request.CityId))
        {
            // where('city_id', '...'): MySQL compares the column with the string as a number; a non-number matches nothing.
            var cityId = long.TryParse(request.CityId!.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) ? id : -1;
            query = query.Where(d => d.CityId == cityId);
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var items = await ListAsync(Latest(query).Skip((request.Page - 1) * DistrictPageQuery.PerPage).Take(DistrictPageQuery.PerPage), cancellationToken).ConfigureAwait(false);
        return new DistrictPage(items, total, DistrictPageQuery.PerPage, request.Page);
    }

    public async ValueTask<DistrictView> Handle(FindDistrict request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ViewAsync(request.Id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DistrictView> Handle(SaveDistrict request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        await LaravelValidator.ValidateAsync(input, Rules(request.Id is not null), request.Locale, cancellationToken,
            exists: async (_, value, _, ct) => long.TryParse(PhpInput.Text(value).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var cityId)
                                               && await db.Cities.AnyAsync(c => c.Id == cityId, ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        // Q-05 (S025-I7): validated before the row is looked up, as Laravel's FormRequest ran before the controller's find.
        District district;
        if (request.Id is { } id)
        {
            district = await db.Districts.Include(d => d.Translations).FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            district = new District();
            db.Districts.Add(district);
        }

        Apply(district, input);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ViewAsync(district.Id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(DestroyDistrict request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var district = await db.Districts.FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        db.Districts.Remove(district);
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

    private static void Apply(District district, IValidationData input)
    {
        if (input.Value("city_id") is { } city)
        {
            district.CityId = long.Parse(PhpInput.Text(city).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        if (input.Has("short_name"))
        {
            district.ShortName = input.Value("short_name") as string;
        }

        if (input.Has("postal_code"))
        {
            district.PostalCode = input.Value("postal_code") is { } postal ? PhpInput.Text(postal) : null;
        }

        if (input.Value("area") is IDictionary points)
        {
            district.Area = PhpInput.Polygon(points); // setAreaAttribute ignores a null area
        }

        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var name = input.Value($"{locale}.name") as string;
            var hasSlug = input.Has($"{locale}.slug");
            if (name is null && !hasSlug)
            {
                continue;
            }

            var translation = district.Translations.FirstOrDefault(t => t.Locale == locale);
            if (translation is null)
            {
                translation = new DistrictTranslation { Locale = locale };
                district.Translations.Add(translation);
            }

            translation.Name = name ?? translation.Name; // required: an explicit null keeps it (FE-5)
            if (hasSlug)
            {
                translation.Slug = input.Value($"{locale}.slug") as string;
            }
        }
    }

    private async Task<DistrictView> ViewAsync(long id, CancellationToken cancellationToken)
    {
        var district = await Districts().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        return (await ViewsAsync([district], cancellationToken).ConfigureAwait(false))[0];
    }

    private async Task<IReadOnlyList<DistrictView>> ListAsync(IQueryable<District> query, CancellationToken cancellationToken) =>
        await ViewsAsync(await query.ToListAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <summary>Each district with its city (the resources nest SimpleCityResource).</summary>
    private async Task<IReadOnlyList<DistrictView>> ViewsAsync(IReadOnlyList<District> districts, CancellationToken cancellationToken)
    {
        var cityIds = districts.Select(d => d.CityId).Distinct().ToList();
        var cities = await db.Cities.AsNoTracking().Include(c => c.Translations).Where(c => cityIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, CityView.From, cancellationToken).ConfigureAwait(false);
        return districts.Select(d => DistrictView.From(d, cities[d.CityId])).ToList();
    }

    private IQueryable<District> Districts() => db.Districts.AsNoTracking().Include(d => d.Translations);

    private static IQueryable<District> Latest(IQueryable<District> query) => query.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id);
}
