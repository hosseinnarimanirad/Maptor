using IRI.Maptor.Core.Common.Primitives;
using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

public class TransverseMercator : MapProjectionBase
{
    //readonly double _falseEasting, _falseNorthing, _centralMeridian, _scaleFactor = 1.0, _latitude_Of_Origin;

    public override SpatialReferenceType Type
    {
        get
        {
            return SpatialReferenceType.TransverseMercator;
        }
    }

    public TransverseMercator() : this(Ellipsoids.WGS84)
    {
    }

    public TransverseMercator(Ellipsoid ellipsoid) : this(ellipsoid, 0, 0, 0, 0, 1)
    {
    }

    public TransverseMercator(Ellipsoid ellipsoid, double centralMeridian, double latitudeOfOrigin, double falseEasting, double falseNorthing, double scaleFactor, int srid = 0)
        : base(string.Empty, ellipsoid, srid)
    {
        this._falseEasting = falseEasting;

        this._falseNorthing = falseNorthing;

        this._centralMeridian = centralMeridian;

        this._scaleFactor = scaleFactor;

        this._latitudeOfOrigin = latitudeOfOrigin;

        // On the central meridian the series gives the meridian arc from the equator.
        this._meridianArcToOrigin = MapProjects.GeodeticToTransverseMercator(new Point(0, latitudeOfOrigin), ellipsoid).Y;
    }

    /// <summary>
    /// The meridian arc from the equator to the latitude of origin, unscaled. The latitude of origin
    /// moves the northing origin along the meridian; it is not an offset of the latitude.
    /// </summary>
    private readonly double _meridianArcToOrigin;

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        var tempLongitude = point.X - _centralMeridian;

        var result = MapProjects.GeodeticToTransverseMercator(new Point(tempLongitude, point.Y), this._ellipsoid);

        return new TPoint()
        {
            X = result.X * _scaleFactor + _falseEasting,
            Y = (result.Y - _meridianArcToOrigin) * _scaleFactor + _falseNorthing
        };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        double tempX = (point.X - _falseEasting) / _scaleFactor;

        double tempY = (point.Y - _falseNorthing) / _scaleFactor + _meridianArcToOrigin;

        Point result = MapProjects.TransverseMercatorToGeodetic(new Point(tempX, tempY), _ellipsoid);

        return new TPoint()
        {
            X = result.X + _centralMeridian,
            Y = result.Y
        };
    }


    protected override int GetSrid()
    {
        return _srid;
    }
}
