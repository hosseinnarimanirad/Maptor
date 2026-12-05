using System;

using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>
/// Lambert azimuthal equal-area (EPSG method 9820): areas are true everywhere, and directions and scale
/// are true at the centre. The European statistical grid (EPSG 3035, INSPIRE) and the usual polar
/// equal-area grids (EPSG 3571–3576, NSIDC EASE-Grid 2.0 6931/6932).
/// </summary>
/// <remarks>
/// Snyder, "Map Projections — A Working Manual", eqs. 24-1 to 24-23, in its oblique form (any centre
/// latitude) and its polar form (centre at a pole, where the oblique formulas divide by cos β₁ = 0).
/// The point opposite the centre cannot be projected; it maps onto the whole bounding circle.
/// </remarks>
public class LambertAzimuthalEqualArea : MapProjectionBase
{
    private const double DegreeToRadian = Math.PI / 180.0;

    private const double RadianToDegree = 180.0 / Math.PI;

    private readonly Aspect _aspect;

    /// <summary>q at the pole, the radius Rq of the sphere of equal area, and D, sin β₁, cos β₁ (Snyder 24-3 to 24-20).</summary>
    private readonly double _qp, _rq, _d, _sinBeta1, _cosBeta1;

    private enum Aspect { Oblique, NorthPole, SouthPole }

    public override SpatialReferenceType Type => SpatialReferenceType.LambertAzimuthalEqualArea;

    /// <param name="latitudeOfOrigin">The latitude of the centre (EPSG 8801); ±90 for the polar form.</param>
    /// <param name="centralMeridian">The longitude of the centre (EPSG 8802).</param>
    public LambertAzimuthalEqualArea(Ellipsoid ellipsoid,
                                     double latitudeOfOrigin,
                                     double centralMeridian,
                                     double falseEasting = 0,
                                     double falseNorthing = 0,
                                     int srid = 0)
        : base(string.Empty, ellipsoid, srid)
    {
        _latitudeOfOrigin = latitudeOfOrigin;
        _centralMeridian = centralMeridian;
        _falseEasting = falseEasting;
        _falseNorthing = falseNorthing;

        double e = ellipsoid.FirstEccentricity;

        double a = ellipsoid.SemiMajorAxis.Value;

        _qp = AuxiliaryLatitudes.QAtPole(e);

        _rq = a * Math.Sqrt(_qp / 2);

        _aspect = Math.Abs(latitudeOfOrigin - 90) < 1e-10 ? Aspect.NorthPole
                : Math.Abs(latitudeOfOrigin + 90) < 1e-10 ? Aspect.SouthPole
                : Aspect.Oblique;

        if (_aspect != Aspect.Oblique)
            return;

        double phi1 = latitudeOfOrigin * DegreeToRadian;

        double beta1 = Math.Asin(AuxiliaryLatitudes.Q(phi1, e) / _qp);

        _sinBeta1 = Math.Sin(beta1);

        _cosBeta1 = Math.Cos(beta1);

        _d = a * AuxiliaryLatitudes.M(phi1, e) / (_rq * _cosBeta1);
    }

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        double a = _ellipsoid.SemiMajorAxis.Value;

        double e = _ellipsoid.FirstEccentricity;

        double q = AuxiliaryLatitudes.Q(point.Y * DegreeToRadian, e);

        double lambda = MapProjects.NormalizeLongitude(point.X - _centralMeridian) * DegreeToRadian;

        double x, y;

        switch (_aspect)
        {
            case Aspect.NorthPole:
            {
                // Snyder 24-23 and 21-30/31: ρ = a √(qp − q)
                double rho = a * Math.Sqrt(Math.Max(0, _qp - q));
                x = rho * Math.Sin(lambda);
                y = -rho * Math.Cos(lambda);
                break;
            }

            case Aspect.SouthPole:
            {
                // the mirror image of the north case: Q(−φ) rather than −Q(φ), whose log term is not
                // bit-exactly odd, so qp + q at the pole would leave ~1e-16 and ρ ≈ 6 cm after the root
                double rho = a * Math.Sqrt(Math.Max(0, _qp - AuxiliaryLatitudes.Q(-point.Y * DegreeToRadian, e)));
                x = rho * Math.Sin(lambda);
                y = rho * Math.Cos(lambda);
                break;
            }

            default:
            {
                double beta = Math.Asin(Math.Max(-1, Math.Min(1, q / _qp)));

                double sinBeta = Math.Sin(beta), cosBeta = Math.Cos(beta), cosLambda = Math.Cos(lambda);

                // Snyder 24-19
                double b = _rq * Math.Sqrt(2 / (1 + _sinBeta1 * sinBeta + _cosBeta1 * cosBeta * cosLambda));

                // Snyder 24-21, 24-22
                x = b * _d * cosBeta * Math.Sin(lambda);
                y = b / _d * (_cosBeta1 * sinBeta - _sinBeta1 * cosBeta * cosLambda);
                break;
            }
        }

        return new TPoint() { X = x + _falseEasting, Y = y + _falseNorthing };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        double a = _ellipsoid.SemiMajorAxis.Value;

        double e = _ellipsoid.FirstEccentricity;

        double x = point.X - _falseEasting;

        double y = point.Y - _falseNorthing;

        double q, lambda;

        switch (_aspect)
        {
            case Aspect.NorthPole:
            {
                double rho2 = x * x + y * y;
                q = _qp - rho2 / (a * a);
                lambda = Math.Atan2(x, -y);
                break;
            }

            case Aspect.SouthPole:
            {
                double rho2 = x * x + y * y;
                q = -(_qp - rho2 / (a * a));
                lambda = Math.Atan2(x, y);
                break;
            }

            default:
            {
                // Snyder 24-28 to 24-30
                double rho = Math.Sqrt(x / _d * (x / _d) + _d * y * (_d * y));

                if (rho < 1e-12)
                    return new TPoint() { X = _centralMeridian, Y = _latitudeOfOrigin };

                double c = 2 * Math.Asin(Math.Min(1, rho / (2 * _rq)));

                double sinC = Math.Sin(c), cosC = Math.Cos(c);

                double sinBetaPrime = cosC * _sinBeta1 + _d * y * sinC * _cosBeta1 / rho;

                q = _qp * sinBetaPrime;

                lambda = Math.Atan2(x * sinC, _d * rho * _cosBeta1 * cosC - _d * _d * y * _sinBeta1 * sinC);
                break;
            }
        }

        return new TPoint()
        {
            X = _centralMeridian + lambda * RadianToDegree,
            Y = AuxiliaryLatitudes.LatitudeFromQ(q, e) * RadianToDegree
        };
    }

    protected override int GetSrid() => _srid;
}
