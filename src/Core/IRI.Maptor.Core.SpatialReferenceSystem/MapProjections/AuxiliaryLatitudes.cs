using System;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>
/// The latitude functions the conic, azimuthal and stereographic projections are built from, for an
/// ellipsoid of first eccentricity e. Names and equation numbers follow J. P. Snyder, "Map Projections —
/// A Working Manual" (USGS Professional Paper 1395, 1987).
/// </summary>
/// <remarks>
/// Its one job is these quantities and their inverses; it knows nothing of projection parameters.
/// Latitudes are in radians. Every function also works on a sphere (e = 0).
/// </remarks>
internal static class AuxiliaryLatitudes
{
    /// <summary>m = cos φ / √(1 − e² sin² φ) (Snyder 14-15): the parallel's radius over a.</summary>
    public static double M(double latitude, double e)
    {
        double sin = Math.Sin(latitude);

        return Math.Cos(latitude) / Math.Sqrt(1 - e * e * sin * sin);
    }

    /// <summary>
    /// q (Snyder 3-12): the authalic quantity, proportional to the area between the equator and the
    /// parallel. On a sphere q = 2 sin φ.
    /// </summary>
    public static double Q(double latitude, double e)
    {
        double sin = Math.Sin(latitude);

        if (e == 0)
            return 2 * sin;

        double eSin = e * sin;

        return (1 - e * e) * (sin / (1 - eSin * eSin) - Math.Log((1 - eSin) / (1 + eSin)) / (2 * e));
    }

    /// <summary>q at the north pole, the largest value <see cref="Q"/> takes.</summary>
    public static double QAtPole(double e) => Q(Math.PI / 2, e);

    /// <summary>The latitude whose <see cref="Q"/> is <paramref name="q"/>, by Snyder's iteration 3-16.</summary>
    public static double LatitudeFromQ(double q, double e)
    {
        double qPole = QAtPole(e);

        // At (or, by rounding, just past) a pole the iteration divides by cos φ = 0.
        if (Math.Abs(q) >= qPole * (1 - 1e-15))
            return Math.Sign(q) * Math.PI / 2;

        double phi = Math.Asin(q / 2);

        if (e == 0)
            return phi;

        for (int i = 0; i < 25; i++)
        {
            double sin = Math.Sin(phi);

            double eSin = e * sin;

            double oneMinus = 1 - eSin * eSin;

            double delta = oneMinus * oneMinus / (2 * Math.Cos(phi))
                * (q / (1 - e * e) - sin / oneMinus + Math.Log((1 - eSin) / (1 + eSin)) / (2 * e));

            phi += delta;

            if (Math.Abs(delta) < 1e-14)
                break;
        }

        return phi;
    }

    /// <summary>
    /// t = tan(π/4 − φ/2) / ((1 − e sin φ)/(1 + e sin φ))^(e/2) (Snyder 15-9): the conformal quantity
    /// of the Lambert conformal conic and the stereographic projections.
    /// </summary>
    public static double T(double latitude, double e)
    {
        double eSin = e * Math.Sin(latitude);

        return Math.Tan(Math.PI / 4 - latitude / 2) / Math.Pow((1 - eSin) / (1 + eSin), e / 2);
    }

    /// <summary>
    /// The latitude whose <see cref="T"/> is <paramref name="t"/> (t ≥ 0), by Snyder's iteration 7-9:
    /// φ = π/2 − 2 atan(t ((1 − e sin φ)/(1 + e sin φ))^(e/2)), started from the sphere's φ.
    /// </summary>
    public static double LatitudeFromT(double t, double e)
    {
        double phi = Math.PI / 2 - 2 * Math.Atan(t);

        if (e == 0)
            return phi;

        for (int i = 0; i < 30; i++)
        {
            double eSin = e * Math.Sin(phi);

            double next = Math.PI / 2 - 2 * Math.Atan(t * Math.Pow((1 - eSin) / (1 + eSin), e / 2));

            double delta = next - phi;

            phi = next;

            if (Math.Abs(delta) < 1e-15)
                break;
        }

        return phi;
    }
}
