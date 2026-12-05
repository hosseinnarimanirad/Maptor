using System;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

/// <summary>
/// The ellipsoidal transverse Mercator by Krüger's series in the third flattening n, to order n⁶, as
/// given by C. F. F. Karney, "Transverse Mercator with an accuracy of a few nanometers", J. Geodesy 85
/// (2011) 475–485, eqs. 7–11 and 35–36. Accurate to a few nanometres within about 3 900 km of the
/// central meridian, so it serves UTM and every transverse Mercator grid.
/// </summary>
/// <remarks>
/// <para>Its one job is the bare projection: central meridian 0, scale 1, no false origin, northing from
/// the equator. Scale factor, false easting/northing and latitude of origin are applied by the
/// callers (<see cref="TransverseMercator"/>, <see cref="MapProjects"/>' UTM functions).</para>
/// <para>Longitudes, latitudes and their differences are in degrees; x and y in the ellipsoid's units.</para>
/// </remarks>
internal static class KrugerSeries
{
    private const double DegreeToRadian = Math.PI / 180.0;

    private const double RadianToDegree = 180.0 / Math.PI;

    /// <summary>x (easting), y (northing) of a point <paramref name="longitudeDifference"/> degrees east of the central meridian.</summary>
    public static (double X, double Y) Forward(double longitudeDifference, double latitude, double semiMajorAxis, double semiMinorAxis)
    {
        var c = Coefficients.For(semiMajorAxis, semiMinorAxis);

        double lambda = longitudeDifference * DegreeToRadian;

        double tau = Math.Tan(latitude * DegreeToRadian);

        double tauPrime = ConformalTau(tau, c.E);

        double cosLambda = Math.Cos(lambda);

        // eq. 10, written with tau' as eqs. 9-10 of Karney's GeographicLib so the poles stay finite
        double xiPrime = Math.Atan2(tauPrime, cosLambda);

        double etaPrime = Asinh(Math.Sin(lambda) / Hypot(tauPrime, cosLambda));

        double xi = xiPrime, eta = etaPrime;

        for (int j = 1; j <= 6; j++)
        {
            xi += c.Alpha[j] * Math.Sin(2 * j * xiPrime) * Math.Cosh(2 * j * etaPrime);
            eta += c.Alpha[j] * Math.Cos(2 * j * xiPrime) * Math.Sinh(2 * j * etaPrime);
        }

        return (c.A * eta, c.A * xi);
    }

    /// <summary>Longitude difference from the central meridian and latitude, in degrees, of the point at (x, y).</summary>
    public static (double LongitudeDifference, double Latitude) Inverse(double x, double y, double semiMajorAxis, double semiMinorAxis)
    {
        var c = Coefficients.For(semiMajorAxis, semiMinorAxis);

        double xi = y / c.A;

        double eta = x / c.A;

        double xiPrime = xi, etaPrime = eta;

        for (int j = 1; j <= 6; j++)
        {
            xiPrime -= c.Beta[j] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
            etaPrime -= c.Beta[j] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
        }

        double sinhEtaPrime = Math.Sinh(etaPrime);

        double cosXiPrime = Math.Cos(xiPrime);

        double tauPrime = Math.Sin(xiPrime) / Hypot(sinhEtaPrime, cosXiPrime);

        double lambda = Math.Atan2(sinhEtaPrime, cosXiPrime);

        double tau = GeodeticTau(tauPrime, c.E);

        return (lambda * RadianToDegree, Math.Atan(tau) * RadianToDegree);
    }

    /// <summary>tan of the conformal latitude from tan of the geodetic latitude (Karney eq. 7-9).</summary>
    private static double ConformalTau(double tau, double e)
    {
        double sigma = Math.Sinh(e * Atanh(e * tau / Hypot(1, tau)));

        return tau * Hypot(1, sigma) - sigma * Hypot(1, tau);
    }

    /// <summary>tan of the geodetic latitude from tan of the conformal latitude, by Newton's method (Karney eq. 19-21).</summary>
    private static double GeodeticTau(double tauPrime, double e)
    {
        double e2 = e * e;

        double oneMinusE2 = 1 - e2;

        double tau = tauPrime;

        for (int i = 0; i < 10; i++)
        {
            double tauPrimeOfTau = ConformalTau(tau, e);

            double delta = (tauPrime - tauPrimeOfTau) / Hypot(1, tauPrimeOfTau)
                * (1 + oneMinusE2 * tau * tau) / (oneMinusE2 * Hypot(1, tau));

            tau += delta;

            if (Math.Abs(delta) <= 1e-14 * Math.Max(1, Math.Abs(tau)))
                break;
        }

        return tau;
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

    private static double Asinh(double x) => Math.Log(x + Math.Sqrt(x * x + 1));

    private static double Atanh(double x) => 0.5 * Math.Log((1 + x) / (1 - x));

    /// <summary>The per-ellipsoid constants: rectifying radius A, first eccentricity e, and the α/β series.</summary>
    private sealed class Coefficients
    {
        public double A { get; }

        public double E { get; }

        /// <summary>α₁..α₆ at indexes 1..6 (forward series, Karney eq. 35).</summary>
        public double[] Alpha { get; } = new double[7];

        /// <summary>β₁..β₆ at indexes 1..6 (inverse series, Karney eq. 36).</summary>
        public double[] Beta { get; } = new double[7];

        // The same few ellipsoids are used over and over: keep the last one.
        private static Coefficients? _last;

        private readonly double _a, _b;

        private Coefficients(double a, double b)
        {
            _a = a;
            _b = b;

            double n = (a - b) / (a + b);
            double n2 = n * n, n3 = n2 * n, n4 = n3 * n, n5 = n4 * n, n6 = n5 * n;

            E = Math.Sqrt(4 * n) / (1 + n);

            A = a / (1 + n) * (1 + n2 / 4 + n4 / 64 + n6 / 256);

            Alpha[1] = n / 2 - 2 * n2 / 3 + 5 * n3 / 16 + 41 * n4 / 180 - 127 * n5 / 288 + 7891 * n6 / 37800;
            Alpha[2] = 13 * n2 / 48 - 3 * n3 / 5 + 557 * n4 / 1440 + 281 * n5 / 630 - 1983433 * n6 / 1935360;
            Alpha[3] = 61 * n3 / 240 - 103 * n4 / 140 + 15061 * n5 / 26880 + 167603 * n6 / 181440;
            Alpha[4] = 49561 * n4 / 161280 - 179 * n5 / 168 + 6601661 * n6 / 7257600;
            Alpha[5] = 34729 * n5 / 80640 - 3418889 * n6 / 1995840;
            Alpha[6] = 212378941 * n6 / 319334400;

            Beta[1] = n / 2 - 2 * n2 / 3 + 37 * n3 / 96 - n4 / 360 - 81 * n5 / 512 + 96199 * n6 / 604800;
            Beta[2] = n2 / 48 + n3 / 15 - 437 * n4 / 1440 + 46 * n5 / 105 - 1118711 * n6 / 3870720;
            Beta[3] = 17 * n3 / 480 - 37 * n4 / 840 - 209 * n5 / 4480 + 5569 * n6 / 90720;
            Beta[4] = 4397 * n4 / 161280 - 11 * n5 / 504 - 830251 * n6 / 7257600;
            Beta[5] = 4583 * n5 / 161280 - 108847 * n6 / 3991680;
            Beta[6] = 20648693 * n6 / 638668800;
        }

        public static Coefficients For(double a, double b)
        {
            var last = _last;

            if (last is not null && last._a == a && last._b == b)
                return last;

            last = new Coefficients(a, b);

            _last = last;

            return last;
        }
    }
}
