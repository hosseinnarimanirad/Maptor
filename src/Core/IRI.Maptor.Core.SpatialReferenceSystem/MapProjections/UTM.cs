using IRI.Maptor.Core.Common.Primitives;
using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

public class UTM : MapProjectionBase
{
    //double _centralLongitude;
    //readonly double _latitude0, _latitude1, _latitude2, _longitude0, _falseEasting, _falseNorthing;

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
    public UTM(Ellipsoid ellipsoid, double centralLongitude, bool isNorthHemisphere = true) : base(string.Empty, ellipsoid, 0)
    {
        this._centralMeridian = centralLongitude;

        this._latitudeOfOrigin = 0;

        this._falseEasting = 500000;

        this._falseNorthing = isNorthHemisphere ? 0 : SouthFalseNorthing;

        this._scaleFactor = 0.9996;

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



    //public override Point FromGeodetic(Point point)
    //{
    //    return MapProjects.GeodeticToUTM(point, this._ellipsoid);
    //}

    //public override Point ToGeodetic(Point point)
    //{
    //    return MapProjects.UTMToGeodetic(point, this._ellipsoid, this._centralMeridian);
    //}

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        var tempLongitude = point.X - _centralMeridian;

        var tempLatitude = point.Y - _latitudeOfOrigin;

        var result = MapProjects.GeodeticToTransverseMercator(new Point(tempLongitude, tempLatitude), this._ellipsoid);

        return new TPoint()
        {
            X = result.X * _scaleFactor + _falseEasting,
            Y = result.Y * _scaleFactor + _falseNorthing
        };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        //return MapProjects.TransverseMercatorToGeodetic(point, this._ellipsoid);

        double tempX = (point.X - _falseEasting) / _scaleFactor;

        double tempY = (point.Y - _falseNorthing) / _scaleFactor;

        Point result = MapProjects.TransverseMercatorToGeodetic(new Point(tempX, tempY), _ellipsoid);

        return new TPoint()
        {
            X = result.X + _centralMeridian,
            Y = result.Y + _latitudeOfOrigin
        };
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
