using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.DataStructures;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Graph;
using IRI.Maptor.Core.Spatial.Analysis;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// The way along existing edges between two points (<see cref="EdgeTrace{T}"/>), the sparse shortest path under it
/// (<see cref="SparseDijkstra"/>) and the heap that path uses. Made-up shapes on a flat plane.
/// </summary>
public class EdgeTraceTest
{
    private const double Tolerance = 0.01;

    private static Point P(double x, double y) => new Point(x, y);

    /// <summary>The edges of a closed ring (the last point joins the first) or of an open line.</summary>
    private static IEnumerable<(Point A, Point B)> Edges(bool closed, params double[] xy)
    {
        var points = Enumerable.Range(0, xy.Length / 2).Select(i => P(xy[2 * i], xy[2 * i + 1])).ToList();

        for (int i = 0; i + 1 < points.Count; i++)
            yield return (points[i], points[i + 1]);

        if (closed)
            yield return (points[^1], points[0]);
    }

    private static void AssertWay(IReadOnlyList<Point>? way, params double[] xy)
    {
        Assert.NotNull(way);

        // the whole way in the message when it is not the one expected
        Assert.True(way!.Count == xy.Length / 2 && way.Select((p, i) => Math.Abs(p.X - xy[2 * i]) < 1e-6 && Math.Abs(p.Y - xy[2 * i + 1]) < 1e-6).All(b => b),
            "the way: " + string.Join(" ", way.Select(p => $"({p.X},{p.Y})")));
    }

    // a 10 × 10 square
    private static readonly double[] Square = { 0, 0, 10, 0, 10, 10, 0, 10 };

    [Fact]
    public void RoundASquare_TheShorterWayIsTaken_AndTheOtherWayGoesRoundTheOtherSide()
    {
        var trace = EdgeTrace.Build(Edges(true, Square), Tolerance);

        // from the middle of the bottom to the middle of the right: past one corner, or past three
        var shorter = trace.Find(P(5, 0), P(10, 5));
        var other = trace.Find(P(5, 0), P(10, 5), otherWay: true);

        AssertWay(shorter, 5, 0, 10, 0, 10, 5);
        AssertWay(other, 5, 0, 0, 0, 0, 10, 10, 10, 10, 5);

        Assert.Equal(10, EdgeTrace<Point>.Length(shorter!), 6);
        Assert.Equal(30, EdgeTrace<Point>.Length(other!), 6);
    }

    [Fact]
    public void FromCornerToCorner_TheWayHasOnlyTheCorners()
    {
        var trace = EdgeTrace.Build(Edges(true, Square), Tolerance);

        AssertWay(trace.Find(P(0, 0), P(10, 10)), 0, 0, 10, 0, 10, 10);
        AssertWay(trace.Find(P(0, 0), P(10, 10), otherWay: true), 0, 0, 0, 10, 10, 10);
    }

    [Fact]
    public void BothEndsOnOneEdge_TheWayIsStraight_AndTheOtherWayGoesRoundTheRing()
    {
        var trace = EdgeTrace.Build(Edges(true, Square), Tolerance);

        AssertWay(trace.Find(P(2, 0), P(8, 0)), 2, 0, 8, 0);
        AssertWay(trace.Find(P(2, 0), P(8, 0), otherWay: true), 2, 0, 0, 0, 0, 10, 10, 10, 10, 0, 8, 0);
    }

    [Fact]
    public void EndsNearAnEdge_AreMovedOntoIt()
    {
        var trace = EdgeTrace.Build(Edges(true, Square), Tolerance);

        AssertWay(trace.Find(P(5, 0.004), P(10.004, 5)), 5, 0, 10, 0, 10, 5);
    }

    [Fact]
    public void AnEndOffEveryEdge_OrOnePoint_OrNoEdges_GivesNoWay()
    {
        var trace = EdgeTrace.Build(Edges(true, Square), Tolerance);

        Assert.Null(trace.Find(P(5, 5), P(10, 5)));
        Assert.Null(trace.Find(P(5, 0), P(5, 0)));
        Assert.Null(EdgeTrace.Build(Array.Empty<(Point, Point)>(), Tolerance).Find(P(0, 0), P(1, 0)));
    }

    [Fact]
    public void TwoLinesThatOnlyCross_AreJoinedWhereTheyCross()
    {
        // a cross: a horizontal and a vertical line with no vertex where they meet
        var edges = Edges(false, 0, 5, 10, 5).Concat(Edges(false, 5, 0, 5, 10));

        var trace = EdgeTrace.Build(edges, Tolerance);

        AssertWay(trace.Find(P(0, 5), P(5, 10)), 0, 5, 5, 5, 5, 10);
    }

    [Fact]
    public void ALineEndingOnAnotherOne_IsJoinedThere()
    {
        // a T: the stem ends on the top bar, a hair's breadth off it, where the bar has no vertex; the bar's point
        // there and the stem's end are one node
        var edges = Edges(false, 0, 10, 10, 10).Concat(Edges(false, 5, 0, 5, 9.995));

        var trace = EdgeTrace.Build(edges, Tolerance);

        AssertWay(trace.Find(P(5, 0), P(0, 10)), 5, 0, 5, 10, 0, 10);
    }

    [Fact]
    public void NeighboursSharingABoundary_AreOneNetwork()
    {
        // two squares side by side, each with its own copy of the shared edge
        var edges = Edges(true, Square).Concat(Edges(true, 10, 0, 20, 0, 20, 10, 10, 10));

        var trace = EdgeTrace.Build(edges, Tolerance);

        // the copy is one step, not two
        Assert.Equal(7, trace.StepCount);

        AssertWay(trace.Find(P(0, 5), P(20, 5)), 0, 5, 0, 0, 10, 0, 20, 0, 20, 5);
    }

    [Fact]
    public void LinesThatDoNotMeet_GiveNoWay()
    {
        var edges = Edges(false, 0, 0, 10, 0).Concat(Edges(false, 0, 5, 10, 5));

        Assert.Null(EdgeTrace.Build(edges, Tolerance).Find(P(0, 0), P(10, 5)));
    }

    [Fact]
    public void AWayLongerThanTheLimit_GivesNothing()
    {
        // a line of 101 points
        var xy = Enumerable.Range(0, 101).SelectMany(i => new double[] { i, i % 2 }).ToArray();

        var trace = EdgeTrace.Build(Edges(false, xy), Tolerance);

        Assert.Equal(101, trace.Find(P(0, 0), P(100, 0))!.Count);
        Assert.Null(trace.Find(P(0, 0), P(100, 0), maxPoints: 100));
    }

    [Fact]
    public void ALineWithNoOtherWay_GivesNoOtherWay()
    {
        var trace = EdgeTrace.Build(Edges(false, 0, 0, 10, 0, 10, 10), Tolerance);

        Assert.NotNull(trace.Find(P(0, 0), P(10, 10)));
        Assert.Null(trace.Find(P(0, 0), P(10, 10), otherWay: true));
    }

    [Fact]
    public void AGridOfManyEdges_IsBuiltAndTracedQuickly()
    {
        // 100 × 100 cells: 20,200 edges crossing at 10,201 places with no shared vertices (each line one segment)
        var edges = new List<(Point, Point)>();

        for (int i = 0; i <= 100; i++)
        {
            edges.Add((P(0, i), P(100, i)));
            edges.Add((P(i, 0), P(i, 100)));
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();

        var trace = EdgeTrace.Build(edges, Tolerance);

        var way = trace.Find(P(0, 0), P(100, 100));

        watch.Stop();

        Assert.Equal(101 * 101, trace.NodeCount);
        Assert.NotNull(way);
        Assert.Equal(200, EdgeTrace<Point>.Length(way!), 6);
        Assert.True(watch.ElapsedMilliseconds < 5000, $"took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void SparseDijkstra_FindsTheCheaperOfTwoWays_AndKeepsOutOfBlockedSteps()
    {
        // 0 → 1 → 3 costs 2, 0 → 2 → 3 costs 5
        var next = new Dictionary<int, (int, double)[]>
        {
            [0] = new[] { (1, 1.0), (2, 1.0) },
            [1] = new[] { (3, 1.0) },
            [2] = new[] { (3, 4.0) },
            [3] = Array.Empty<(int, double)>(),
        };

        Assert.Equal(new[] { 0, 1, 3 }, SparseDijkstra.FindPath(4, n => next[n], 0, 3));
        Assert.Equal(new[] { 0, 2, 3 }, SparseDijkstra.FindPath(4, n => next[n], 0, 3, (a, b) => a == 1 && b == 3));
        Assert.Null(SparseDijkstra.FindPath(4, n => next[n], 3, 0));
        Assert.Equal(new[] { 2 }, SparseDijkstra.FindPath(4, n => next[n], 2, 2));
    }

    [Fact]
    public void MinBinaryHeap_GivesInsertedValuesBackSmallestFirst()
    {
        var heap = new MinBinaryHeap<int>();

        foreach (var value in new[] { 5, 3, 9, 1, 7, 3, 0, 8 })
            heap.Insert(value);

        var taken = new List<int>();

        while (heap.Length > 0)
            taken.Add(heap.ReleaseValue());

        Assert.Equal(new[] { 0, 1, 3, 3, 5, 7, 8, 9 }, taken);
    }
}
