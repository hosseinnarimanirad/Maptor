using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>A geometry moved by a vector and turned round a point (<see cref="ShapeTransform"/>). Made-up shapes on a flat plane.</summary>
public class ShapeTransformTest
{
    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static void AssertPoints(IReadOnlyList<Point> actual, params double[] xy)
    {
        var expected = Points(xy);

        Assert.True(
            actual.Count == expected.Count && actual.Zip(expected, (a, e) => Math.Abs(a.X - e.X) < 1e-9 && Math.Abs(a.Y - e.Y) < 1e-9).All(same => same),
            "was: " + string.Join(" ", actual.Select(p => $"({p.X},{p.Y})")));
    }

    [Fact]
    public void AMove_ShiftsEveryPoint_AndKeepsTheSridAndTheOrder()
    {
        var line = Geometry<Point>.Create(Points(0, 0, 10, 0, 10, 5), GeometryType.LineString, 3857);

        var moved = ShapeTransform.Move(line, 3, -2);

        Assert.Equal(3857, moved.Srid);
        Assert.Equal(GeometryType.LineString, moved.Type);

        AssertPoints(moved.Points, 3, -2, 13, -2, 13, 3);

        // the original is not touched
        AssertPoints(line.Points, 0, 0, 10, 0, 10, 5);
    }

    [Fact]
    public void APositiveTurn_IsClockwise_AsABearingGrows()
    {
        // a point north of the pivot, turned 90°: east of it
        var turned = ShapeTransform.Rotate(new Point(5, 15), new Point(5, 5), 90);

        Assert.Equal(15, turned.X, 9);
        Assert.Equal(5, turned.Y, 9);

        // and -90°: west of it
        turned = ShapeTransform.Rotate(new Point(5, 15), new Point(5, 5), -90);

        Assert.Equal(-5, turned.X, 9);
        Assert.Equal(5, turned.Y, 9);
    }

    [Fact]
    public void APolygonTurned_KeepsItsRingsAndItsArea()
    {
        var polygon = Geometry<Point>.Create(
            new List<Geometry<Point>>
            {
                Geometry<Point>.CreatePolygonRing(Points(0, 0, 10, 0, 10, 10, 0, 10), 3857),
                Geometry<Point>.CreatePolygonRing(Points(4, 4, 4, 6, 6, 6, 6, 4), 3857),
            },
            GeometryType.Polygon, 3857);

        var turned = ShapeTransform.Rotate(polygon, new Point(5, 5), 180);

        Assert.Equal(GeometryType.Polygon, turned.Type);
        Assert.Equal(2, turned.Geometries.Count);

        // half a turn round its own middle: every corner on the opposite one
        AssertPoints(turned.Geometries[0].Points, 10, 10, 0, 10, 0, 0, 10, 0);
        AssertPoints(turned.Geometries[1].Points, 6, 6, 6, 4, 4, 4, 4, 6);

        // 30°: the same area still
        Assert.Equal(polygon.EuclideanArea, ShapeTransform.Rotate(polygon, new Point(-3, 7), 30).EuclideanArea, 6);
    }
}
