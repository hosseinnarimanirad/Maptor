using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// A polygon cut with a line (<see cref="PolygonCut"/>), and a line or a polygon given a new stretch
/// (<see cref="LineReshape"/>, <see cref="PolygonReshape"/>). Made-up shapes on a flat plane.
/// </summary>
public class PolygonCutReshapeTest
{
    private const double Tolerance = 1e-6;

    private static List<Point> Points(params double[] xy)
    {
        var result = new List<Point>();

        for (int i = 0; i + 1 < xy.Length; i += 2)
            result.Add(new Point(xy[i], xy[i + 1]));

        return result;
    }

    private static Geometry<Point> Ring(params double[] xy) => Geometry<Point>.CreatePolygonRing(Points(xy), 0);

    private static Geometry<Point> Polygon(params Geometry<Point>[] rings) => Geometry<Point>.Create(rings.ToList(), GeometryType.Polygon, 0);

    private static Geometry<Point> Square(double x0, double y0, double size) => Polygon(Ring(x0, y0, x0 + size, y0, x0 + size, y0 + size, x0, y0 + size));

    private static double SignedArea(IReadOnlyList<Point> ring)
    {
        var sum = 0.0;

        for (int i = 0; i < ring.Count; i++)
            sum += ring[i].X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * ring[i].Y;

        return sum / 2;
    }

    /// <summary>The area of a polygon: its outer ring less its holes.</summary>
    private static double Area(Geometry<Point> polygon)
        => Math.Abs(SignedArea(polygon.Geometries![0].Points)) - polygon.Geometries.Skip(1).Sum(h => Math.Abs(SignedArea(h.Points)));

    private static void AssertPoints(IReadOnlyList<Point> actual, params double[] xy)
    {
        Assert.Equal(xy.Length / 2, actual.Count);

        for (int i = 0; i < actual.Count; i++)
        {
            Assert.Equal(xy[2 * i], actual[i].X, 9);
            Assert.Equal(xy[2 * i + 1], actual[i].Y, 9);
        }
    }

    // ---------------------------------------------------------------- cut

    [Fact]
    public void ALineAcrossASquare_CutsItInTwo_TheBiggerFirst_TheOldCornersExact()
    {
        var pieces = PolygonCut.Cut(Square(0, 0, 100), Points(40, -10, 40, 110), Tolerance)!;

        Assert.Equal(2, pieces.Count);
        Assert.Equal(6000, Area(pieces[0]), 6);
        Assert.Equal(4000, Area(pieces[1]), 6);

        // every piece is a polygon, outer ring counterclockwise and not closed
        Assert.All(pieces, p => Assert.Equal(GeometryType.Polygon, p.Type));
        Assert.All(pieces, p => Assert.True(SignedArea(p.Geometries![0].Points) > 0));
        Assert.All(pieces, p => Assert.False(p.Geometries![0].Points[0].X == p.Geometries[0].Points[^1].X && p.Geometries[0].Points[0].Y == p.Geometries[0].Points[^1].Y));

        Assert.Contains(pieces[0].Geometries![0].Points, p => p.X == 100 && p.Y == 100);
    }

    [Fact]
    public void ALineFromEdgeToEdge_AsSnapped_CutsToo()
    {
        var pieces = PolygonCut.Cut(Square(0, 0, 100), Points(40, 0, 45, 50, 40, 100), Tolerance)!;

        Assert.Equal(2, pieces.Count);
        Assert.Equal(10000, pieces.Sum(Area), 6);
    }

    [Theory]
    [InlineData(0, 100, 100, 0, 5000)]       // corner to corner
    [InlineData(0, 100, 99.5, 0, 4975)]      // corner to an edge near the next corner
    [InlineData(0, 100, 50, 0, 5000 - 2500)] // corner to the middle of an edge: 2500 and 7500
    public void ALineFromACorner_CutsToo(double x0, double y0, double x1, double y1, double smaller)
    {
        var pieces = PolygonCut.Cut(Square(0, 0, 100), Points(x0, y0, x1, y1), Tolerance);

        Assert.NotNull(pieces);
        Assert.Equal(2, pieces!.Count);
        Assert.Equal(smaller, Math.Min(Area(pieces[0]), Area(pieces[1])), 6);
    }

    [Fact]
    public void ALineThatDoesNotGetAcross_CutsNothing()
    {
        Assert.Null(PolygonCut.Cut(Square(0, 0, 100), Points(40, 0, 40, 60), Tolerance));
        Assert.Null(PolygonCut.Cut(Square(0, 0, 100), Points(20, 20, 60, 60), Tolerance));
        Assert.Null(PolygonCut.Cut(Square(0, 0, 100), Points(200, 0, 200, 100), Tolerance));
    }

    [Fact]
    public void ALineCrossingTwice_MakesThreePieces_AndItsStretchOutsideCutsNothing()
    {
        var pieces = PolygonCut.Cut(Square(0, 0, 100), Points(-10, 30, 110, 30, 110, 70, -10, 70), Tolerance)!;

        Assert.Equal(3, pieces.Count);
        Assert.Equal(new[] { 4000.0, 3000, 3000 }, pieces.Select(p => Math.Round(Area(p), 6)));
    }

    [Fact]
    public void ALineInAndOutThroughOneEdge_CutsOffWhatItGoesRound()
    {
        var pieces = PolygonCut.Cut(Square(0, 0, 100), Points(30, -10, 30, 50, 70, 50, 70, -10), Tolerance)!;

        Assert.Equal(2, pieces.Count);
        Assert.Equal(8000, Area(pieces[0]), 6);
        Assert.Equal(2000, Area(pieces[1]), 6);
    }

    [Fact]
    public void AHoleTheLineRunsThrough_OpensIntoBothPieces_AHoleItMisses_StaysInItsPiece()
    {
        var withHole = Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100), Ring(40, 40, 40, 60, 60, 60, 60, 40));

        var through = PolygonCut.Cut(withHole, Points(50, -10, 50, 110), Tolerance)!;

        Assert.Equal(2, through.Count);
        Assert.All(through, p => Assert.Single(p.Geometries!));
        Assert.All(through, p => Assert.Equal(4800, Area(p), 6));

        var beside = PolygonCut.Cut(withHole, Points(20, -10, 20, 110), Tolerance)!;

        Assert.Equal(2, beside.Count);
        Assert.Equal(2, beside[0].Geometries!.Count);
        Assert.Equal(7600, Area(beside[0]), 6);
        Assert.True(SignedArea(beside[0].Geometries![1].Points) < 0);
        Assert.Equal(2000, Area(beside[1]), 6);
    }

    [Fact]
    public void AMultipolygon_ThePolygonTheLineMissesStaysAPiece()
    {
        var two = Geometry<Point>.Create(new List<Geometry<Point>> { Square(0, 0, 100), Square(300, 0, 50) }, GeometryType.MultiPolygon, 0);

        var pieces = PolygonCut.Cut(two, Points(40, -10, 40, 110), Tolerance)!;

        Assert.Equal(3, pieces.Count);
        Assert.Equal(new[] { 6000.0, 4000, 2500 }, pieces.Select(p => Math.Round(Area(p), 6)));

        Assert.Null(PolygonCut.Cut(two, Points(200, -10, 200, 110), Tolerance));
    }

    // ---------------------------------------------------------------- reshape a line

    [Fact]
    public void ANewWayFromTheLineBackToIt_ReplacesTheStretchBetween()
    {
        var line = Points(0, 0, 50, 0, 100, 0);

        AssertPoints(LineReshape.Reshape(line, Points(20, 0, 30, 20, 70, 20, 80, 0), Tolerance)!, 0, 0, 20, 0, 30, 20, 70, 20, 80, 0, 100, 0);

        // drawn the other way round: the line keeps its direction
        AssertPoints(LineReshape.Reshape(line, Points(80, 0, 70, 20, 30, 20, 20, 0), Tolerance)!, 0, 0, 20, 0, 30, 20, 70, 20, 80, 0, 100, 0);
    }

    [Fact]
    public void ANewWayOnTheLineAtOneEndOnly_ReplacesTheShorterSide()
    {
        var line = Points(0, 0, 100, 0);

        AssertPoints(LineReshape.Reshape(line, Points(70, 0, 80, 30, 90, 40), Tolerance)!, 0, 0, 70, 0, 80, 30, 90, 40);

        // near the start: the start side goes, the line still runs the same way
        AssertPoints(LineReshape.Reshape(line, Points(20, 0, 10, 30), Tolerance)!, 10, 30, 20, 0, 100, 0);

        // ending on the line instead of starting there
        AssertPoints(LineReshape.Reshape(line, Points(90, 40, 80, 30, 70, 0), Tolerance)!, 0, 0, 70, 0, 80, 30, 90, 40);
    }

    [Fact]
    public void ANewWayAwayFromTheLine_ChangesNothing()
    {
        Assert.Null(LineReshape.Reshape(Points(0, 0, 100, 0), Points(20, 10, 80, 10), Tolerance));
        Assert.Null(LineReshape.Reshape(Points(0, 0, 100, 0), Points(20, 0, 20, 0), Tolerance));
    }

    // ---------------------------------------------------------------- reshape a polygon

    [Fact]
    public void ANewWayOutwards_AddsToThePolygon()
    {
        var result = PolygonReshape.Reshape(Square(0, 0, 100), Points(40, 100, 40, 150, 60, 150, 60, 100), Tolerance)!;

        Assert.Equal(11000, Area(result), 6);
        Assert.True(SignedArea(result.Geometries![0].Points) > 0);
    }

    [Fact]
    public void ANewWayInwards_TakesTheCornerOff_TheBiggerSideKept()
    {
        var result = PolygonReshape.Reshape(Square(0, 0, 100), Points(100, 20, 80, 20, 80, 0), Tolerance)!;

        Assert.Equal(9600, Area(result), 6);
    }

    [Fact]
    public void ANewWayNotOnTheRing_OrThatWouldMakeItCrossItself_ChangesNothing()
    {
        Assert.Null(PolygonReshape.Reshape(Square(0, 0, 100), Points(40, 120, 60, 120), Tolerance));

        // from the top edge, out and round, back in across the polygon to the bottom edge: either side crosses
        Assert.Null(PolygonReshape.Reshape(Square(0, 0, 100), Points(50, 100, 50, 150, 150, 150, 150, 50, 50, 50, 50, -50, 50, 0), Tolerance));
    }

    [Fact]
    public void AHole_CanBeReshapedToo_TheOuterRingStays()
    {
        var withHole = Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100), Ring(40, 40, 40, 60, 60, 60, 60, 40));

        var result = PolygonReshape.Reshape(withHole, Points(60, 45, 70, 45, 70, 55, 60, 55), Tolerance)!;

        Assert.Equal(4, result.Geometries![0].Points.Count);
        Assert.Equal(10000 - 400 - 100, Area(result), 6);
        Assert.True(SignedArea(result.Geometries[1].Points) < 0);
    }
}
