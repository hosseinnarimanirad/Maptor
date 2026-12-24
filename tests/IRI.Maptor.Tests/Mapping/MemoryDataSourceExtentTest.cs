using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The extent of an editable source after a geometry is changed: always that of its features, whether the source
/// took the short way (the feature lay inside the extent) or worked it out again. Made-up points.
/// </summary>
public class MemoryDataSourceExtentTest
{
    private static Feature<Point> PointFeature(double x, double y) => Geometry<Point>.Create(x, y, SridHelper.WebMercator).AsFeature();

    private static Geometry<Point> At(double x, double y) => Geometry<Point>.Create(x, y, SridHelper.WebMercator);

    // corners at (0, 0) and (100, 100), one feature inside at (50, 50)
    private static (MemoryDataSource Source, Feature<Point> Corner, Feature<Point> Inside) Make()
    {
        var corner = PointFeature(100, 100);
        var inside = PointFeature(50, 50);

        return (new MemoryDataSource(new List<Feature<Point>> { PointFeature(0, 0), corner, inside }), corner, inside);
    }

    private static void AssertExtentIsThatOfTheFeatures(MemoryDataSource source)
    {
        var expected = source.GetAsFeatureSetAsync((Geometry<Point>?)null).GetAwaiter().GetResult().Extent;

        Assert.Equal(expected, source.WebMercatorExtent);
    }

    [Fact]
    public void AFeatureInside_MovedInside_LeavesTheExtent_MovedOut_GrowsIt()
    {
        var (source, _, inside) = Make();

        Assert.True(source.UpdateGeometry(inside, At(60, 20)));

        Assert.Equal(new BoundingBox(0, 0, 100, 100), source.WebMercatorExtent);

        Assert.True(source.UpdateGeometry(inside, At(150, -30)));

        Assert.Equal(new BoundingBox(0, -30, 150, 100), source.WebMercatorExtent);
        AssertExtentIsThatOfTheFeatures(source);

        // it holds two sides now: moved back in, the extent shrinks again
        Assert.True(source.UpdateGeometry(inside, At(50, 50)));

        Assert.Equal(new BoundingBox(0, 0, 100, 100), source.WebMercatorExtent);
    }

    [Fact]
    public void AFeatureThatHoldsASide_MovedInwards_ShrinksTheExtent()
    {
        var (source, corner, _) = Make();

        Assert.True(source.UpdateGeometry(corner, At(70, 80)));

        Assert.Equal(new BoundingBox(0, 0, 70, 80), source.WebMercatorExtent);
        AssertExtentIsThatOfTheFeatures(source);
    }

    [Fact]
    public void AnUpdateThatIsRefused_LeavesTheExtent()
    {
        var (source, _, inside) = Make();

        // the same geometry is no change, and a feature of another source is not this one's
        Assert.False(source.UpdateGeometry(inside, At(50, 50)));
        Assert.False(source.UpdateGeometry(PointFeature(500, 500), At(900, 900)));

        Assert.Equal(new BoundingBox(0, 0, 100, 100), source.WebMercatorExtent);
    }
}
