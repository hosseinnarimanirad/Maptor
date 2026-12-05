using System.Text;
using System.Text.Json;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.Spatial.IO.ProjJson;

/// <summary>
/// Writes a spatial reference as PROJJSON (https://proj.org/specifications/projjson.html), the CRS form
/// GeoParquet asks for: a geographic CRS, or a projected one with its base CRS, projection method and
/// parameters by their EPSG names and codes. The EPSG code of the CRS itself is added as <c>id</c> when the
/// SRID is known. The same SRS types as the ESRI <c>.prj</c> writer are covered: geographic, UTM, Transverse
/// Mercator, Mercator, Web Mercator, Lambert Conformal Conic, Cylindrical Equal Area, Albers Equal Area,
/// Lambert Azimuthal Equal Area, Polar and Oblique Stereographic and Hotine Oblique Mercator.
/// </summary>
public static class ProjJsonWriter
{
    private const string Schema = "https://proj.org/schemas/v0.7/projjson.schema.json";

    /// <summary>The PROJJSON text of <paramref name="srs"/>, or null for an SRS type it cannot describe.</summary>
    public static string? Write(SrsBase srs)
    {
        if (srs is null || !CanWrite(srs))
            return null;

        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", Schema);

            if (srs.Type is SpatialReferenceType.None or SpatialReferenceType.Geodetic)
                WriteGeographicBody(writer, srs.Title, srs.DatumName, srs.Ellipsoid, srs.Srid);
            else
                WriteProjectedBody(writer, (MapProjectionBase)srs);

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static bool CanWrite(SrsBase srs) => srs.Type switch
    {
        SpatialReferenceType.None or SpatialReferenceType.Geodetic => true,
        SpatialReferenceType.UTM or SpatialReferenceType.TransverseMercator or SpatialReferenceType.Mercator
            or SpatialReferenceType.WebMercator or SpatialReferenceType.CylindricalEqualArea => srs is MapProjectionBase,
        SpatialReferenceType.LambertConformalConic => srs is LambertConformalConic2P or LambertConformalConic1P,
        SpatialReferenceType.AlbersEqualAreaConic => srs is AlbersEqualAreaConic,
        SpatialReferenceType.LambertAzimuthalEqualArea => srs is LambertAzimuthalEqualArea,
        SpatialReferenceType.PolarStereographic => srs is PolarStereographic,
        SpatialReferenceType.ObliqueStereographic => srs is ObliqueStereographic,
        SpatialReferenceType.HotineObliqueMercator => srs is HotineObliqueMercator,
        _ => false,
    };

    // ------------------------------------------------------------------ geographic

    private static bool IsWgs84(Ellipsoid ellipsoid) => ellipsoid.Srid == SridHelper.GeodeticWGS84;

    private static string GeographicName(string? title, Ellipsoid ellipsoid)
        => IsWgs84(ellipsoid) ? "WGS 84" : !string.IsNullOrWhiteSpace(title) ? title! : ellipsoid.Name;

    private static void WriteGeographicBody(Utf8JsonWriter writer, string? title, string? datumName, Ellipsoid ellipsoid, int srid)
    {
        writer.WriteString("type", "GeographicCRS");
        writer.WriteString("name", GeographicName(title, ellipsoid));

        writer.WriteStartObject("datum");
        writer.WriteString("type", "GeodeticReferenceFrame");
        writer.WriteString("name", IsWgs84(ellipsoid)
            ? "World Geodetic System 1984"
            : !string.IsNullOrWhiteSpace(datumName) ? datumName : $"Unknown based on {ellipsoid.Name} ellipsoid");

        writer.WriteStartObject("ellipsoid");
        writer.WriteString("name", ellipsoid.Name);
        writer.WriteNumber("semi_major_axis", ellipsoid.SemiMajorAxis.Value);
        writer.WriteNumber("inverse_flattening", ellipsoid.InverseFlattening);
        writer.WriteEndObject();

        writer.WriteEndObject();

        // longitude first: GeoParquet and Maptor store x = longitude whatever the CRS says
        writer.WriteStartObject("coordinate_system");
        writer.WriteString("subtype", "ellipsoidal");
        writer.WriteStartArray("axis");
        WriteAxis(writer, "Geodetic longitude", "Lon", "east", "degree");
        WriteAxis(writer, "Geodetic latitude", "Lat", "north", "degree");
        writer.WriteEndArray();
        writer.WriteEndObject();

        WriteId(writer, srid);
    }

    // ------------------------------------------------------------------ projected

    private static void WriteProjectedBody(Utf8JsonWriter writer, MapProjectionBase projection)
    {
        var (methodName, methodCode, parameters) = Method(projection);

        var baseName = GeographicName(null, projection.Ellipsoid);

        writer.WriteString("type", "ProjectedCRS");
        writer.WriteString("name", ProjectedName(projection, baseName, methodName));

        writer.WriteStartObject("base_crs");
        WriteGeographicBody(writer, null, projection.DatumName, projection.Ellipsoid, projection.Ellipsoid.Srid);
        writer.WriteEndObject();

        writer.WriteStartObject("conversion");
        writer.WriteString("name", ConversionName(projection, methodName));

        writer.WriteStartObject("method");
        writer.WriteString("name", methodName);
        WriteId(writer, methodCode);
        writer.WriteEndObject();

        writer.WriteStartArray("parameters");

        foreach (var (name, code, value, unit) in parameters)
        {
            writer.WriteStartObject();
            writer.WriteString("name", name);
            writer.WriteNumber("value", value);
            writer.WriteString("unit", unit);
            WriteId(writer, code);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();

        writer.WriteStartObject("coordinate_system");
        writer.WriteString("subtype", "Cartesian");
        writer.WriteStartArray("axis");
        WriteAxis(writer, "Easting", "E", "east", "metre");
        WriteAxis(writer, "Northing", "N", "north", "metre");
        writer.WriteEndArray();
        writer.WriteEndObject();

        WriteId(writer, projection.Srid);
    }

    private static string ConversionName(MapProjectionBase projection, string methodName)
        => projection.Type == SpatialReferenceType.UTM ? UtmZoneName(projection) : methodName;

    private static string ProjectedName(MapProjectionBase projection, string baseName, string methodName)
    {
        if (!string.IsNullOrWhiteSpace(projection.Title))
            return projection.Title;

        return projection.Type switch
        {
            SpatialReferenceType.UTM => $"{baseName} / {UtmZoneName(projection)}",
            SpatialReferenceType.WebMercator => $"{baseName} / Pseudo-Mercator",
            _ => $"{baseName} / {methodName}",
        };
    }

    private static string UtmZoneName(MapProjectionBase utm)
        => $"UTM zone {MapProjects.FindUtmZone(utm.CentralMeridian)}{(utm.FalseNorthing == 0 ? "N" : "S")}";

    private static (string Name, int Code, List<(string Name, int Code, double Value, string Unit)> Parameters) Method(MapProjectionBase p)
    {
        (string, int, double, string) LatitudeOfNaturalOrigin(double v) => ("Latitude of natural origin", 8801, v, "degree");
        (string, int, double, string) LongitudeOfNaturalOrigin() => ("Longitude of natural origin", 8802, p.CentralMeridian, "degree");
        (string, int, double, string) ScaleFactor() => ("Scale factor at natural origin", 8805, p.ScaleFactor, "unity");
        (string, int, double, string) FalseEasting() => ("False easting", 8806, p.FalseEasting, "metre");
        (string, int, double, string) FalseNorthing() => ("False northing", 8807, p.FalseNorthing, "metre");

        switch (p)
        {
            case LambertConformalConic2P lcc:
                return ("Lambert Conic Conformal (2SP)", 9802, new()
                {
                    ("Latitude of false origin", 8821, lcc.LatitudeOfOrigin, "degree"),
                    ("Longitude of false origin", 8822, lcc.CentralMeridian, "degree"),
                    ("Latitude of 1st standard parallel", 8823, lcc.StandardParallel1, "degree"),
                    ("Latitude of 2nd standard parallel", 8824, lcc.StandardParallel2, "degree"),
                    ("Easting at false origin", 8826, lcc.FalseEasting, "metre"),
                    ("Northing at false origin", 8827, lcc.FalseNorthing, "metre"),
                });

            case LambertConformalConic1P:
                return ("Lambert Conic Conformal (1SP)", 9801, new()
                {
                    LatitudeOfNaturalOrigin(p.LatitudeOfOrigin), LongitudeOfNaturalOrigin(), ScaleFactor(), FalseEasting(), FalseNorthing(),
                });

            case LambertAzimuthalEqualArea:
                return ("Lambert Azimuthal Equal Area", 9820, new()
                {
                    LatitudeOfNaturalOrigin(p.LatitudeOfOrigin), LongitudeOfNaturalOrigin(), FalseEasting(), FalseNorthing(),
                });

            case PolarStereographic { Variant: PolarStereographicVariant.A }:
                return ("Polar Stereographic (variant A)", 9810, new()
                {
                    LatitudeOfNaturalOrigin(p.LatitudeOfOrigin), LongitudeOfNaturalOrigin(), ScaleFactor(), FalseEasting(), FalseNorthing(),
                });

            case PolarStereographic:
                return ("Polar Stereographic (variant B)", 9829, new()
                {
                    ("Latitude of standard parallel", 8832, p.StandardParallel1, "degree"),
                    ("Longitude of origin", 8833, p.CentralMeridian, "degree"),
                    FalseEasting(), FalseNorthing(),
                });

            case ObliqueStereographic:
                return ("Oblique Stereographic", 9809, new()
                {
                    LatitudeOfNaturalOrigin(p.LatitudeOfOrigin), LongitudeOfNaturalOrigin(), ScaleFactor(), FalseEasting(), FalseNorthing(),
                });

            case HotineObliqueMercator hotine:
            {
                var parameters = new List<(string Name, int Code, double Value, string Unit)>()
                {
                    ("Latitude of projection centre", 8811, hotine.LatitudeOfOrigin, "degree"),
                    ("Longitude of projection centre", 8812, hotine.CentralMeridian, "degree"),
                    ("Azimuth at projection centre", 8813, hotine.Azimuth, "degree"),
                    ("Angle from Rectified to Skew Grid", 8814, hotine.RectifiedGridAngle, "degree"),
                    ("Scale factor at projection centre", 8815, hotine.ScaleFactor, "unity"),
                };

                if (hotine.Variant == HotineObliqueMercatorVariant.A)
                {
                    parameters.Add(FalseEasting());
                    parameters.Add(FalseNorthing());

                    return ("Hotine Oblique Mercator (variant A)", 9812, parameters);
                }

                parameters.Add(("Easting at projection centre", 8816, hotine.FalseEasting, "metre"));
                parameters.Add(("Northing at projection centre", 8817, hotine.FalseNorthing, "metre"));

                return ("Hotine Oblique Mercator (variant B)", 9815, parameters);
            }

            case AlbersEqualAreaConic albers:
                return ("Albers Equal Area", 9822, new()
                {
                    ("Latitude of false origin", 8821, albers.LatitudeOfOrigin, "degree"),
                    ("Longitude of false origin", 8822, albers.CentralMeridian, "degree"),
                    ("Latitude of 1st standard parallel", 8823, albers.StandardParallel1, "degree"),
                    ("Latitude of 2nd standard parallel", 8824, albers.StandardParallel2, "degree"),
                    ("Easting at false origin", 8826, albers.FalseEasting, "metre"),
                    ("Northing at false origin", 8827, albers.FalseNorthing, "metre"),
                });
        }

        switch (p.Type)
        {
            case SpatialReferenceType.UTM:
            case SpatialReferenceType.TransverseMercator:
                return ("Transverse Mercator", 9807, new()
                {
                    LatitudeOfNaturalOrigin(p.LatitudeOfOrigin), LongitudeOfNaturalOrigin(), ScaleFactor(), FalseEasting(), FalseNorthing(),
                });

            case SpatialReferenceType.Mercator:
                return ("Mercator (variant A)", 9804, new()
                {
                    LatitudeOfNaturalOrigin(0), LongitudeOfNaturalOrigin(), ScaleFactor(), FalseEasting(), FalseNorthing(),
                });

            case SpatialReferenceType.WebMercator:
                return ("Popular Visualisation Pseudo Mercator", 1024, new()
                {
                    LatitudeOfNaturalOrigin(0), LongitudeOfNaturalOrigin(), FalseEasting(), FalseNorthing(),
                });

            case SpatialReferenceType.CylindricalEqualArea:
                return ("Lambert Cylindrical Equal Area", 9835, new()
                {
                    ("Latitude of 1st standard parallel", 8823, p.StandardParallel1, "degree"), LongitudeOfNaturalOrigin(), FalseEasting(), FalseNorthing(),
                });

            default:
                throw new NotSupportedException($"PROJJSON for {p.Type} is not supported.");
        }
    }

    // ------------------------------------------------------------------ pieces

    private static void WriteAxis(Utf8JsonWriter writer, string name, string abbreviation, string direction, string unit)
    {
        writer.WriteStartObject();
        writer.WriteString("name", name);
        writer.WriteString("abbreviation", abbreviation);
        writer.WriteString("direction", direction);
        writer.WriteString("unit", unit);
        writer.WriteEndObject();
    }

    private static void WriteId(Utf8JsonWriter writer, int code)
    {
        if (code <= 0)
            return;

        writer.WriteStartObject("id");
        writer.WriteString("authority", "EPSG");
        writer.WriteNumber("code", code);
        writer.WriteEndObject();
    }
}
