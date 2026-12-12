using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>A line cut in two (<see cref="LineSplit"/>) and places on a line by ground distance (<see cref="WebMercatorLinePosition"/>). Made-up points.</summary>
public class LineSplitTest
{
    private const double Tolerance = 1e-6;

    private static List<Point> Line(params double[] xy)
    {
        var result = new List<Point>();

        for (int i = 0; i + 1 < xy.Length; i += 2)
            result.Add(new Point(xy[i], xy[i + 1]));

        return result;
    }

    private static void AssertPoints(IReadOnlyList<Point> actual, params double[] xy)
    {
        Assert.Equal(xy.Length / 2, actual.Count);

        for (int i = 0; i < actual.Count; i++)
        {
            Assert.Equal(xy[2 * i], actual[i].X, 9);
            Assert.Equal(xy[2 * i + 1], actual[i].Y, 9);
        }
    }

    #region Split

    [Fact]
    public void AtVertex_GivesTwoPieces_ThatShareThePoint_AsCopies()
    {
        var line = Line(0, 0, 10, 0, 10, 10, 20, 10);

        var split = LineSplit.AtVertex(line, 2);

        Assert.NotNull(split);
        AssertPoints(split!.First, 0, 0, 10, 0, 10, 10);
        AssertPoints(split.Second, 10, 10, 20, 10);

        // the shared point is two objects, and none of them is the line's own
        Assert.NotSame(split.First[2], split.Second[0]);
        Assert.NotSame(line[2], split.First[2]);
        Assert.Equal(4, line.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData(4)]
    public void AtVertex_AtAnEndOrOutsideTheLine_IsNoSplit(int index)
    {
        Assert.Null(LineSplit.AtVertex(Line(0, 0, 10, 0, 10, 10, 20, 10), index));
    }

    [Fact]
    public void AtVertex_OfATwoPointLine_IsNoSplit()
    {
        var line = Line(0, 0, 10, 0);

        Assert.Null(LineSplit.AtVertex(line, 0));
        Assert.Null(LineSplit.AtVertex(line, 1));
    }

    [Fact]
    public void AtPoint_OnASegment_PutsThePointAtTheEndOfBothPieces()
    {
        var split = LineSplit.AtPoint(Line(0, 0, 10, 0, 10, 10), 1, new Point(10, 4), Tolerance);

        Assert.NotNull(split);
        AssertPoints(split!.First, 0, 0, 10, 0, 10, 4);
        AssertPoints(split.Second, 10, 4, 10, 10);
    }

    [Fact]
    public void AtPoint_OnATwoPointLine_Splits()
    {
        var split = LineSplit.AtPoint(Line(0, 0, 10, 0), 0, new Point(6, 0), Tolerance);

        Assert.NotNull(split);
        AssertPoints(split!.First, 0, 0, 6, 0);
        AssertPoints(split.Second, 6, 0, 10, 0);
    }

    [Fact]
    public void AtPoint_OnAnInnerVertex_SplitsAtThatVertex_WithoutASecondPointThere()
    {
        var line = Line(0, 0, 10, 0, 10, 10);

        // the end of segment 0 and the start of segment 1 are the same vertex
        foreach (var segment in new[] { 0, 1 })
        {
            var split = LineSplit.AtPoint(line, segment, new Point(10, 1e-9), Tolerance);

            Assert.NotNull(split);
            AssertPoints(split!.First, 0, 0, 10, 0);
            AssertPoints(split.Second, 10, 0, 10, 10);
        }
    }

    [Fact]
    public void AtPoint_OnAnEndOfTheLine_IsNoSplit()
    {
        var line = Line(0, 0, 10, 0, 10, 10);

        Assert.Null(LineSplit.AtPoint(line, 0, new Point(0, 0), Tolerance));
        Assert.Null(LineSplit.AtPoint(line, 1, new Point(10, 10), Tolerance));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void AtPoint_OnASegmentThatIsNotThere_IsNoSplit(int segment)
    {
        Assert.Null(LineSplit.AtPoint(Line(0, 0, 10, 0, 10, 10), segment, new Point(5, 0), Tolerance));
    }

    [Fact]
    public void AtPoint_NotANumber_IsNoSplit()
    {
        Assert.Null(LineSplit.AtPoint(Line(0, 0, 10, 0), 0, new Point(double.NaN, 0), Tolerance));
    }

    #endregion

    #region Position by ground distance

    // near the equator a map unit is a metre to within a few parts in a thousand, and the points are small enough
    // for the ground lengths to add up
    private static readonly List<Point> Bent = Line(0, 0, 1000, 0, 1000, 500);

    [Fact]
    public void Length_IsTheSumOfTheSegments()
    {
        var first = WebMercatorGround.Length(Bent[0], Bent[1]);
        var second = WebMercatorGround.Length(Bent[1], Bent[2]);

        Assert.Equal(first + second, WebMercatorLinePosition.Length(Bent), 9);
        Assert.Equal(first, WebMercatorLinePosition.LengthTo(Bent, 1), 9);
        Assert.Equal(0, WebMercatorLinePosition.LengthTo(Bent, 0), 9);
        Assert.Equal(0, WebMercatorLinePosition.Length(Line(5, 5)), 9);
    }

    [Fact]
    public void At_ADistanceOnTheFirstSegment_IsOnIt_ThatFarFromTheStart()
    {
        var place = WebMercatorLinePosition.At(Bent, 250);

        Assert.NotNull(place);
        Assert.Equal(0, place!.Segment);
        Assert.Equal(0, place.Point.Y, 6);
        Assert.Equal(250, WebMercatorGround.Length(Bent[0], place.Point), 3);
    }

    [Fact]
    public void At_ADistanceBeyondTheFirstSegment_IsOnTheNext_MeasuredAlongTheLine()
    {
        var first = WebMercatorGround.Length(Bent[0], Bent[1]);

        var place = WebMercatorLinePosition.At(Bent, first + 100);

        Assert.NotNull(place);
        Assert.Equal(1, place!.Segment);
        Assert.Equal(1000, place.Point.X, 6);
        Assert.Equal(100, WebMercatorGround.Length(Bent[1], place.Point), 3);
    }

    [Fact]
    public void At_AShareOfTheLength_IsThatShareAlongTheLine()
    {
        var total = WebMercatorLinePosition.Length(Bent);

        var place = WebMercatorLinePosition.At(Bent, 0.6 * total);

        Assert.NotNull(place);

        var along = WebMercatorLinePosition.LengthTo(Bent, place!.Segment) + WebMercatorGround.Length(Bent[place.Segment], place.Point);

        Assert.Equal(0.6 * total, along, 3);
    }

    [Fact]
    public void At_ZeroAndTheWholeLength_AreTheEnds()
    {
        var start = WebMercatorLinePosition.At(Bent, 0);
        var end = WebMercatorLinePosition.At(Bent, WebMercatorLinePosition.Length(Bent));

        Assert.NotNull(start);
        Assert.Equal(0, start!.Segment);
        Assert.Equal(0, start.Point.X, 9);

        Assert.NotNull(end);
        Assert.Equal(1, end!.Segment);
        Assert.Equal(500, end.Point.Y, 6);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(1e9)]
    public void At_ADistanceThatIsNotOnTheLine_IsNoPlace(double metres)
    {
        Assert.Null(WebMercatorLinePosition.At(Bent, metres));
    }

    [Fact]
    public void At_OnALineWithoutLength_IsNoPlace()
    {
        Assert.Null(WebMercatorLinePosition.At(Line(5, 5), 0));
        Assert.Null(WebMercatorLinePosition.At(Line(5, 5, 5, 5), 0));
    }

    [Fact]
    public void At_SkipsASegmentOfNoLength()
    {
        var line = Line(0, 0, 0, 0, 1000, 0);

        var place = WebMercatorLinePosition.At(line, 400);

        Assert.NotNull(place);
        Assert.Equal(1, place!.Segment);
        Assert.Equal(400, WebMercatorGround.Length(line[1], place.Point), 3);
    }

    #endregion
}
