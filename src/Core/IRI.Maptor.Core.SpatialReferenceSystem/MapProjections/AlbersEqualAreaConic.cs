using System;

using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>
/// Albers equal-area conic (EPSG method 9822): areas are true everywhere, scale is true along the two
/// standard parallels. The usual projection for area statistics of mid-latitude countries and continents
/// (EPSG 5070 USA, 3577 Australia, 102001 Canada).
/// </summary>
/// <remarks>
/// Snyder, "Map Projections — A Working Manual", eqs. 14-1 to 14-21. Works in either hemisphere (the
/// cone constant n is negative south of the equator) and with one standard parallel (both equal).
/// </remarks>
public class AlbersEqualAreaConic : MapProjectionBase
{
    private const double DegreeToRadian = Math.PI / 180.0;

    private const double RadianToDegree = 180.0 / Math.PI;

    /// <summary>The cone constant, C and ρ₀ of Snyder 14-3 to 14-6.</summary>
    private readonly double _n, _c, _rho0;

    public override SpatialReferenceType Type => SpatialReferenceType.AlbersEqualAreaConic;

    /// <param name="latitudeOfOrigin">The latitude of the false origin (EPSG 8821).</param>
    /// <param name="centralMeridian">The longitude of the false origin (EPSG 8822).</param>
    public AlbersEqualAreaConic(Ellipsoid ellipsoid,
                                double standardParallel1,
                                double standardParallel2,
                                double centralMeridian,
                                double latitudeOfOrigin,
                                double falseEasting = 0,
                                double falseNorthing = 0,
                                int srid = 0)
        : base(string.Empty, ellipsoid, srid)
    {
        _standardParallel1 = standardParallel1;
        _standardParallel2 = standardParallel2;
        _centralMeridian = centralMeridian;
        _latitudeOfOrigin = latitudeOfOrigin;
        _falseEasting = falseEasting;
        _falseNorthing = falseNorthing;

        double e = ellipsoid.FirstEccentricity;

        double phi1 = standardParallel1 * DegreeToRadian;
        double phi2 = standardParallel2 * DegreeToRadian;

        double m1 = AuxiliaryLatitudes.M(phi1, e);
        double m2 = AuxiliaryLatitudes.M(phi2, e);

        double q1 = AuxiliaryLatitudes.Q(phi1, e);
        double q2 = AuxiliaryLatitudes.Q(phi2, e);

        // With one standard parallel 14-14 is 0/0; its limit is (dm²/dφ)/(dq/dφ) = sin φ₁.
        _n = Math.Abs(q2 - q1) < 1e-12 ? Math.Sin(phi1) : (m1 * m1 - m2 * m2) / (q2 - q1);

        if (_n == 0)
            throw new ArgumentException("The standard parallels are symmetric about the equator: there is no cone (use cylindrical equal-area).");

        _c = m1 * m1 + _n * q1;

        _rho0 = Rho(latitudeOfOrigin * DegreeToRadian);
    }

    /// <summary>ρ (Snyder 14-3) for a latitude in radians.</summary>
    private double Rho(double latitude)
        => _ellipsoid.SemiMajorAxis.Value * Math.Sqrt(_c - _n * AuxiliaryLatitudes.Q(latitude, _ellipsoid.FirstEccentricity)) / _n;

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        double rho = Rho(point.Y * DegreeToRadian);

        double theta = _n * MapProjects.NormalizeLongitude(point.X - _centralMeridian) * DegreeToRadian;

        return new TPoint()
        {
            X = rho * Math.Sin(theta) + _falseEasting,
            Y = _rho0 - rho * Math.Cos(theta) + _falseNorthing
        };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        double a = _ellipsoid.SemiMajorAxis.Value;

        double x = point.X - _falseEasting;

        double dy = _rho0 - (point.Y - _falseNorthing);

        // Snyder 14-10 and 14-11: ρ takes the sign of n, and so do x and ρ₀ − y before the angle.
        double sign = _n > 0 ? 1 : -1;

        double rho = sign * Math.Sqrt(x * x + dy * dy);

        double theta = Math.Atan2(sign * x, sign * dy);

        double q = (_c - rho * rho * _n * _n / (a * a)) / _n;

        return new TPoint()
        {
            X = _centralMeridian + theta / _n * RadianToDegree,
            Y = AuxiliaryLatitudes.LatitudeFromQ(q, _ellipsoid.FirstEccentricity) * RadianToDegree
        };
    }

    protected override int GetSrid() => _srid;
}
