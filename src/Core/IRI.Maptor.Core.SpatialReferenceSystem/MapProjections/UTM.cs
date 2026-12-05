using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>
/// Universal Transverse Mercator: a <see cref="TransverseMercator"/> fixed to a six-degree zone's central
/// meridian, scale 0.9996, false easting 500 000 m and false northing 0 (north) or 10 000 000 m (south).
/// </summary>
public class UTM : TransverseMercator
{
    public override SpatialReferenceType Type
    {
        get
        {
            return SpatialReferenceType.UTM;
        }
    }

    public UTM(double centralLongitude) : this(Ellipsoids.WGS84, centralLongitude)
    {
    }

    /// <param name="isNorthHemisphere">
    /// False for the southern half of the zone, which has a false northing of 10 000 000 m (EPSG 327xx).
    /// </param>
    public UTM(Ellipsoid ellipsoid, double centralLongitude, bool isNorthHemisphere = true)
        : base(ellipsoid,
               centralMeridian: centralLongitude,
               latitudeOfOrigin: 0,
               falseEasting: 500000,
               falseNorthing: isNorthHemisphere ? 0 : SouthFalseNorthing,
               scaleFactor: 0.9996)
    {
        this.IsNorthHemisphere = isNorthHemisphere;
    }

    public const double SouthFalseNorthing = 10_000_000;

    public bool IsNorthHemisphere { get; }

    public static UTM CreateForZone(int zone, bool isNorthHemisphere = true)
    {
        return CreateForZone(Ellipsoids.WGS84, zone, isNorthHemisphere);
    }

    public static UTM CreateForZone(Ellipsoid ellipsoid, int zone, bool isNorthHemisphere = true)
    {
        var centralLongitude = MapProjects.CalculateCentralMeridian(zone);

        return new UTM(ellipsoid, centralLongitude, isNorthHemisphere);
    }

    public static int GetSrid(int zone, bool isNorthHemisphere = true)
    {
        if (isNorthHemisphere)
        {
            return 32600 + zone;
            //return int.Parse($"326{zone:00}");
        }
        else
        {
            return 32700 + zone;
            //return int.Parse($"326{zone:00}");
        }
    }

    public int GetSrid(bool isNorthHemisphere)
    {
        var zone = MapProjects.FindUtmZone(CentralMeridian);

        return GetSrid(zone, isNorthHemisphere);
    }

    protected override int GetSrid()
    {
        return GetSrid(IsNorthHemisphere);
    }
}
