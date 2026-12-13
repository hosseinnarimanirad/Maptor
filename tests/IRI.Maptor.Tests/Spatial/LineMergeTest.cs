using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>Lines joined at their ends (<see cref="LineMerge"/>). Made-up points.</summary>
public class LineMergeTest
{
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
            Assert.Equal(xy[2 * i], actual[i].X);
            Assert.Equal(xy[2 * i + 1], actual[i].Y);
        }
    }

    private static LineMergeResult<Point> Join(params List<Point>[] lines) => LineMerge.Join<Point>(lines)!;

    [Fact]
    public void TwoLinesThatMeet_BecomeOne_TheSharedPointOnce()
    {
        var result = Join(Line(0, 0, 10, 0), Line(10, 0, 20, 5));

        Assert.True(result.IsConnected);
        AssertPoints(result.Lines[0], 0, 0, 10, 0, 20, 5);
        Assert.Equal(new[] { 0, 1 }, result.Sources[0]);
    }

    [Fact]
    public void ALineThatRunsTheOtherWay_IsTurnedRound_TheFirstKeepsItsDirection()
    {
        // end to end, start to start, and the second before the first
        AssertPoints(Join(Line(0, 0, 10, 0), Line(20, 5, 10, 0)).Lines[0], 0, 0, 10, 0, 20, 5);
        AssertPoints(Join(Line(10, 0, 0, 0), Line(10, 0, 20, 5)).Lines[0], 20, 5, 10, 0, 0, 0);
        AssertPoints(Join(Line(10, 0, 20, 5), Line(0, 0, 10, 0)).Lines[0], 0, 0, 10, 0, 20, 5);
    }

    [Fact]
    public void LinesGivenInAnyOrder_AreJoinedInTheOrderTheyFollow()
    {
        var result = Join(Line(20, 0, 30, 0), Line(0, 0, 10, 0), Line(10, 0, 20, 0));

        Assert.True(result.IsConnected);
        AssertPoints(result.Lines[0], 0, 0, 10, 0, 20, 0, 30, 0);
        Assert.Equal(new[] { 1, 2, 0 }, result.Sources[0]);
    }

    [Fact]
    public void EndsThatAreClose_ButNotAtTheSamePlace_AreNotJoined()
    {
        var result = Join(Line(0, 0, 10, 0), Line(10.000001, 0, 20, 0));

        Assert.False(result.IsConnected);
        Assert.Equal(2, result.Lines.Count);
        Assert.Equal(new[] { 0 }, result.Sources[0]);
        Assert.Equal(new[] { 1 }, result.Sources[1]);
    }

    [Fact]
    public void LinesThatDoNotTouch_StayParts_InTheGivenOrder()
    {
        var result = Join(Line(0, 0, 10, 0), Line(50, 50, 60, 50), Line(10, 0, 10, 10));

        Assert.Equal(2, result.Lines.Count);
        AssertPoints(result.Lines[0], 0, 0, 10, 0, 10, 10);
        AssertPoints(result.Lines[1], 50, 50, 60, 50);
        Assert.Equal(new[] { 1 }, result.Sources[1]);
    }

    [Fact]
    public void AJunctionOfThree_IsNotJoinedThrough()
    {
        var result = Join(Line(0, 0, 10, 0), Line(10, 0, 20, 0), Line(10, 0, 10, 10));

        Assert.Equal(3, result.Lines.Count);
        Assert.All(result.Sources, s => Assert.Single(s));
    }

    [Fact]
    public void ARoundOfLines_BecomesOneClosedLine_ThatRepeatsItsFirstPoint()
    {
        var result = Join(Line(0, 0, 10, 0), Line(10, 0, 10, 10), Line(10, 10, 0, 0));

        Assert.True(result.IsConnected);
        AssertPoints(result.Lines[0], 0, 0, 10, 0, 10, 10, 0, 0);
    }

    [Fact]
    public void ALineClosedOnItself_IsJoinedToNothing()
    {
        var result = Join(Line(0, 0, 10, 0, 10, 10, 0, 0), Line(0, 0, -10, 0));

        // three ends at (0, 0): a junction
        Assert.Equal(2, result.Lines.Count);

        var alone = Join(Line(0, 0, 10, 0, 10, 10, 0, 0));

        AssertPoints(alone.Lines[0], 0, 0, 10, 0, 10, 10, 0, 0);
    }

    [Fact]
    public void ThePiecesOfASplit_JoinBackToTheLine()
    {
        var line = Line(0, 0, 10, 0, 10, 10, 20, 10);

        var split = LineSplit.AtVertex(line, 2)!;

        var result = Join(split.First.ToList(), split.Second.ToList());

        Assert.True(result.IsConnected);
        AssertPoints(result.Lines[0], 0, 0, 10, 0, 10, 10, 20, 10);
    }

    [Fact]
    public void TheResult_IsCopies_AndTheGivenLinesDoNotChange()
    {
        var first = Line(0, 0, 10, 0);
        var second = Line(20, 5, 10, 0);

        var result = Join(first, second);

        result.Lines[0][0].X = 99;

        AssertPoints(first, 0, 0, 10, 0);
        AssertPoints(second, 20, 5, 10, 0);
    }

    [Fact]
    public void LinesWithoutTwoPoints_AreLeftOut_AndNothingUsable_GivesNull()
    {
        var result = Join(Line(5, 5), Line(0, 0, 10, 0));

        Assert.Single(result.Lines);
        Assert.Equal(new[] { 1 }, result.Sources[0]);

        Assert.Null(LineMerge.Join<Point>(new[] { Line(1, 1) }));
        Assert.Null(LineMerge.Join<Point>(new List<List<Point>>()));
    }

    [Fact]
    public void MinusZero_IsTheSamePlaceAsZero()
    {
        Assert.True(Join(Line(-5, 0, -0.0, 0), Line(0, 0, 5, 0)).IsConnected);
    }
}
