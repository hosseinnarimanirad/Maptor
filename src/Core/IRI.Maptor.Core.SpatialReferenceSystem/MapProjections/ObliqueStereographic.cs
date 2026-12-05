using System;

using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>
/// Oblique stereographic, the "double" stereographic (EPSG method 9809; ESRI <c>Double_Stereographic</c>):
/// conformal, true in direction from its centre. The ellipsoid is first mapped conformally onto a sphere
/// (Gauss), and the sphere is then projected stereographically. National grids of the Netherlands (RD New,
/// EPSG 28992), Romania (Stereo 70) and New Brunswick and Prince Edward Island.
/// </summary>
/// <remarks>
/// IOGP Guidance Note 7-2 §3.5.1. Its w = (S₁ S₂^e)^n is T(φ)^(−2n) with Snyder's conformal t, which
/// gives the inverse through <see cref="AuxiliaryLatitudes.LatitudeFromT"/>. The spherical step uses
/// Snyder's 21-4 to 21-15, so the inverse holds far from the centre too.
/// </remarks>
public class ObliqueStereographic : MapProjectionBase
{
    private const double DegreeToRadian = Math.PI / 180.0;

    private const double RadianToDegree = 180.0 / Math.PI;

    /// <summary>n and c of the Gauss sphere, 2 R k₀, and the conformal latitude χ₀ of the centre.</summary>
    private readonly double _n, _c, _twoRk0, _sinChi0, _cosChi0;

    public override SpatialReferenceType Type => SpatialReferenceType.ObliqueStereographic;

    /// <param name="latitudeOfOrigin">The latitude of the centre (EPSG 8801).</param>
    /// <param name="centralMeridian">The longitude of the centre (EPSG 8802).</param>
    /// <param name="scaleFactor">The scale factor at the centre (EPSG 8805).</param>
    public ObliqueStereographic(Ellipsoid ellipsoid,
                                double latitudeOfOrigin,
                                double centralMeridian,
                                double scaleFactor,
                                double falseEasting = 0,
                                double falseNorthing = 0,
                                int srid = 0)
        : base(string.Empty, ellipsoid, srid)
    {
        _latitudeOfOrigin = latitudeOfOrigin;
        _centralMeridian = centralMeridian;
        _scaleFactor = scaleFactor;
        _falseEasting = falseEasting;
        _falseNorthing = falseNorthing;

        double a = ellipsoid.SemiMajorAxis.Value;

        double e = ellipsoid.FirstEccentricity;

        double e2 = e * e;

        double phi0 = latitudeOfOrigin * DegreeToRadian;

        double sin0 = Math.Sin(phi0), cos0 = Math.Cos(phi0);

        // the radius of the Gauss sphere: √(ρ₀ ν₀)
        double radius = a * Math.Sqrt(1 - e2) / (1 - e2 * sin0 * sin0);

        _n = Math.Sqrt(1 + e2 * Math.Pow(cos0, 4) / (1 - e2));

        double w1 = Math.Pow(AuxiliaryLatitudes.T(phi0, e), -2 * _n);

        double sinChi = (w1 - 1) / (w1 + 1);

        _c = (_n + sin0) * (1 - sinChi) / ((_n - sin0) * (1 + sinChi));

        double w2 = _c * w1;

        _sinChi0 = (w2 - 1) / (w2 + 1);

        _cosChi0 = Math.Sqrt(1 - _sinChi0 * _sinChi0);

        _twoRk0 = 2 * radius * scaleFactor;
    }

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        double w = _c * Math.Pow(AuxiliaryLatitudes.T(point.Y * DegreeToRadian, _ellipsoid.FirstEccentricity), -2 * _n);

        double sinChi = (w - 1) / (w + 1);

        double cosChi = Math.Sqrt(Math.Max(0, 1 - sinChi * sinChi));

        double lambda = _n * MapProjects.NormalizeLongitude(point.X - _centralMeridian) * DegreeToRadian;

        double cosLambda = Math.Cos(lambda);

        double b = 1 + sinChi * _sinChi0 + cosChi * _cosChi0 * cosLambda;

        return new TPoint()
        {
            X = _falseEasting + _twoRk0 * cosChi * Math.Sin(lambda) / b,
            Y = _falseNorthing + _twoRk0 * (sinChi * _cosChi0 - cosChi * _sinChi0 * cosLambda) / b
        };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        double x = point.X - _falseEasting;

        double y = point.Y - _falseNorthing;

        double rho = Math.Sqrt(x * x + y * y);

        double sinChi, lambda;

        if (rho == 0)
        {
            sinChi = _sinChi0;

            lambda = 0;
        }
        else
        {
            // the angular distance from the centre on the Gauss sphere (Snyder 21-14, 21-15)
            double angle = 2 * Math.Atan(rho / _twoRk0);

            double sinAngle = Math.Sin(angle), cosAngle = Math.Cos(angle);

            sinChi = cosAngle * _sinChi0 + y * sinAngle * _cosChi0 / rho;

            lambda = Math.Atan2(x * sinAngle, rho * _cosChi0 * cosAngle - y * _sinChi0 * sinAngle);
        }

        // back from χ to w = (1 + sin χ)/(1 − sin χ) = c t^(−2n), and so to t and φ
        double t = Math.Pow((1 - sinChi) * _c / (1 + sinChi), 1 / (2 * _n));

        return new TPoint()
        {
            X = MapProjects.NormalizeLongitude(_centralMeridian + lambda / _n * RadianToDegree),
            Y = AuxiliaryLatitudes.LatitudeFromT(t, _ellipsoid.FirstEccentricity) * RadianToDegree
        };
    }

    protected override int GetSrid() => _srid;
}
