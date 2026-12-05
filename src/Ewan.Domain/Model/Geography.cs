using NetTopologySuite.Geometries;

namespace Ewan.Domain.Model;

public class Country : Entity
{
    public string PhoneCode { get; set; } = "";

    public string? ShortName { get; set; }

    public string? ShowPhoneCode { get; set; }

    public int? PhoneNumberLimit { get; set; }

    /// <summary>africa, europe, asia, south_america, north_america, australia.</summary>
    public string Continent { get; set; } = "asia";

    public Polygon? Area { get; set; }

    public string? ImageFile { get; set; }

    public List<CountryTranslation> Translations { get; } = [];

    public List<City> Cities { get; } = [];
}

public class CountryTranslation : Translation
{
    public long CountryId { get; set; }

    public string? Name { get; set; }

    public string? Nationality { get; set; }

    public string? Slug { get; set; }

    public string? Currency { get; set; }
}

public class City : Entity
{
    public long CountryId { get; set; }

    public string? ShortName { get; set; }

    public string? PostalCode { get; set; }

    public bool IsShipping { get; set; }

    public decimal ShippingPrice { get; set; }

    public Polygon? Area { get; set; }

    public List<CityTranslation> Translations { get; } = [];
}

public class CityTranslation : Translation
{
    public long CityId { get; set; }

    public string? Name { get; set; }

    public string? Slug { get; set; }
}

public class District : Entity
{
    public long CityId { get; set; }

    public string? ShortName { get; set; }

    public string? PostalCode { get; set; }

    public Polygon? Area { get; set; }

    public List<DistrictTranslation> Translations { get; } = [];
}

public class DistrictTranslation : Translation
{
    public long DistrictId { get; set; }

    public string? Name { get; set; }

    public string? Slug { get; set; }
}
