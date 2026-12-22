using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// Arcs turned into points (<see cref="CurveLinearizer"/>) under a tolerance (<see cref="CurveTolerance"/>):
/// the points are on the arc, no segment leaves it by more than the tolerance, and no more points are used
/// than that needs.
/// </summary>
public class CurveLinearizerTest
{
    public static IEnumerable<object[]> ArcsAndTolerances =>
        from row in CurveReferenceData.Arcs
        from tolerance in new[] { 0.5, 0.01, 0.001, 0.00001 }
        select new object[] { row[0], row[1], row[2], row[3], row[4], row[5], row[6], tolerance };

    private static CircularArc HalfCircle => CircularArc.FromThreePoints(0, 0, 1, 1, 2, 0);

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // how far the middle of the segment a-b is from a circle
    private static double Deviation(Point a, Point b, CircularArc arc)
        => arc.Radius - Distance(new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), arc.Center);

    [Theory]
    [MemberData(nameof(ArcsAndTolerances))]
    public void Points_FollowTheArcWithinTheTolerance(string name, double x1, double y1, double x2, double y2, double x3, double y3, double maxDeviation)
    {
        var arc = CircularArc.FromThreePoints(x1, y1, x2, y2, x3, y3);
        var tolerance = new CurveTolerance(maxDeviation);

        var points = CurveLinearizer.Linearize(arc, tolerance);

        Assert.Equal(CurveLinearizer.GetSegmentCount(arc, tolerance) + 1, points.Count);

        // the ends are the arc's own, to the last bit
        Assert.Equal(x1, points[0].X); Assert.Equal(y1, points[0].Y);
        Assert.Equal(x3, points[^1].X); Assert.Equal(y3, points[^1].Y);

        if (arc.IsStraight)
        {
            Assert.Equal(2, points.Count);
            return;
        }

        // rounding grows with the size of the numbers: the radius, and how far the arc is from the origin
        double rounding = 1e-12 * (arc.Radius + Math.Abs(arc.Center.X) + Math.Abs(arc.Center.Y));

        double worst = 0;

        for (int i = 0; i < points.Count; i++)
        {
            Assert.True(Math.Abs(Distance(points[i], arc.Center) - arc.Radius) <= rounding, $"{name}: point {i} is off the arc");

            if (i > 0)
                worst = Math.Max(worst, Deviation(points[i - 1], points[i], arc));
        }

        Assert.True(worst <= maxDeviation + rounding, $"{name}: a segment is {worst:R} from the arc, more than {maxDeviation:R}");

        // The length of the points comes closer to the arc's as the tolerance shrinks, and is never longer.
        double length = Enumerable.Range(1, points.Count - 1).Sum(i => Distance(points[i - 1], points[i]));
        Assert.True(length <= arc.Length + rounding, $"{name}: the points are longer than the arc");
        Assert.True(arc.Length - length <= 3 * maxDeviation * Math.Abs(arc.SweepAngle) + rounding, $"{name}: the points are {arc.Length - length:R} short");
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(0.01)]
    [InlineData(0.05)]
    public void NoMorePoints_ThanTheToleranceNeeds(double maxDeviation)
    {
        var arc = HalfCircle;
        int count = CurveLinearizer.GetSegmentCount(arc, new CurveTolerance(maxDeviation));

        // one segment fewer would leave the arc by more than the tolerance
        double withOneFewer = arc.Radius * (1 - Math.Cos(Math.Abs(arc.SweepAngle) / (count - 1) / 2));

        Assert.True(count > 3);
        Assert.True(withOneFewer > maxDeviation);
    }

    [Fact]
    public void OneMillimetre_OnCommonRadii()
    {
        // what a fixed distance costs: segments for a full turn at 1 mm
        int Segments(double radius) => 2 * CurveLinearizer.GetSegmentCount(
            CircularArc.FromThreePoints(-radius, 0, 0, radius, radius, 0), new CurveTolerance(0.001));

        Assert.Equal(72, Segments(1));
        Assert.Equal(224, Segments(10));
        Assert.Equal(704, Segments(100));
        Assert.Equal(2222, Segments(1000));
    }

    [Fact]
    public void AnalysisTolerance_GivesTheSameCountWhateverTheRadius()
    {
        // a ten-thousandth of the radius, between 1 mm and 20 cm: segments for a full turn
        int Segments(double radius) => 2 * CurveLinearizer.GetSegmentCount(
            CircularArc.FromThreePoints(-radius, 0, 0, radius, radius, 0), CurveTolerance.Analysis);

        Assert.Equal(72, Segments(1));          // the 1 mm floor: a small arc needs fewer
        Assert.Equal(224, Segments(10));
        Assert.Equal(224, Segments(100));
        Assert.Equal(224, Segments(1000));
        Assert.Equal(224, Segments(2000));
        Assert.Equal(498, Segments(10000));     // the 20 cm ceiling
        Assert.Equal(1572, Segments(100000));
    }

    [Theory]
    [InlineData(1, 0.001)]
    [InlineData(100, 0.01)]
    [InlineData(1000, 0.1)]
    [InlineData(2000, 0.2)]
    [InlineData(50000, 0.2)]
    public void AnalysisTolerance_IsNeverLeftByMoreThanItAllows(double radius, double allowed)
    {
        Assert.Equal(allowed, CurveTolerance.Analysis.GetDeviation(radius), 12);

        var arc = CircularArc.FromThreePoints(-radius, 0, 0, radius, radius, 0);
        int count = CurveLinearizer.GetSegmentCount(arc, CurveTolerance.Analysis);

        // the middle of a segment is where it is farthest from the arc
        double deviation = radius * (1 - Math.Cos(Math.PI / count / 2));

        Assert.True(deviation <= allowed);
        Assert.Equal(count + 1, CurveLinearizer.Linearize(arc, CurveTolerance.Analysis).Count);
    }

    [Theory]
    [InlineData(0.5)]       // 2 segments: the half-way point is the one in the middle
    [InlineData(0.01)]
    [InlineData(0.004)]
    [InlineData(0.0001)]
    public void ReversedArc_GivesTheSamePoints(double maxDeviation)
    {
        var tolerance = new CurveTolerance(maxDeviation);

        foreach (var row in CurveReferenceData.Arcs)
        {
            var arc = CircularArc.FromThreePoints((double)row[1], (double)row[2], (double)row[3], (double)row[4], (double)row[5], (double)row[6]);

            var forward = CurveLinearizer.Linearize(arc, tolerance);
            var backward = CurveLinearizer.Linearize(arc.Reverse(), tolerance);
            backward.Reverse();

            Assert.Equal(forward.Count, backward.Count);

            // to the last bit: two shapes that share an arc share every point of it
            for (int i = 0; i < forward.Count; i++)
                Assert.True(forward[i].X == backward[i].X && forward[i].Y == backward[i].Y, $"{row[0]}: point {i} of {forward.Count} differs");
        }
    }

    [Fact]
    public void ALooseTolerance_StillKeepsTheShape()
    {
        var loose = new CurveTolerance(1000);

        // never fewer than one segment per third of a turn: a full circle of two arcs keeps an area
        Assert.Equal(2, CurveLinearizer.GetSegmentCount(HalfCircle, loose));
        Assert.Equal(3, CurveLinearizer.GetSegmentCount(CircularArc.FromThreePoints(1, 0, -1, 0, 0.99, -0.14106735979665885), loose));
        Assert.Equal(1, CurveLinearizer.GetSegmentCount(CircularArc.FromThreePoints(0, 0, 5, 0.01, 10, 0), loose));
    }

    [Fact]
    public void TheLimitOnSegments_Holds()
    {
        var tolerance = new CurveTolerance(1e-9, maxSegmentsPerArc: 16);

        Assert.Equal(16, CurveLinearizer.GetSegmentCount(HalfCircle, tolerance));
        Assert.Equal(17, CurveLinearizer.Linearize(HalfCircle, tolerance).Count);
    }

    [Fact]
    public void AStraightArc_IsItsTwoEnds()
    {
        var points = CurveLinearizer.Linearize(CircularArc.FromThreePoints(0, 0, 15, 0, 10, 0), CurveTolerance.Analysis);

        Assert.Equal(2, points.Count);
        Assert.Equal(0, points[0].X);
        Assert.Equal(10, points[1].X);
    }

    [Fact]
    public void ArcString_GivesAPointWhereTwoArcsMeetOnce()
    {
        // a full circle as two arcs, closed: the first point again at the end
        var circle = new List<Point> { new(0, 0), new(1, 1), new(2, 0), new(1, -1), new(0, 0) };
        var tolerance = new CurveTolerance(0.01);

        var points = CurveLinearizer.Linearize(circle, tolerance);

        int perArc = CurveLinearizer.GetSegmentCount(HalfCircle, tolerance);

        Assert.Equal(2 * perArc + 1, points.Count);
        Assert.Equal(1, points.Count(p => p.X == 2 && p.Y == 0));
        Assert.True(points[0].X == 0 && points[0].Y == 0 && points[^1].X == 0 && points[^1].Y == 0);
        Assert.All(points, p => Assert.Equal(1, Distance(p, new Point(1, 0)), 12));

        // the area of the points is the disc's, less what the segments cut off
        double area = 0;
        for (int i = 1; i < points.Count; i++)
            area += points[i - 1].X * points[i].Y - points[i].X * points[i - 1].Y;

        area = Math.Abs(area) / 2;

        Assert.True(area < Math.PI && area > Math.PI - 2 * Math.PI * 0.01);
    }

    [Fact]
    public void ArcString_NeedsAnOddNumberOfPoints()
    {
        var tolerance = CurveTolerance.Analysis;

        Assert.Throws<ArgumentException>(() => CurveLinearizer.Linearize(new List<Point> { new(0, 0), new(1, 1) }, tolerance));
        Assert.Throws<ArgumentException>(() => CurveLinearizer.Linearize(new List<Point> { new(0, 0), new(1, 1), new(2, 0), new(1, -1) }, tolerance));
        Assert.Throws<ArgumentNullException>(() => CurveLinearizer.Linearize<Point>(null!, tolerance));
    }

    [Fact]
    public void Tolerance_HasItsStandardValuesAndRefusesNonsense()
    {
        Assert.Equal(0.0001, CurveTolerance.Analysis.RadiusRatio);
        Assert.Equal(0.001, CurveTolerance.Analysis.MinDeviation);
        Assert.Equal(0.2, CurveTolerance.Analysis.MaxDeviation);

        // one distance: the same for every radius
        Assert.Equal(0, new CurveTolerance(0.5).RadiusRatio);
        Assert.Equal(0.5, new CurveTolerance(0.5).GetDeviation(1e6));

        Assert.Throws<ArgumentOutOfRangeException>(() => CurveTolerance.OfRadius(0, 0.001, 0.2));
        Assert.Throws<ArgumentOutOfRangeException>(() => CurveTolerance.OfRadius(0.0001, 0, 0.2));
        Assert.Throws<ArgumentOutOfRangeException>(() => CurveTolerance.OfRadius(0.0001, 0.3, 0.2));
        Assert.Equal(CurveTolerance.DefaultMaxSegmentsPerArc, CurveTolerance.Analysis.MaxSegmentsPerArc);

        // half a pixel
        Assert.Equal(1.5, CurveTolerance.ForDisplay(3).MaxDeviation);

        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveTolerance(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveTolerance(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveTolerance(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveTolerance(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveTolerance(1, 0));

        // a tolerance that was never built has no deviation
        Assert.Throws<ArgumentException>(() => CurveLinearizer.GetSegmentCount(HalfCircle, default));
    }
}
