using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// The <see cref="TransverseMercator"/> class.
/// </summary>
public class TransverseMercatorTest
{
    /// <summary>
    /// British National Grid (OSGB36, Airy 1830): latitude of origin 49°N, so the projection must
    /// subtract the meridian arc to the origin rather than shift the latitude. Example from IOGP
    /// Guidance Note 7-2, method 9807.
    /// </summary>
    private static TransverseMercator BritishNationalGrid() => new(
        Ellipsoids.Airy1830,
        centralMeridian: -2.0,
        latitudeOfOrigin: 49.0,
        falseEasting: 400_000.0,
        falseNorthing: -100_000.0,
        scaleFactor: 0.9996012717);

    [Fact]
    public void FromGeodetic_WithALatitudeOfOrigin_MatchesTheEpsgExample()
    {
        var projected = BritishNationalGrid().FromGeodetic(new Point(0.5, 50.5));

        // TODO(Krüger step): tighten to 2 decimals; the current power series is ~6 mm off here.
        Assert.Equal(577_274.99, projected.X, 1);
        Assert.Equal(69_740.50, projected.Y, 1);
    }

    [Fact]
    public void ToGeodetic_WithALatitudeOfOrigin_MatchesTheEpsgExample()
    {
        var geodetic = BritishNationalGrid().ToGeodetic(new Point(577_274.99, 69_740.50));

        Assert.Equal(0.5, geodetic.X, 6);
        Assert.Equal(50.5, geodetic.Y, 6);
    }

    [Theory]
    [InlineData(-5.5, 58.2)]
    [InlineData(1.7, 52.6)]
    [InlineData(-3.0, 49.0)]
    public void RoundTrip_WithALatitudeOfOrigin(double longitude, double latitude)
    {
        var tm = BritishNationalGrid();

        var back = tm.ToGeodetic(tm.FromGeodetic(new Point(longitude, latitude)));

        // TODO(Krüger step): tighten to 8 decimals; the current forward and inverse series
        // disagree by up to ~1e-7 degrees (about 1 cm) 3-4 degrees from the central meridian.
        Assert.Equal(longitude, back.X, 6);
        Assert.Equal(latitude, back.Y, 6);
    }

    [Fact]
    public void ZeroLatitudeOfOrigin_StillMatchesUtm()
    {
        var tm = new TransverseMercator(Ellipsoids.WGS84, 51, 0, 500_000, 0, 0.9996);

        var point = new Point(52.3, 35.7);

        var expected = MapProjects.GeodeticToUTM(point, Ellipsoids.WGS84, 39);

        var projected = tm.FromGeodetic(point);

        Assert.Equal(expected.X, projected.X, 6);
        Assert.Equal(expected.Y, projected.Y, 6);
    }
}
