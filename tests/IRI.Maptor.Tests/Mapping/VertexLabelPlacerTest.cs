using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Labeling;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>Numbers beside the vertices of a shape; pixels, Y downwards.</summary>
public class VertexLabelPlacerTest
{
    private const double Width = 40, Height = 30;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Outward_PointsOutOfTheRing_WhicheverWayItTurns(bool isTurnedRound)
    {
        var ring = Points((0, 0), (100, 0), (100, 50), (0, 50));

        if (isTurnedRound)
            ring.Reverse();

        foreach (var (corner, index) in ring.Select((p, i) => (p, i)))
        {
            var outward = VertexLabelPlacer.Outward(ring, index);

            Assert.Equal((Math.Sign(corner.X - 50), Math.Sign(corner.Y - 25)), (Math.Sign(outward.X), Math.Sign(outward.Y)));
            Assert.Equal(1, Math.Sqrt(outward.X * outward.X + outward.Y * outward.Y), 9);
        }
    }

    /// <summary>In a notch the way out is into the notch.</summary>
    [Fact]
    public void Outward_AtANotch_PointsIntoIt()
    {
        var outward = VertexLabelPlacer.Outward(Points((0, 0), (50, 40), (100, 0), (100, 100), (0, 100)), 1);

        Assert.Equal((0, -1), (Math.Round(outward.X, 9), Math.Round(outward.Y, 9)));
    }

    /// <summary>The two edges of a strip narrower than a number: each edge's numbers on its own side, none on another.</summary>
    [Fact]
    public void ANarrowStrip_HasItsNumbersOnBothSides()
    {
        var left = new[] { (300d, 100d), (296, 200), (290, 320), (284, 440) };
        var ring = Points(left.Concat(left.Reverse().Select(p => (p.Item1 + 16, p.Item2 - 4))).ToArray());

        var placer = new VertexLabelPlacer(600, 600);

        foreach (var point in ring)
            placer.KeepVertex(point, 14);

        for (var i = 0; i < ring.Count; i++)
            placer.AvoidLine(ring[i], ring[(i + 1) % ring.Count], 4);

        var places = ring.Select((p, i) => placer.Place(p, VertexLabelPlacer.Outward(ring, i), Width, Height, 10)).ToList();

        for (var i = 0; i < ring.Count; i++)
        {
            Assert.Equal(i < left.Length ? -1 : 1, Math.Sign(places[i].X - ring[i].X));

            for (var j = 0; j < i; j++)
                Assert.True(Math.Abs(places[i].X - places[j].X) >= Width || Math.Abs(places[i].Y - places[j].Y) >= Height, $"{i + 1} lies on {j + 1}");
        }
    }

    [Fact]
    public void ATakenPlace_IsLeftForTheNextOne()
    {
        var placer = new VertexLabelPlacer(400, 400);
        var (vertex, right) = (new Point(200, 200), new Point(1, 0));

        var first = placer.Place(vertex, right, Width, Height, 10);
        var second = placer.Place(vertex, right, Width, Height, 10);

        Assert.Equal((230, 200), (first.X, first.Y));
        Assert.True(Math.Abs(second.X - first.X) >= Width || Math.Abs(second.Y - first.Y) >= Height);
    }

    /// <summary>Straight on, the number would lie between the two vertices.</summary>
    [Fact]
    public void ANumber_IsNearestToItsOwnVertex()
    {
        var placer = new VertexLabelPlacer(400, 400);
        var (own, other) = (new Point(200, 200), new Point(265, 200));

        placer.KeepVertex(own, 10);
        placer.KeepVertex(other, 10);

        var place = placer.Place(own, new Point(1, 0), 30, 30, 10);

        Assert.True(Distance(place, other) >= 1.25 * Distance(place, own));
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>A line gives way when nothing else is free; a label is never left out, nor outside the picture.</summary>
    [Fact]
    public void WithoutRoom_ItIsStillPlacedInThePicture()
    {
        var placer = new VertexLabelPlacer(100, 100);
        placer.AvoidLine(new Point(0, 50), new Point(100, 50), 200);

        Assert.Equal(80, placer.Place(new Point(50, 50), new Point(1, 0), Width, Height, 10).X);

        placer.Keep(new BoundingBox(0, 0, 100, 100));
        var place = placer.Place(new Point(99, 99), new Point(1, 1), Width, Height, 10);

        Assert.Equal((80, 85), (place.X, place.Y));
    }

    [Fact]
    public void ASlantedText_KeepsItsWholeLength()
    {
        var placer = new VertexLabelPlacer(400, 400);
        placer.KeepBand(new Point(50, 50), new Point(350, 350), 30);

        Assert.False(placer.IsBandFree(new Point(100, 300), new Point(300, 100), 30));
        Assert.True(placer.IsBandFree(new Point(50, 250), new Point(150, 350), 30));
    }

    private static List<Point> Points(params (double X, double Y)[] places) => places.Select(p => new Point(p.X, p.Y)).ToList();
}
