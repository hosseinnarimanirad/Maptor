using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// The <see cref="UTM"/> class and the UTM EPSG codes of <see cref="SridHelper"/>.
/// </summary>
public class UtmTest
{
    [Theory]
    [InlineData(1, 32601)]
    [InlineData(5, 32605)]
    [InlineData(9, 32609)]
    [InlineData(10, 32610)]
    [InlineData(39, 32639)]
    [InlineData(60, 32660)]
    public void GetUtmSrid_IsAlwaysFiveDigits(int zone, int expected)
    {
        // was built as text ("326" + zone), which gave 3265 for zone 5
        Assert.Equal(expected, SridHelper.GetUtmSrid(zone));
    }

    [Theory]
    [InlineData(5, 32705)]
    [InlineData(33, 32733)]
    public void GetUtmSouthSrid_Is327xx(int zone, int expected)
    {
        Assert.Equal(expected, SridHelper.GetUtmSouthSrid(zone));
    }

    [Theory]
    [InlineData(15.5, -10.2, 33)]
    [InlineData(-47.9, -15.8, 23)]
    [InlineData(151.2, -33.9, 56)]
    public void SouthernUtmSrid_ProjectsWithTheSouthernFalseNorthing(double longitude, double latitude, int zone)
    {
        var geodetic = new Point(longitude, latitude);

        var srs = SridHelper.AsSrsBase(32700 + zone);

        Assert.NotNull(srs);
        Assert.Equal(32700 + zone, srs!.Srid);

        var expected = MapProjects.GeodeticToUTM(geodetic, Ellipsoids.WGS84, zone, isNorthHemisphere: false);

        var projected = srs.FromGeodetic(geodetic);

        Assert.Equal(expected.X, projected.X, 3);
        Assert.Equal(expected.Y, projected.Y, 3);
        Assert.InRange(projected.Y, 1_000_000, 10_000_000);

        var back = srs.ToGeodetic(projected);

        Assert.Equal(longitude, back.X, 8);
        Assert.Equal(latitude, back.Y, 8);
    }

    [Theory]
    [InlineData(39, true, 32639, 0)]
    [InlineData(39, false, 32739, 10_000_000)]
    [InlineData(7, false, 32707, 10_000_000)]
    public void CreateForZone_KeepsTheHemisphere(int zone, bool isNorthHemisphere, int expectedSrid, double expectedFalseNorthing)
    {
        var utm = UTM.CreateForZone(Ellipsoids.WGS84, zone, isNorthHemisphere);

        Assert.Equal(isNorthHemisphere, utm.IsNorthHemisphere);
        Assert.Equal(expectedSrid, utm.Srid);
        Assert.Equal(expectedFalseNorthing, utm.FalseNorthing);
    }

    [Fact]
    public void CreateForZone_DefaultsToTheNorth()
    {
        var utm = UTM.CreateForZone(39);

        Assert.True(utm.IsNorthHemisphere);
        Assert.Equal(32639, utm.Srid);
        Assert.Equal(0, utm.FalseNorthing);
    }

    [Theory]
    [InlineData(51.4, 35.7)]
    [InlineData(-120.3, 47.1)]
    public void CalculateGridFactor_WithoutHeight_IsTheUtmScaleFactor(double longitude, double latitude)
    {
        // the WGS84 overload used to call itself until the stack overflowed
        var point = new Point(longitude, latitude);

        Assert.Equal(MapProjects.CalculateUTMScaleFactor(point), MapProjects.CalculateGridFactor(point), 12);
    }
}
