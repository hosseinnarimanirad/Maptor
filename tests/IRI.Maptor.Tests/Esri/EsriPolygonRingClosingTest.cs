using System.Linq;

using IRI.Maptor.Core.ShapefileFormat.EsriType;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Common.Enums;

namespace IRI.Maptor.Tests.Esri;

/// <summary>
/// A shapefile polygon ring ends on its first point; the geometry made from it does not repeat that point. Some
/// published files write the closing point twice (the Natural Earth lakes do): such a ring must still become a ring
/// that does not end where it starts, instead of failing.
/// </summary>
public class EsriPolygonRingClosingTest
{
    private static EsriPoint P(double x, double y) => new(x, y, 4326);

    private static double[] Xs(Geometry<IRI.Maptor.Core.Common.Primitives.Point> ring) => ring.Points.Select(p => p.X).ToArray();

    [Fact]
    public void ClosedRing_LosesItsClosingPoint()
    {
        var polygon = new EsriPolygon(new[] { P(0, 0), P(4, 0), P(4, 4), P(0, 4), P(0, 0) }).AsGeometry();

        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(4, polygon.Geometries[0].Points.Count);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void RingWithRepeatedClosingPoint_LosesEveryRepeat(int closingPoints)
    {
        var points = new[] { P(0, 0), P(4, 0), P(4, 4), P(0, 4) }.Concat(Enumerable.Repeat(P(0, 0), closingPoints)).ToArray();

        var polygon = new EsriPolygon(points).AsGeometry();

        var ring = polygon.Geometries[0];

        Assert.Equal(4, ring.Points.Count);
        Assert.Equal(new[] { 0.0, 0.0, 4.0, 4.0 }, Xs(ring).OrderBy(x => x).ToArray());
        Assert.False(ring.Points[0].X == ring.Points[^1].X && ring.Points[0].Y == ring.Points[^1].Y);
    }

    [Fact]
    public void RepeatedClosingPoint_InOneRingOfSeveral_LeavesTheOthersAlone()
    {
        // an outer ring with a doubled closing point, and a hole written normally
        var points = new[]
        {
            P(0, 0), P(10, 0), P(10, 10), P(0, 10), P(0, 0), P(0, 0),
            P(2, 2), P(2, 4), P(4, 4), P(4, 2), P(2, 2),
        };

        var polygon = new EsriPolygon(points, new[] { 0, 6 }).AsGeometry();

        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(2, polygon.Geometries.Count);
        Assert.All(polygon.Geometries, ring => Assert.Equal(4, ring.Points.Count));
    }

    [Fact]
    public void Triangle_KeepsItsThreePoints()
    {
        var polygon = new EsriPolygon(new[] { P(0, 0), P(4, 0), P(4, 4), P(0, 0) }).AsGeometry();

        Assert.Equal(3, polygon.Geometries[0].Points.Count);
    }
}
