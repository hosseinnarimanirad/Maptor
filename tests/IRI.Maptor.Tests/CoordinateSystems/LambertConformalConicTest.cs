using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// <see cref="LambertConformalConic1P"/> against its EPSG example, and both Lambert classes in the
/// southern hemisphere, where the cone constant n is negative.
/// </summary>
public class LambertConformalConicTest
{
    /// <summary>
    /// Jamaica National Grid (JAD69, Clarke 1866). Example from IOGP Guidance Note 7-2, method 9801.
    /// </summary>
    private static LambertConformalConic1P JamaicaNationalGrid() => new(
        Ellipsoids.Clarke1866,
        centralMeridian: -77.0,
        latitudeOfOrigin: 18.0,
        falseEasting: 250_000.0,
        falseNorthing: 150_000.0,
        scaleFactor: 1.0);

    private const double JamaicaLongitude = -(76.0 + 56.0 / 60.0 + 37.26 / 3600.0);

    private const double JamaicaLatitude = 17.0 + 55.0 / 60.0 + 55.80 / 3600.0;

    [Fact]
    public void OneParallel_FromGeodetic_MatchesTheEpsgExample()
    {
        var projected = JamaicaNationalGrid().FromGeodetic(new Point(JamaicaLongitude, JamaicaLatitude));

        Assert.Equal(255_966.58, projected.X, 2);
        Assert.Equal(142_493.51, projected.Y, 2);
    }

    [Fact]
    public void OneParallel_ToGeodetic_MatchesTheEpsgExample()
    {
        var geodetic = JamaicaNationalGrid().ToGeodetic(new Point(255_966.58, 142_493.51));

        Assert.Equal(JamaicaLongitude, geodetic.X, 6);
        Assert.Equal(JamaicaLatitude, geodetic.Y, 6);
    }

    [Theory]
    [InlineData(135.0, -27.0)]
    [InlineData(145.5, -20.0)]
    [InlineData(122.0, -38.5)]
    public void TwoParallels_SouthernHemisphere_RoundTrip(double longitude, double latitude)
    {
        var lcc = new LambertConformalConic2P(
            Ellipsoids.GRS80,
            standardParallel1: -18.0,
            standardParallel2: -36.0,
            centralMeridian: 134.0,
            latitudeOfOrigin: 0.0,
            falseEasting: 0.0,
            falseNorthing: 0.0);

        var back = lcc.ToGeodetic(lcc.FromGeodetic(new Point(longitude, latitude)));

        Assert.Equal(longitude, back.X, 8);
        Assert.Equal(latitude, back.Y, 8);
    }

    [Theory]
    [InlineData(-65.0, -38.0)]
    [InlineData(-72.5, -45.0)]
    public void OneParallel_SouthernHemisphere_RoundTrip(double longitude, double latitude)
    {
        var lcc = new LambertConformalConic1P(
            Ellipsoids.WGS84,
            centralMeridian: -66.0,
            latitudeOfOrigin: -40.0,
            falseEasting: 1_000_000.0,
            falseNorthing: 2_000_000.0,
            scaleFactor: 1.0);

        var back = lcc.ToGeodetic(lcc.FromGeodetic(new Point(longitude, latitude)));

        Assert.Equal(longitude, back.X, 8);
        Assert.Equal(latitude, back.Y, 8);
    }

    [Theory]
    [InlineData(135.0, -27.0)]
    [InlineData(48.0, 33.0)]
    public void TwoParallels_Iterative_RoundTrip(double longitude, double latitude)
    {
        var parallels = latitude < 0 ? (-18.0, -36.0) : (29.0, 36.0);

        var lcc = new LambertConformalConic2P(Ellipsoids.WGS84, parallels.Item1, parallels.Item2, longitude - 3, latitude - 2);

        var back = lcc.LCCToGeodeticIterative(lcc.FromGeodetic(new Point(longitude, latitude)));

        Assert.Equal(longitude, back.X, 8);
        Assert.Equal(latitude, back.Y, 8);
    }
}
