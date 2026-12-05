using System.Collections;
using System.Globalization;
using NetTopologySuite.Geometries;

namespace Ewan.Application.Features.Common;

/// <summary>How Laravel models turn validated request values into column values (shared by the geography features).</summary>
public static class PhpInput
{
    private static readonly GeometryFactory Geometry = new();

    /// <summary>The PHP string of a scalar (<c>(string) $value</c>): null/false → "", true → "1", numbers invariant.</summary>
    public static string Text(object? value) => value switch
    {
        null or false => "",
        true => "1",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };

    /// <summary>A numeric request value as a double (<c>(float)</c>); null → 0.</summary>
    public static double Number(object? value) =>
        value is null ? 0 : double.Parse(Text(value).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>PHP truthiness of a request scalar: null, false, "" and "0" are false.</summary>
    public static bool Truthy(object? value) => Text(value) is var text && text.Length > 0 && text != "0";

    /// <summary><c>setAreaAttribute</c>: <c>Point($lat, $lng)</c> per entry (X = lng), closed with the first point.</summary>
    public static Polygon Polygon(IDictionary points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var coordinates = points.Values.Cast<object?>().Select(p => p is IDictionary point
            ? new Coordinate(Number(point["lng"]), Number(point["lat"]))
            : new Coordinate(0, 0)).ToList();
        coordinates.Add(coordinates[0].Copy());
        return Geometry.CreatePolygon(coordinates.ToArray());
    }

    /// <summary>A polygon's exterior ring as Laravel's <c>getAreaAttribute</c> lists it (<c>lat</c>, <c>lng</c>), or empty.</summary>
    public static IReadOnlyList<(double Lat, double Lng)> Points(Polygon? area) =>
        area is null ? [] : area.ExteriorRing.Coordinates.Select(c => (c.Y, c.X)).ToList();
}
