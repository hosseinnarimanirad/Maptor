using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// A line moved sideways and a polygon grown or shrunk, with sharp corners (<see cref="ShapeOffset"/>). Made-up
/// shapes on a flat plane.
/// </summary>
public class ShapeOffsetTest
{
    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static Geometry<Point> Polygon(params double[][] rings)
        => Geometry<Point>.Create(rings.Select(r => Geometry<Point>.CreatePolygonRing(Points(r), 3857)).ToList(), GeometryType.Polygon, 3857);

    private static void AssertPoints(IReadOnlyList<Point> actual, params double[] xy)
    {
        var expected = Points(xy);

        Assert.True(
            actual.Count == expected.Count && actual.Zip(expected, (a, e) => Math.Abs(a.X - e.X) < 1e-9 && Math.Abs(a.Y - e.Y) < 1e-9).All(same => same),
            "was: " + string.Join(" ", actual.Select(p => $"({p.X},{p.Y})")));
    }

    private static double Area(IReadOnlyList<Point> ring)
        => Enumerable.Range(0, ring.Count).Sum(i => ring[i].X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * ring[i].Y) / 2;

    // ---- lines ----

    [Fact]
    public void ALine_GoesLeftForAPositiveDistance_AndRightForANegativeOne()
    {
        var line = Points(0, 0, 10, 0);

        AssertPoints(ShapeOffset.Line(line, 2).Single(), 0, 2, 10, 2);
        AssertPoints(ShapeOffset.Line(line, -2).Single(), 0, -2, 10, -2);
    }

    [Fact]
    public void ACorner_StaysSharp_OnBothSides()
    {
        // right, then up: a left turn
        var line = Points(0, 0, 10, 0, 10, 10);

        // the inner side
        AssertPoints(ShapeOffset.Line(line, 2).Single(), 0, 2, 8, 2, 8, 10);

        // the outer side: the corner where the two moved sides meet, not an arc
        AssertPoints(ShapeOffset.Line(line, -2).Single(), 0, -2, 12, -2, 12, 10);
    }

    [Fact]
    public void ALine_GivesNothing_ForNoDistance_OrFewerThanTwoPoints()
    {
        Assert.Empty(ShapeOffset.Line(Points(0, 0, 10, 0), 0));
        Assert.Empty(ShapeOffset.Line(Points(0, 0), 2));
        Assert.Empty(ShapeOffset.Line(Points(0, 0, 10, 0), double.NaN));
    }

    // ---- polygons ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASquare_GrowsAndShrinks_WhicheverWayItsRingRuns(bool counterclockwise)
    {
        var ring = counterclockwise ? new double[] { 0, 0, 10, 0, 10, 10, 0, 10 } : new double[] { 0, 0, 0, 10, 10, 10, 10, 0 };

        var grown = ShapeOffset.Polygon(Polygon(ring), 2)!.Geometries[0].Points;
        var shrunk = ShapeOffset.Polygon(Polygon(ring), -2)!.Geometries[0].Points;

        Assert.Equal(4, grown.Count);
        Assert.Equal(196, Math.Abs(Area(grown)), 9);
        Assert.Equal(36, Math.Abs(Area(shrunk)), 9);

        // the ring runs the way it did
        Assert.Equal(counterclockwise, Area(grown) > 0);
        Assert.Equal(counterclockwise, Area(shrunk) > 0);

        // the first corner moved diagonally
        AssertPoints(new[] { grown[0] }, -2, -2);
        AssertPoints(new[] { shrunk[0] }, 2, 2);
    }

    [Fact]
    public void ASquare_ShrunkPastItsMiddle_GivesNothing()
    {
        var square = Polygon(new double[] { 0, 0, 10, 0, 10, 10, 0, 10 });

        Assert.Null(ShapeOffset.Polygon(square, -5));
        Assert.Null(ShapeOffset.Polygon(square, -6));
        Assert.Null(ShapeOffset.Polygon(square, 0));
    }

    [Fact]
    public void AHole_GoesTheOtherWay_AndOneThatClosesUpIsLeftOut()
    {
        // a 20 × 20 square with a 4 × 4 hole in its middle (clockwise)
        var polygon = Polygon(new double[] { 0, 0, 20, 0, 20, 20, 0, 20 }, new double[] { 8, 8, 8, 12, 12, 12, 12, 8 });

        var grown = ShapeOffset.Polygon(polygon, 1)!;

        Assert.Equal(2, grown.Geometries.Count);
        Assert.Equal(22 * 22, Math.Abs(Area(grown.Geometries[0].Points)), 9);
        Assert.Equal(2 * 2, Math.Abs(Area(grown.Geometries[1].Points)), 9);

        var shrunk = ShapeOffset.Polygon(polygon, -2)!;

        Assert.Equal(16 * 16, Math.Abs(Area(shrunk.Geometries[0].Points)), 9);
        Assert.Equal(8 * 8, Math.Abs(Area(shrunk.Geometries[1].Points)), 9);

        // grown by 3 the hole (2 wide each way from its middle) has closed up
        Assert.Single(ShapeOffset.Polygon(polygon, 3)!.Geometries);

        // shrunk by 5 the hole would be wider than the outline
        Assert.Null(ShapeOffset.Polygon(polygon, -5));
    }

    [Fact]
    public void AnLShape_KeepsItsInnerCornerSharp()
    {
        // an L: 20 wide and high, its arms 10 thick; the inner corner is at (10, 10)
        var polygon = Polygon(new double[] { 0, 0, 20, 0, 20, 10, 10, 10, 10, 20, 0, 20 });

        var grown = ShapeOffset.Polygon(polygon, 2)!.Geometries[0].Points;

        AssertPoints(grown, -2, -2, 22, -2, 22, 12, 12, 12, 12, 22, -2, 22);

        var shrunk = ShapeOffset.Polygon(polygon, -2)!.Geometries[0].Points;

        AssertPoints(shrunk, 2, 2, 18, 2, 18, 8, 8, 8, 8, 18, 2, 18);

        // 5 is half the arms' thickness: they have no room left
        Assert.Null(ShapeOffset.Polygon(polygon, -5));
    }

    [Fact]
    public void AVerySharpCorner_IsCutOff_WhenThePolygonGrows()
    {
        // a thin triangle: its tip at (100, 0) is about 11° wide
        var polygon = Polygon(new double[] { 0, -10, 100, 0, 0, 10 });

        var grown = ShapeOffset.Polygon(polygon, 1)!.Geometries[0].Points;

        // two points at the tip instead of one far away
        Assert.Equal(4, grown.Count);
        Assert.True(grown.Max(p => p.X) < 100 + 4, $"the tip went to {grown.Max(p => p.X)}");
    }

    [Fact]
    public void NotAPolygon_GivesNothing()
    {
        var line = Geometry<Point>.Create(Points(0, 0, 10, 0), GeometryType.LineString, 3857);

        Assert.Null(ShapeOffset.Polygon(line, 2));
    }
}
