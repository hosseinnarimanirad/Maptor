using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

public class LineTrimExtendTest
{
    private const double Tolerance = 1e-6;

    private static List<Point> Line(params double[] xy)
    {
        var result = new List<Point>();

        for (int i = 0; i + 1 < xy.Length; i += 2)
            result.Add(new Point(xy[i], xy[i + 1]));

        return result;
    }

    private static (Point A, Point B) Edge(double ax, double ay, double bx, double by) => (new Point(ax, ay), new Point(bx, by));

    private static (Point A, Point B)[] Edges(params (Point A, Point B)[] edges) => edges;

    private static void AssertPoints(IReadOnlyList<Point> actual, params double[] xy)
    {
        Assert.Equal(xy.Length / 2, actual.Count);

        for (int i = 0; i < actual.Count; i++)
        {
            Assert.Equal(xy[2 * i], actual[i].X, 9);
            Assert.Equal(xy[2 * i + 1], actual[i].Y, 9);
        }
    }

    #region Extend

    [Fact]
    public void Extend_EndMeetsAnEdgeStraightOn()
    {
        var result = LineTrimExtend.Extend(Line(0, 0, 10, 0), atStart: false, Edges(Edge(30, -5, 30, 5)), 1000, Tolerance);

        Assert.NotNull(result);
        Assert.False(result!.AtStart);
        AssertPoints(new[] { result.From, result.To }, 10, 0, 30, 0);
    }

    [Fact]
    public void Extend_StartGoesTheOtherWay()
    {
        var result = LineTrimExtend.Extend(Line(0, 0, 10, 0), atStart: true, Edges(Edge(-20, -5, -20, 5), Edge(30, -5, 30, 5)), 1000, Tolerance);

        Assert.NotNull(result);
        Assert.True(result!.AtStart);
        AssertPoints(new[] { result.From, result.To }, 0, 0, -20, 0);
    }

    [Fact]
    public void Extend_DirectionIsThatOfTheLastSegment()
    {
        // the line turns: only its last segment (going up) gives the direction
        var result = LineTrimExtend.Extend(Line(0, 0, 10, 0, 10, 10), atStart: false, Edges(Edge(0, 25, 20, 25), Edge(40, -5, 40, 5)), 1000, Tolerance);

        Assert.NotNull(result);
        AssertPoints(new[] { result!.To }, 10, 25);
    }

    [Fact]
    public void Extend_NearestOfSeveralEdgesWins()
    {
        var result = LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(50, -5, 50, 5), Edge(20, -5, 20, 5), Edge(35, -5, 35, 5)), 1000, Tolerance);

        AssertPoints(new[] { result!.To }, 20, 0);
    }

    [Fact]
    public void Extend_SlantedEdge_StopsOnIt()
    {
        var result = LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(20, -10, 40, 10)), 1000, Tolerance);

        AssertPoints(new[] { result!.To }, 30, 0);
    }

    [Fact]
    public void Extend_EdgeBesideTheWay_IsNotMet()
    {
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(30, 1, 30, 5)), 1000, Tolerance));
    }

    [Fact]
    public void Extend_EdgeBehindTheEnd_IsNotMet()
    {
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(5, -5, 5, 5), Edge(-20, -5, -20, 5)), 1000, Tolerance));
    }

    [Fact]
    public void Extend_EdgeBeyondMaxDistance_IsNotMet()
    {
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(30, -5, 30, 5)), 15, Tolerance));
    }

    [Fact]
    public void Extend_EdgeAlongTheWay_IsNotAPlaceToStop()
    {
        // lying on the line continued: no single point to stop at
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(20, 0, 40, 0)), 1000, Tolerance));
    }

    [Fact]
    public void Extend_EndAlreadyOnAnEdge_GoesToTheNextOne()
    {
        var result = LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(10, -5, 10, 5), Edge(30, -5, 30, 5)), 1000, Tolerance);

        AssertPoints(new[] { result!.To }, 30, 0);
    }

    [Fact]
    public void Extend_EndAlreadyOnTheOnlyEdge_IsNull()
    {
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(Edge(10, -5, 10, 5)), 1000, Tolerance));
    }

    [Fact]
    public void Extend_LastTwoPointsAtOnePlace_HasNoDirection()
    {
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0, 10, 0), false, Edges(Edge(30, -5, 30, 5)), 1000, Tolerance));
    }

    [Fact]
    public void Extend_BadInput_IsNull()
    {
        var edges = Edges(Edge(30, -5, 30, 5));

        Assert.Null(LineTrimExtend.Extend(Line(0, 0), false, edges, 1000, Tolerance));
        Assert.Null(LineTrimExtend.Extend<Point>(null!, false, edges, 1000, Tolerance));
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, null!, 1000, Tolerance));
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, edges, 0, Tolerance));
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, edges, double.PositiveInfinity, Tolerance));
        Assert.Null(LineTrimExtend.Extend(Line(0, 0, 10, 0), false, Edges(), 1000, Tolerance));
    }

    [Fact]
    public void Extend_DoesNotChangeTheLine_AndReturnsCopies()
    {
        var line = Line(0, 0, 10, 0);

        var result = LineTrimExtend.Extend(line, false, Edges(Edge(30, -5, 30, 5)), 1000, Tolerance);

        AssertPoints(line, 0, 0, 10, 0);
        Assert.NotSame(line[1], result!.From);
    }

    [Fact]
    public void Extend_WebMercatorSizedCoordinates()
    {
        var result = LineTrimExtend.Extend(Line(5_700_000, 4_200_000, 5_700_100, 4_200_100), false, Edges(Edge(5_700_300, 4_200_000, 5_700_300, 4_201_000)), 5000, Tolerance);

        Assert.Equal(5_700_300, result!.To.X, 6);
        Assert.Equal(4_200_300, result.To.Y, 6);
    }

    #endregion

    #region Trim

    [Fact]
    public void Trim_TailBeyondACrossing_IsCutBackToIt()
    {
        // crosses x = 20 on its second segment; the place is on the tail
        var result = LineTrimExtend.Trim(Line(0, 0, 10, 0, 30, 0), segment: 1, fraction: .9, Edges(Edge(20, -5, 20, 5)), Tolerance);

        Assert.NotNull(result);
        Assert.False(result!.AtStart);
        AssertPoints(result.Kept, 0, 0, 10, 0, 20, 0);
        AssertPoints(result.Removed, 20, 0, 30, 0);
    }

    [Fact]
    public void Trim_PieceAtTheStart_IsCutFromTheStart()
    {
        var result = LineTrimExtend.Trim(Line(0, 0, 10, 0, 30, 0), segment: 0, fraction: .5, Edges(Edge(20, -5, 20, 5)), Tolerance);

        Assert.NotNull(result);
        Assert.True(result!.AtStart);
        AssertPoints(result.Kept, 20, 0, 30, 0);
        AssertPoints(result.Removed, 0, 0, 10, 0, 20, 0);
    }

    [Fact]
    public void Trim_TailOfSeveralSegments_AllOfItGoes()
    {
        var result = LineTrimExtend.Trim(Line(0, 0, 10, 0, 30, 0, 30, 10, 40, 10), segment: 3, fraction: .5, Edges(Edge(20, -5, 20, 5)), Tolerance);

        AssertPoints(result!.Kept, 0, 0, 10, 0, 20, 0);
        AssertPoints(result.Removed, 20, 0, 30, 0, 30, 10, 40, 10);
    }

    [Fact]
    public void Trim_NearestCrossingToThePlaceIsTheCut()
    {
        // two crossings before the place: the line is cut at the later one
        var result = LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .9, Edges(Edge(20, -5, 20, 5), Edge(60, -5, 60, 5)), Tolerance);

        AssertPoints(result!.Kept, 0, 0, 60, 0);
        AssertPoints(result.Removed, 60, 0, 100, 0);
    }

    [Fact]
    public void Trim_PlaceBetweenTwoCrossings_IsNull()
    {
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .4, Edges(Edge(20, -5, 20, 5), Edge(60, -5, 60, 5)), Tolerance));
    }

    [Fact]
    public void Trim_NoCrossing_IsNull()
    {
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .4, Edges(Edge(20, 1, 20, 5)), Tolerance));
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .4, Edges(), Tolerance));
    }

    [Fact]
    public void Trim_LineEndingOnAnEdge_ThatEndIsNotACrossing()
    {
        // starts on x = 0 and overshoots x = 60: the piece between them runs to the start, so it can go
        var edges = Edges(Edge(0, -5, 0, 5), Edge(60, -5, 60, 5));

        var start = LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .3, edges, Tolerance);

        Assert.True(start!.AtStart);
        AssertPoints(start.Kept, 60, 0, 100, 0);

        var tail = LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .8, edges, Tolerance);

        Assert.False(tail!.AtStart);
        AssertPoints(tail.Kept, 0, 0, 60, 0);
    }

    [Fact]
    public void Trim_LineOnlyTouchingEdgesWithItsEnds_IsNull()
    {
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .5, Edges(Edge(0, -5, 0, 5), Edge(100, -5, 100, 5)), Tolerance));
    }

    [Fact]
    public void Trim_CrossingOnAVertex_KeepsThatVertexOnce()
    {
        // the edge passes through the vertex (10, 0)
        var edges = Edges(Edge(10, -5, 10, 5));

        var tail = LineTrimExtend.Trim(Line(0, 0, 10, 0, 30, 0), 1, .5, edges, Tolerance);

        AssertPoints(tail!.Kept, 0, 0, 10, 0);
        AssertPoints(tail.Removed, 10, 0, 30, 0);

        var start = LineTrimExtend.Trim(Line(0, 0, 10, 0, 30, 0), 0, .5, edges, Tolerance);

        AssertPoints(start!.Kept, 10, 0, 30, 0);
        AssertPoints(start.Removed, 0, 0, 10, 0);
    }

    [Fact]
    public void Trim_EdgeAlongTheLine_IsNotACrossing()
    {
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .9, Edges(Edge(20, 0, 60, 0)), Tolerance));
    }

    [Fact]
    public void Trim_BadInput_IsNull()
    {
        var edges = Edges(Edge(20, -5, 20, 5));

        Assert.Null(LineTrimExtend.Trim<Point>(null!, 0, .5, edges, Tolerance));
        Assert.Null(LineTrimExtend.Trim(Line(0, 0), 0, .5, edges, Tolerance));
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), -1, .5, edges, Tolerance));
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 1, .5, edges, Tolerance));
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, double.NaN, edges, Tolerance));
        Assert.Null(LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, .5, null!, Tolerance));
    }

    [Fact]
    public void Trim_DoesNotChangeTheLine_AndReturnsCopies()
    {
        var line = Line(0, 0, 10, 0, 30, 0);

        var result = LineTrimExtend.Trim(line, 1, .9, Edges(Edge(20, -5, 20, 5)), Tolerance);

        AssertPoints(line, 0, 0, 10, 0, 30, 0);
        Assert.DoesNotContain(result!.Kept, p => line.Any(l => ReferenceEquals(l, p)));
    }

    [Fact]
    public void Trim_FractionOutOfRange_IsClamped()
    {
        var result = LineTrimExtend.Trim(Line(0, 0, 100, 0), 0, 7, Edges(Edge(20, -5, 20, 5)), Tolerance);

        AssertPoints(result!.Kept, 0, 0, 20, 0);
    }

    #endregion

    #region The index's box query

    private static SnapIndex<Point> Index(params string[] wkts)
        => new(wkts.Select(w => (Geometry<Point>?)Geometry<Point>.FromWkt(w, 3857)).ToList());

    [Fact]
    public void EdgesIn_ReturnsTheEdgesThatTouchTheBox()
    {
        var index = Index("LINESTRING(0 0, 10 0, 10 10)", "LINESTRING(100 100, 110 100)");

        var edges = index.EdgesIn(-1, -1, 5, 5).ToList();

        Assert.Single(edges);
        Assert.Equal(0, edges[0].GeometryIndex);
        AssertPoints(new[] { edges[0].A, edges[0].B }, 0, 0, 10, 0);
    }

    [Fact]
    public void EdgesIn_EachEdgeOnce_AndPolygonRingsWithTheirClosingEdge()
    {
        var index = Index("POLYGON((0 0, 100 0, 100 100, 0 100, 0 0))");

        Assert.Equal(4, index.EdgesIn(-10, -10, 110, 110).Count());
    }

    [Fact]
    public void EdgesIn_NothingInTheBox_IsEmpty()
    {
        var index = Index("LINESTRING(0 0, 10 0)");

        Assert.Empty(index.EdgesIn(50, 50, 60, 60));
    }

    [Fact]
    public void EdgesIn_FollowsAccept()
    {
        var index = Index("LINESTRING(0 0, 10 0)", "LINESTRING(0 5, 10 5)");

        var edges = index.EdgesIn(-1, -1, 11, 11, g => g == 1).ToList();

        Assert.Single(edges);
        Assert.Equal(1, edges[0].GeometryIndex);
    }

    #endregion
}
