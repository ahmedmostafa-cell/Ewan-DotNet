using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.Application.Features.Countries;
using Ewan.Application.Storage;

namespace Ewan.API.Endpoints.Countries;

/// <summary>Laravel's country and city resources (origin/release), field for field.</summary>
internal static class CountryResources
{
    private const string DefaultImage = "dashboardAssets/images/cover/cover_sm.png";

    /// <summary><c>Api/Client|Provider/Help/CountryResource</c>: <c>(string)</c> casts turn a missing translation into "".</summary>
    public static PhpMap App(CountryView country, string locale, string root, IPublicDisk disk)
    {
        var text = country.Text(locale);
        return Php.Obj(
            ("id", country.Id),
            ("name", text.Name ?? ""),
            ("nationality", text.Nationality ?? ""),
            ("phone_code", country.PhoneCode),
            ("flag", Image(country, root, disk)));
    }

    /// <summary><c>Api/Dashboard/Country/SimpleCountryResource</c>.</summary>
    public static PhpMap Simple(CountryView country, string locale, string root, IPublicDisk disk)
    {
        var text = country.Text(locale);
        return Php.Obj(
            ("id", country.Id),
            ("name", Nullable(text.Name)),
            ("nationality", Nullable(text.Nationality)),
            ("currency", Nullable(text.Currency)),
            ("slug", Nullable(text.Slug)),
            ("continent", Nullable(country.Continent)),
            ("phone_code", Nullable(country.PhoneCode)),
            ("phone_number_limit", country.PhoneNumberLimit is { } limit && limit != 0 ? (long)limit : null),
            ("short_name", Nullable(country.ShortName)),
            ("image", Image(country, root, disk)),
            ("created_at", Date(country.CreatedAtUtc)));
    }

    /// <summary><c>Api/Dashboard/Country/CountryResource</c>: the fields, then one block per locale (<c>+ $locales</c>).</summary>
    public static PhpMap Full(CountryView country, string root, IPublicDisk disk)
    {
        var resource = Php.Obj(
            ("id", country.Id),
            ("continent", Nullable(country.Continent)),
            ("phone_code", Nullable(country.PhoneCode)),
            ("phone_number_limit", country.PhoneNumberLimit is { } limit && limit != 0 ? (long)limit : null),
            ("short_name", Nullable(country.ShortName)),
            ("image", Image(country, root, disk)),
            ("area", Php.List(country.Area.Select(p => (object?)Php.Obj(("lat", p.Lat), ("lng", p.Lng))))),
            ("created_at", Date(country.CreatedAtUtc)));
        foreach (var locale in CountryCommandHandlers.Locales)
        {
            var text = country.Text(locale);
            resource.Set(locale, Php.Obj(("name", Nullable(text.Name)), ("slug", Nullable(text.Slug)), ("currency", Nullable(text.Currency)), ("nationality", Nullable(text.Nationality))));
        }

        return resource;
    }

    /// <summary>
    /// <c>Api/Dashboard/City/SimpleCityResource</c> (the <c>is_shapping</c> spelling is the contract). <c>slug</c> is always
    /// null: the City model translates only <c>name</c>, so <c>$this-&gt;slug</c> reads a <c>cities.slug</c> column that does
    /// not exist (recorded from Laravel).
    /// </summary>
    public static PhpMap SimpleCity(CityView city, string locale)
    {
        var (name, _) = city.Texts.GetValueOrDefault(locale);
        return Php.Obj(
            ("id", city.Id),
            ("name", Nullable(name)),
            ("short_name", Nullable(city.ShortName)),
            ("slug", null),
            ("postal_code", Nullable(city.PostalCode)),
            ("is_shapping", city.IsShipping),
            ("shipping_price", (double)city.ShippingPrice),
            ("created_at", Date(city.CreatedAtUtc)));
    }

    /// <summary>
    /// <c>Api/Dashboard/District/SimpleDistrictResource</c>: nested SimpleCityResource; <c>slug</c> always null (District
    /// translates only <c>name</c>, so <c>$this-&gt;slug</c> reads a column that does not exist).
    /// </summary>
    public static PhpMap SimpleDistrict(Ewan.Application.Features.Cities.DistrictView district, string locale) => Php.Obj(
        ("id", district.Id),
        ("city", SimpleCity(district.City, locale)),
        ("name", Nullable(district.Texts.GetValueOrDefault(locale).Name)),
        ("slug", null),
        ("short_name", Nullable(district.ShortName)),
        ("postal_code", Nullable(district.PostalCode)),
        ("created_at", Date(district.CreatedAtUtc)));

    /// <summary><c>getImageAttribute</c>: the stored file's public URL, else the dashboard cover asset.</summary>
    private static string Image(CountryView country, string root, IPublicDisk disk) =>
        country.ImageFile is { } file ? disk.Url("images/country/" + file, root) : root + "/" + DefaultImage;

    /// <summary><c>$x != null ? (string) $x : null</c> — PHP 8's loose comparison makes "" null too.</summary>
    internal static string? Nullable(string? value) => string.IsNullOrEmpty(value) ? null : value;

    internal static string Date(DateTime utc) =>
        LaravelDates.Format(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), LaravelDates.Riyadh), "Y-m-d");
}
