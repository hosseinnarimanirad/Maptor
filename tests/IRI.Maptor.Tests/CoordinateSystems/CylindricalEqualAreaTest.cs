using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// The <see cref="CylindricalEqualArea"/> class: it used to ignore its central meridian, standard
/// parallel and false origin.
/// </summary>
public class CylindricalEqualAreaTest
{
    private static CylindricalEqualArea Projection() => new(
        string.Empty,
        Ellipsoids.WGS84,
        srid: 0,
        centralMeridian: 10.0,
        standardParallel: 30.0,
        falseEasting: 1_000.0,
        falseNorthing: 2_000.0);

    [Fact]
    public void Parameters_AreKept()
    {
        var cea = Projection();

        Assert.Equal(10.0, cea.CentralMeridian);
        Assert.Equal(30.0, cea.StandardParallel1);
        Assert.Equal(1_000.0, cea.FalseEasting);
        Assert.Equal(2_000.0, cea.FalseNorthing);
    }

    [Fact]
    public void FromGeodetic_UsesTheParameters()
    {
        var cea = Projection();

        var onCentralMeridian = cea.FromGeodetic(new Point(10.0, 0.0));

        Assert.Equal(1_000.0, onCentralMeridian.X, 6);
        Assert.Equal(2_000.0, onCentralMeridian.Y, 6);

        var expected = MapProjects.GeodeticToCylindricalEqualArea(new Point(25.0, 40.0), Ellipsoids.WGS84, 10.0, 30.0);

        var projected = cea.FromGeodetic(new Point(25.0, 40.0));

        Assert.Equal(expected.X + 1_000.0, projected.X, 6);
        Assert.Equal(expected.Y + 2_000.0, projected.Y, 6);
    }

    [Theory]
    [InlineData(25.0, 40.0)]
    [InlineData(-60.0, -35.0)]
    [InlineData(10.0, 75.0)]
    public void RoundTrip(double longitude, double latitude)
    {
        var cea = Projection();

        var back = cea.ToGeodetic(cea.FromGeodetic(new Point(longitude, latitude)));

        Assert.Equal(longitude, back.X, 8);
        Assert.Equal(latitude, back.Y, 8);
    }

    [Fact]
    public void DefaultConstructor_IsStillTheWorldProjection()
    {
        var expected = MapProjects.GeodeticToCylindricalEqualArea(new Point(25.0, 40.0));

        var projected = new CylindricalEqualArea().FromGeodetic(new Point(25.0, 40.0));

        Assert.Equal(expected.X, projected.X, 6);
        Assert.Equal(expected.Y, projected.Y, 6);
    }
}
