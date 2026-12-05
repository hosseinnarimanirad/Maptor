using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Core.SpatialReferenceSystem;

public static class SridHelper
{
    public const string GeodeticWGS84Name = "GCS_WGS_1984";

    public const int GeodeticWGS84 = 4326;

    public const int WebMercator = 3857;

    public const int EsriWebMercator = 102100;

    public const int UtmNorthZone38 = 32638;

    public const int UtmNorthZone39 = 32639;

    public const int UtmNorthZone40 = 32640;

    public const int UtmNorthZone41 = 32641;

    // https://epsg.io/3395
    public const int Mercator = 3395;

    // https://epsg.io/54034
    public const int CylindricalEqualArea = 54034;

    // https://epsg.io/5070
    public const int AlbersConusNad83 = 5070;

    // https://epsg.io/3577
    public const int AlbersAustraliaGda94 = 3577;

    /// <summary>
    /// Returns EPSG SRID for UTM Northern hemisphere (32600 + zone).
    /// </summary>
    public static int GetUtmSrid(int zone) => UTM.GetSrid(zone, isNorthHemisphere: true);

    /// <summary>
    /// Returns EPSG SRID for UTM Southern hemisphere (32700 + zone).
    /// </summary>
    public static int GetUtmSouthSrid(int zone) => UTM.GetSrid(zone, isNorthHemisphere: false);

    public static SrsBase? AsSrsBase(int srid)
    {
        switch (srid)
        {
            case GeodeticWGS84:
                return SrsBases.GeodeticWgs84/*new NoProjection("Wgs84", Ellipsoids.WGS84)*/;// { DatumName = this.Geogcs.Values?.First() };

            case WebMercator:
            case EsriWebMercator:
                return SrsBases.WebMercator;

            case UtmNorthZone38:
                return SrsBases.UtmNorthZone38; // new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(38));

            case UtmNorthZone39:
                return SrsBases.UtmNorthZone39; // new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(39));

            case UtmNorthZone40:
                return SrsBases.UtmNorthZone40; // new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(40));

            case UtmNorthZone41:
                return SrsBases.UtmNorthZone41; // new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(41));

            case Mercator:
                return new Mercator();

            case CylindricalEqualArea:
                return new CylindricalEqualArea();

            case AlbersConusNad83:
                return SrsBases.AlbersConusNad83;

            case AlbersAustraliaGda94:
                return SrsBases.AlbersAustraliaGda94;

            default:
                if (srid >= 32601 && srid <= 32660)
                {
                    int zone = srid - 32600;
                    return UTM.CreateForZone(Ellipsoids.WGS84, zone);
                }
                if (srid >= 32701 && srid <= 32760)
                {
                    int zone = srid - 32700;
                    return UTM.CreateForZone(Ellipsoids.WGS84, zone, isNorthHemisphere: false);
                }
                return null;
        }
    }

    public static (bool isUtm, int? zone, bool? isNorthHemisphere) GetUtmZone(int srid)
    {
        if (srid >= 32601 && srid <= 32660)
        {
            //SelectedSrsOption = _utmOption;
            //UtmZone = srid - 32600;
            //IsNorthHemisphere = true;
            return (isUtm: true, zone: srid - 32600, isNorthHemisphere: true);
        }
        else if (srid >= 32701 && srid <= 32760)
        {
            //SelectedSrsOption = _utmOption;
            //UtmZone = srid - 32700;
            //IsNorthHemisphere = false;
            return (isUtm: true, zone: srid - 32700, isNorthHemisphere: false);
        }

        return (false, null, null);
    }
}