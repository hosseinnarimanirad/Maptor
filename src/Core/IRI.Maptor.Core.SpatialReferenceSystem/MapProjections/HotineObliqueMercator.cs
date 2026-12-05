using System;

using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>Where a <see cref="HotineObliqueMercator"/> puts its false origin: the two EPSG variants.</summary>
public enum HotineObliqueMercatorVariant
{
    /// <summary>
    /// EPSG 9812: false easting and northing at the natural origin, where the initial line crosses the
    /// equator of the aposphere (Malaysia and Borneo RSO, Alaska zone 1).
    /// </summary>
    A,

    /// <summary>EPSG 9815: easting and northing at the projection centre (Switzerland LV95/LV03).</summary>
    B,
}

/// <summary>
/// Hotine oblique Mercator (rectified skew orthomorphic): a conformal Mercator whose central line is a
/// great-circle-like initial line at an azimuth through the projection centre, for areas that run
/// obliquely (Switzerland EPSG 2056/21781, Peninsular and East Malaysia EPSG 3375/3376, Alaska panhandle).
/// </summary>
/// <remarks>
/// IOGP Guidance Note 7-2 §3.2.4 (Snyder ch. 9). <see cref="MapProjectionBase.LatitudeOfOrigin"/> and
/// <see cref="MapProjectionBase.CentralMeridian"/> hold the projection centre;
/// <see cref="MapProjectionBase.ScaleFactor"/> is the scale on the initial line.
/// </remarks>
public class HotineObliqueMercator : MapProjectionBase
{
    private const double DegreeToRadian = Math.PI / 180.0;

    private const double RadianToDegree = 180.0 / Math.PI;

    /// <summary>A, B, H, γ₀, λ₀ (radians), u of the centre, γc (radians), of GN 7-2.</summary>
    private readonly double _a, _b, _h, _sinGamma0, _cosGamma0, _lambda0, _uCentre, _sinGammaC, _cosGammaC;

    public override SpatialReferenceType Type => SpatialReferenceType.HotineObliqueMercator;

    public HotineObliqueMercatorVariant Variant { get; }

    /// <summary>The azimuth of the initial line at the projection centre, in degrees (EPSG 8813).</summary>
    public double Azimuth { get; }

    /// <summary>The angle from the rectified to the skew grid, in degrees (EPSG 8814).</summary>
    public double RectifiedGridAngle { get; }

    /// <param name="latitudeOfCentre">The latitude of the projection centre (EPSG 8811).</param>
    /// <param name="longitudeOfCentre">The longitude of the projection centre (EPSG 8812).</param>
    /// <param name="azimuth">The azimuth of the initial line at the centre (EPSG 8813).</param>
    /// <param name="rectifiedGridAngle">
    /// The angle from the rectified to the skew grid (EPSG 8814); <c>null</c> takes the azimuth, as the
    /// ESRI <c>Hotine_Oblique_Mercator_Azimuth_*</c> projections, which have no such parameter, mean.
    /// </param>
    /// <param name="scaleFactor">The scale factor on the initial line (EPSG 8815).</param>
    /// <param name="falseEasting">Variant A: false easting (EPSG 8806); variant B: easting at the centre (EPSG 8816).</param>
    /// <param name="falseNorthing">Variant A: false northing (EPSG 8807); variant B: northing at the centre (EPSG 8817).</param>
    public HotineObliqueMercator(Ellipsoid ellipsoid,
                                 HotineObliqueMercatorVariant variant,
                                 double latitudeOfCentre,
                                 double longitudeOfCentre,
                                 double azimuth,
                                 double? rectifiedGridAngle,
                                 double scaleFactor,
                                 double falseEasting = 0,
                                 double falseNorthing = 0,
                                 int srid = 0)
        : base(string.Empty, ellipsoid, srid)
    {
        if (Math.Abs(latitudeOfCentre) >= 90)
            throw new ArgumentException("The projection centre cannot be a pole.", nameof(latitudeOfCentre));

        Variant = variant;
        Azimuth = azimuth;
        RectifiedGridAngle = rectifiedGridAngle ?? azimuth;
        _latitudeOfOrigin = latitudeOfCentre;
        _centralMeridian = longitudeOfCentre;
        _scaleFactor = scaleFactor;
        _falseEasting = falseEasting;
        _falseNorthing = falseNorthing;

        double e = ellipsoid.FirstEccentricity;

        double e2 = e * e;

        double phiC = latitudeOfCentre * DegreeToRadian;

        double alphaC = azimuth * DegreeToRadian;

        double sinPhiC = Math.Sin(phiC), cosPhiC = Math.Cos(phiC);

        double signPhiC = phiC < 0 ? -1 : 1;

        _b = Math.Sqrt(1 + e2 * Math.Pow(cosPhiC, 4) / (1 - e2));

        _a = ellipsoid.SemiMajorAxis.Value * _b * scaleFactor * Math.Sqrt(1 - e2) / (1 - e2 * sinPhiC * sinPhiC);

        double d = _b * Math.Sqrt(1 - e2) / (cosPhiC * Math.Sqrt(1 - e2 * sinPhiC * sinPhiC));

        // D < 1 only by rounding (at the equator); the root is then 0
        double rootD = Math.Sqrt(Math.Max(0, d * d - 1));

        double f = d + rootD * signPhiC;

        _h = f * Math.Pow(AuxiliaryLatitudes.T(phiC, e), _b);

        double g = (f - 1 / f) / 2;

        double gamma0 = Math.Asin(Math.Sin(alphaC) / d);

        _sinGamma0 = Math.Sin(gamma0);

        _cosGamma0 = Math.Cos(gamma0);

        double gTanGamma0 = g * Math.Tan(gamma0);

        // With an east-west initial line (αc = ±90°, Switzerland) G tan γ₀ is exactly ±1, but rounding leaves
        // 1 − 1e-16, which asin turns into 1.5e-8 rad, 4 cm at the centre: take the exact value there.
        double asinGTanGamma0 = Math.Abs(Math.Cos(alphaC)) < 1e-12 ? Math.Sign(gTanGamma0) * Math.PI / 2 : Math.Asin(Math.Max(-1, Math.Min(1, gTanGamma0)));

        _lambda0 = longitudeOfCentre * DegreeToRadian - asinGTanGamma0 / _b;

        if (variant == HotineObliqueMercatorVariant.B)
        {
            // GN 7-2: the general formula is 0/0 when the initial line runs east-west at the centre
            double uC = Math.Abs(Math.Cos(alphaC)) < 1e-12
                ? _a * (longitudeOfCentre * DegreeToRadian - _lambda0)
                : _a / _b * Math.Atan(rootD / Math.Cos(alphaC)) * signPhiC;

            _uCentre = Math.Abs(uC) * signPhiC;
        }

        double gammaC = RectifiedGridAngle * DegreeToRadian;

        _sinGammaC = Math.Sin(gammaC);

        _cosGammaC = Math.Cos(gammaC);
    }

    public override TPoint FromGeodetic<TPoint>(TPoint point)
    {
        double t = AuxiliaryLatitudes.T(point.Y * DegreeToRadian, _ellipsoid.FirstEccentricity);

        double q = _h / Math.Pow(t, _b);

        double s = (q - 1 / q) / 2;

        double tt = (q + 1 / q) / 2;

        double bLambda = _b * NormalizeRadian(point.X * DegreeToRadian - _lambda0);

        double v = Math.Sin(bLambda);

        double uu = (-v * _cosGamma0 + s * _sinGamma0) / tt;

        double vGrid = _a * Math.Log((1 - uu) / (1 + uu)) / (2 * _b);

        double uGrid = _a * Math.Atan2(s * _cosGamma0 + v * _sinGamma0, Math.Cos(bLambda)) / _b - _uCentre;

        return new TPoint()
        {
            X = vGrid * _cosGammaC + uGrid * _sinGammaC + _falseEasting,
            Y = uGrid * _cosGammaC - vGrid * _sinGammaC + _falseNorthing
        };
    }

    public override TPoint ToGeodetic<TPoint>(TPoint point)
    {
        double x = point.X - _falseEasting;

        double y = point.Y - _falseNorthing;

        double vGrid = x * _cosGammaC - y * _sinGammaC;

        double uGrid = y * _cosGammaC + x * _sinGammaC + _uCentre;

        double q = Math.Exp(-_b * vGrid / _a);

        double s = (q - 1 / q) / 2;

        double tt = (q + 1 / q) / 2;

        double v = Math.Sin(_b * uGrid / _a);

        double uu = (v * _cosGamma0 + s * _sinGamma0) / tt;

        double t = Math.Pow(_h / Math.Sqrt((1 + uu) / (1 - uu)), 1 / _b);

        double lambda = _lambda0 - Math.Atan2(s * _cosGamma0 - v * _sinGamma0, Math.Cos(_b * uGrid / _a)) / _b;

        return new TPoint()
        {
            X = MapProjects.NormalizeLongitude(lambda * RadianToDegree),
            Y = AuxiliaryLatitudes.LatitudeFromT(t, _ellipsoid.FirstEccentricity) * RadianToDegree
        };
    }

    private static double NormalizeRadian(double angle) => MapProjects.NormalizeLongitude(angle * RadianToDegree) * DegreeToRadian;

    protected override int GetSrid() => _srid;
}
