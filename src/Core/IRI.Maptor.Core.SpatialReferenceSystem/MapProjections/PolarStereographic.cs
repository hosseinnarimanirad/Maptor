using System;

using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>How a <see cref="PolarStereographic"/> fixes its scale: the two EPSG variants.</summary>
public enum PolarStereographicVariant
{
    /// <summary>EPSG 9810: a scale factor at the pole (UPS: 0.994).</summary>
    A,

    /// <summary>EPSG 9829: a standard parallel where scale is true (EPSG 3413: 70°N, 3031: 71°S).</summary>
    B,
}

/// <summary>
/// Polar stereographic: conformal, centred on a pole. Polar data (sea ice, Antarctica, EPSG 3413, 3031,
/// 3995) and the Universal Polar Stereographic grids that take over from UTM beyond 84°N and 80°S
/// (EPSG 32661, 32761).
/// </summary>
/// <remarks>
/// Snyder, "Map Projections — A Working Manual", eqs. 21-33 to 21-40; IOGP Guidance Note 7-2 §3.5.2.
/// Both variants are one formula, ρ = 2 a k₀ t / √((1+e)^(1+e) (1−e)^(1−e)): variant B only derives k₀
/// from its standard parallel. Create one with <see cref="VariantA"/> or <see cref="VariantB"/>.
/// </remarks>
public class PolarStereographic : MapProjectionBase
{
    private const double DegreeToRadian = Math.PI / 180.0;

    private const double RadianToDegree = 180.0 / Math.PI;

    /// <summary>2 a k₀ / √((1+e)^(1+e) (1−e)^(1−e)): ρ over t.</summary>
    private readonly double _rhoOverT;

    public override SpatialReferenceType Type => SpatialReferenceType.PolarStereographic;

    public PolarStereographicVariant Variant { get; }

    public bool IsNorthPole => _latitudeOfOrigin > 0;

    /// <summary>
    /// The latitude of true scale: the standard parallel of variant B; the pole for variant A.
    /// </summary>
    public double LatitudeOfTrueScale => Variant == PolarStereographicVariant.B ? _standardParallel1 : _latitudeOfOrigin;

    private PolarStereographic(Ellipsoid ellipsoid,
                               PolarStereographicVariant variant,
                               bool isNorthPole,
                               double standardParallel,
                               double centralMeridian,
                               double scaleFactor,
                               double falseEasting,
                               double falseNorthing,
                               int srid)
        : base(string.Empty, ellipsoid, srid)
    {
        Variant = variant;
        _latitudeOfOrigin = isNorthPole ? 90 : -90;
        _standardParallel1 = standardParallel;
        _centralMeridian = centralMeridian;
        _falseEasting = falseEasting;
        _falseNorthing = falseNorthing;

        double e = ellipsoid.FirstEccentricity;

        double c = Math.Sqrt(Math.Pow(1 + e, 1 + e) * Math.Pow(1 - e, 1 - e));

        if (variant == PolarStereographicVariant.B && Math.Abs(Math.Abs(standardParallel) - 90) > 1e-10)
        {
            // Snyder 21-34 with t_c and m_c of the standard parallel (on the pole's side, so |φc|)
            double phiC = Math.Abs(standardParallel) * DegreeToRadian;

            scaleFactor = AuxiliaryLatitudes.M(phiC, e) * c / (2 * AuxiliaryLatitudes.T(phiC, e));
        }

        // for variant B this is the scale at the pole that its standard parallel implies
        _scaleFactor = scaleFactor;

        _rhoOverT = 2 * ellipsoid.SemiMajorAxis.Value * scaleFactor / c;
    }

    /// <summary>Variant A (EPSG 9810): the pole and the scale factor there.</summary>
    public static PolarStereographic VariantA(Ellipsoid ellipsoid, bool isNorthPole, double centralMeridian, double scaleFactor,
                                              double falseEasting = 0, double falseNorthing = 0, int srid = 0)
        => new(ellipsoid, PolarStereographicVariant.A, isNorthPole, isNorthPole ? 90 : -90, centralMeridian, scaleFactor, falseEasting, falseNorthing, srid);

    /// <summary>
    /// Variant B (EPSG 9829): the standard parallel, whose sign picks the pole (positive: north).
    /// </summary>
    /// <param name="centralMeridian">The longitude of origin (EPSG 8833): the meridian along the grid's y axis.</param>
    public static PolarStereographic VariantB(Ellipsoid ellipsoid, double standardParallel, double centralMeridian,
                                              double falseEasting = 0, double falseNorthing = 0, int srid = 0)
    {
        if (standardParallel == 0)
            throw new ArgumentException("The standard parallel of a polar stereographic cannot be the equator.", nameof(standardParallel));

        return new(ellipsoid, PolarStereographicVariant.B, standardParallel > 0, standardParallel, centralMeridian, 1, falseEasting, falseNorthing, srid);
    }

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        // the south aspect is the north one with the latitude and the grid's y axis turned over
        double sign = IsNorthPole ? 1 : -1;

        double rho = _rhoOverT * AuxiliaryLatitudes.T(sign * point.Y * DegreeToRadian, _ellipsoid.FirstEccentricity);

        double lambda = (point.X - _centralMeridian) * DegreeToRadian;

        return new TPoint()
        {
            X = _falseEasting + rho * Math.Sin(lambda),
            Y = _falseNorthing - sign * rho * Math.Cos(lambda)
        };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        double sign = IsNorthPole ? 1 : -1;

        double x = point.X - _falseEasting;

        double y = point.Y - _falseNorthing;

        double rho = Math.Sqrt(x * x + y * y);

        // at the pole every longitude is right: keep the central meridian (Atan2(0, -0) would give 180°)
        double lambda = rho == 0 ? 0 : Math.Atan2(x, -sign * y);

        double latitude = AuxiliaryLatitudes.LatitudeFromT(rho / _rhoOverT, _ellipsoid.FirstEccentricity);

        return new TPoint()
        {
            X = MapProjects.NormalizeLongitude(_centralMeridian + lambda * RadianToDegree),
            Y = sign * latitude * RadianToDegree
        };
    }

    protected override int GetSrid() => _srid;
}
