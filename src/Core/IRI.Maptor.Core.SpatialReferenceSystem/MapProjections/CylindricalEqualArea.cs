using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

public class CylindricalEqualArea : MapProjectionBase
{
    public override SpatialReferenceType Type
    {
        get
        {
            return SpatialReferenceType.CylindricalEqualArea;
        }
    }

    public CylindricalEqualArea() : this(Ellipsoids.WGS84)
    {
    }

    public CylindricalEqualArea(Ellipsoid ellipsoid) : this(string.Empty, ellipsoid)
    {
    }

    /// <param name="standardParallel">The latitude of true scale (EPSG "Latitude of 1st standard parallel").</param>
    public CylindricalEqualArea(string title,
                                Ellipsoid ellipsoid,
                                int srid = 0,
                                double centralMeridian = 0,
                                double standardParallel = 0,
                                double falseEasting = 0,
                                double falseNorthing = 0) : base(title, ellipsoid, srid)
    {
        this._centralMeridian = centralMeridian;

        this._standardParallel1 = standardParallel;

        this._falseEasting = falseEasting;

        this._falseNorthing = falseNorthing;
    }

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        var result = MapProjects.GeodeticToCylindricalEqualArea(point, this._ellipsoid, _centralMeridian, _standardParallel1);

        return new TPoint() { X = result.X + _falseEasting, Y = result.Y + _falseNorthing };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        var shifted = new TPoint() { X = point.X - _falseEasting, Y = point.Y - _falseNorthing };

        return MapProjects.CylindricalEqualAreaToGeodetic(shifted, this._ellipsoid, _centralMeridian, _standardParallel1);
    }

    protected override int GetSrid()
    {
        return _srid;
    }
}
