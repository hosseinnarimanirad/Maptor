using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// The maths of one circular arc (<see cref="CircularArc"/>): against SQL Server's numbers for made-up arcs
/// (<see cref="CurveReferenceData"/>, written by <c>tools/CurveReference/make_curve_reference.py</c>) and against
/// arcs whose answers are known by construction.
/// </summary>
public class CircularArcTest
{
    private const double Tight = 1e-12;

    public static IEnumerable<object[]> ReferenceArcs => CurveReferenceData.Arcs;

    private static CircularArc Arc(double x1, double y1, double x2, double y2, double x3, double y3)
        => CircularArc.FromThreePoints(x1, y1, x2, y2, x3, y3);

    // the half circle over (0,0)-(2,0), travelled clockwise through (1,1)
    private static CircularArc HalfCircle => Arc(0, 0, 1, 1, 2, 0);

    private static void AssertPoint(double x, double y, Point actual, double tolerance = Tight)
    {
        Assert.True(Math.Abs(actual.X - x) <= tolerance && Math.Abs(actual.Y - y) <= tolerance,
            $"expected ({x:R}, {y:R}), got ({actual.X:R}, {actual.Y:R})");
    }

    [Theory]
    [MemberData(nameof(ReferenceArcs))]
    public void Length_MatchesSqlServer(string name, double x1, double y1, double x2, double y2, double x3, double y3, double length, double area)
    {
        _ = area;

        var arc = Arc(x1, y1, x2, y2, x3, y3);

        Assert.True(Math.Abs(arc.Length - length) <= length * Tight, $"{name}: {arc.Length:R} against {length:R}");
    }

    [Theory]
    [MemberData(nameof(ReferenceArcs))]
    public void SegmentArea_MatchesSqlServer(string name, double x1, double y1, double x2, double y2, double x3, double y3, double length, double area)
    {
        _ = length;

        var arc = Arc(x1, y1, x2, y2, x3, y3);

        if (double.IsNaN(area))
        {
            // three points on one line: SQL Server has no polygon there, and the arc has no area
            Assert.Equal(0, arc.SegmentArea);
            return;
        }

        // SQL Server's own area is good to about 1e-8 of its value at projected coordinates (radius 25 at
        // (500000, 3900000): 981.7477042526 against π·25²/2 = 981.7477042468), and to about 3e-8 square units
        // for the nearly straight arc; the arcs known by construction are held tighter in the tests below.
        double allowed = Math.Max(area * 1e-8, 1e-7);

        Assert.True(Math.Abs(Math.Abs(arc.SegmentArea) - area) <= allowed, $"{name}: {arc.SegmentArea:R} against {area:R}");
    }

    [Fact]
    public void HalfCircle_HasItsCentreRadiusAndSweep()
    {
        var arc = HalfCircle;

        Assert.False(arc.IsStraight);
        AssertPoint(1, 0, arc.Center);
        Assert.Equal(1, arc.Radius, 12);
        Assert.Equal(2, arc.ChordLength, 12);

        // (0,0) to (1,1) to (2,0) turns right: clockwise, so the sweep and the area are negative
        Assert.False(arc.IsCounterClockwise);
        Assert.Equal(-Math.PI, arc.SweepAngle, 12);
        Assert.Equal(Math.PI, arc.Length, 12);
        Assert.Equal(-Math.PI / 2, arc.SegmentArea, 12);
        Assert.Equal(Math.PI, Math.Abs(arc.StartAngle), 12);
    }

    [Fact]
    public void Reverse_TurnsTheSweepAndTheAreaAround()
    {
        var arc = HalfCircle.Reverse();

        AssertPoint(2, 0, arc.Start);
        AssertPoint(0, 0, arc.End);
        Assert.True(arc.IsCounterClockwise);
        Assert.Equal(Math.PI, arc.SweepAngle, 12);
        Assert.Equal(Math.PI / 2, arc.SegmentArea, 12);
        AssertPoint(1, 0, arc.Center);
    }

    [Fact]
    public void ProjectedCoordinates_KeepTheirDigits()
    {
        // a half circle of radius 25 around (500025, 3900000)
        var arc = Arc(500000, 3900000, 500025, 3900025, 500050, 3900000);

        AssertPoint(500025, 3900000, arc.Center, 1e-9);
        Assert.Equal(25, arc.Radius, 9);
        Assert.Equal(25 * Math.PI, arc.Length, 9);
        Assert.Equal(Math.PI * 625 / 2, Math.Abs(arc.SegmentArea), 7);
    }

    [Theory]
    [InlineData(500025, 3900000, 25, 90, 91)]        // one degree of a small circle
    [InlineData(431000, 3954000, 2000, 10, 10.1)]    // a tenth of a degree of a large one
    public void FlatArcAtProjectedCoordinates_KeepsItsCentre(double centerX, double centerY, double radius, double fromDegrees, double toDegrees)
    {
        // The usual circumcentre formula squares the coordinates themselves and is 0.35 m and 0.99 m off here.
        Point At(double degrees) => new Point(centerX + radius * Math.Cos(degrees * Math.PI / 180), centerY + radius * Math.Sin(degrees * Math.PI / 180));

        var arc = CircularArc.FromThreePoints(At(fromDegrees), At((fromDegrees + toDegrees) / 2), At(toDegrees));

        // the three points themselves are rounded to about 1e-9, and a flat arc magnifies that
        AssertPoint(centerX, centerY, arc.Center, 1e-3);
        Assert.Equal(radius, arc.Radius, 3);
        Assert.Equal(radius * (toDegrees - fromDegrees) * Math.PI / 180, arc.Length, 9);
    }

    [Fact]
    public void MiddlePoint_NeedNotBeHalfWay()
    {
        var given = Arc(0, 0, 0.2, 0.9, 3, 1);
        var halfWay = given.PointAt(0.5);
        var same = Arc(0, 0, halfWay.X, halfWay.Y, 3, 1);

        AssertPoint(given.Center.X, given.Center.Y, same.Center, 1e-11);
        Assert.Equal(given.Radius, same.Radius, 11);
        Assert.Equal(given.SweepAngle, same.SweepAngle, 11);
        AssertPoint(0.2, 0.9, given.Middle, 0);
    }

    [Fact]
    public void SweepAndSegmentArea_OfAThreeQuarterCircle()
    {
        // unit circle from angle 0 through π to 3π/2, counter-clockwise
        var arc = Arc(1, 0, -1, 0, 0, -1);

        AssertPoint(0, 0, arc.Center);
        Assert.Equal(1.5 * Math.PI, arc.SweepAngle, 12);

        // three quarters of the disc plus the triangle centre-start-end
        Assert.Equal(0.75 * Math.PI + 0.5, arc.SegmentArea, 12);
    }

    [Fact]
    public void BoundingBox_ReachesBeyondTheThreePoints()
    {
        var half = HalfCircle.GetBoundingBox();
        Assert.Equal(0, half.XMin, 12); Assert.Equal(0, half.YMin, 12);
        Assert.Equal(2, half.XMax, 12); Assert.Equal(1, half.YMax, 12);

        // the three points span [-1, 1] x [-1, 0]; the arc also passes the top of its circle
        var threeQuarters = Arc(1, 0, -1, 0, 0, -1).GetBoundingBox();
        Assert.Equal(-1, threeQuarters.XMin, 12); Assert.Equal(-1, threeQuarters.YMin, 12);
        Assert.Equal(1, threeQuarters.XMax, 12); Assert.Equal(1, threeQuarters.YMax, 12);

        // the same circle travelled the short way from (1,0) to (0,-1): the fourth quarter only
        var quarter = Arc(1, 0, Math.Sqrt(0.5), -Math.Sqrt(0.5), 0, -1).GetBoundingBox();
        Assert.Equal(0, quarter.XMin, 12); Assert.Equal(-1, quarter.YMin, 12);
        Assert.Equal(1, quarter.XMax, 12); Assert.Equal(0, quarter.YMax, 12);
    }

    [Fact]
    public void BoundingBox_MatchesPostGis()
    {
        // ST_Envelope of CIRCULARSTRING(431250.5 3954120.25, 433780.75 3956010.5, 437012.125 3955480.0) in
        // PostGIS 3.5.2: the arc passes the top of its circle, 125 units above its middle point.
        var box = Arc(431250.5, 3954120.25, 433780.75, 3956010.5, 437012.125, 3955480.0).GetBoundingBox();

        Assert.Equal(431250.5, box.XMin); Assert.Equal(3954120.25, box.YMin);
        Assert.Equal(437012.125, box.XMax);
        Assert.Equal(3956135.342094414, box.YMax, 7);
    }

    [Fact]
    public void BoundingBox_OfAnArcThatPassesNoExtremeIsItsEnds()
    {
        // unit circle from 30° to 60°
        double a = Math.PI / 6, m = Math.PI / 4, b = Math.PI / 3;
        var box = Arc(Math.Cos(a), Math.Sin(a), Math.Cos(m), Math.Sin(m), Math.Cos(b), Math.Sin(b)).GetBoundingBox();

        Assert.Equal(Math.Cos(b), box.XMin, 12); Assert.Equal(Math.Sin(a), box.YMin, 12);
        Assert.Equal(Math.Cos(a), box.XMax, 12); Assert.Equal(Math.Sin(b), box.YMax, 12);
    }

    [Fact]
    public void PointAt_WalksTheArc()
    {
        var arc = HalfCircle;

        // the ends come back exactly, not through the centre and an angle
        AssertPoint(0, 0, arc.PointAt(0), 0);
        AssertPoint(2, 0, arc.PointAt(1), 0);
        AssertPoint(0, 0, arc.PointAt(-3), 0);
        AssertPoint(2, 0, arc.PointAt(7), 0);

        AssertPoint(1, 1, arc.PointAt(0.5));
        AssertPoint(1 - Math.Sqrt(0.5), Math.Sqrt(0.5), arc.PointAt(0.25));
        AssertPoint(1, 1, arc.PointAtDistance(Math.PI / 2));
        AssertPoint(2, 0, arc.PointAtDistance(100), 0);
    }

    [Fact]
    public void NearestPoint_IsOnTheArcOrAtAnEnd()
    {
        var arc = HalfCircle;

        AssertPoint(1, 1, arc.NearestPoint(new Point(1, 5)));
        Assert.Equal(4, arc.DistanceTo(new Point(1, 5)), 12);

        // inside the circle, under the arc
        AssertPoint(1, 1, arc.NearestPoint(new Point(1, 0.5)));

        // below the chord the arc is not there: the nearer end
        AssertPoint(2, 0, arc.NearestPoint(new Point(1.5, -5)), 0);
        AssertPoint(0, 0, arc.NearestPoint(new Point(0.5, -5)), 0);
        Assert.Equal(Math.Sqrt(25.25), arc.DistanceTo(new Point(0.5, -5)), 12);

        // from the centre every point of the arc is equally near
        Assert.Equal(1, arc.DistanceTo(new Point(1, 0)), 12);
    }

    [Theory]
    [InlineData(5, 0)]        // middle between the ends
    [InlineData(15, 0)]       // middle beyond the end
    [InlineData(-4, 0)]       // middle before the start
    [InlineData(0, 0)]        // middle on the start
    [InlineData(5, 1e-8)]     // flatter than the numbers can tell from a line
    public void PointsOnOneLine_AreTheSegmentFromStartToEnd(double middleX, double middleY)
    {
        var arc = Arc(0, 0, middleX, middleY, 10, 0);

        Assert.True(arc.IsStraight);
        Assert.Equal(10, arc.Length);
        Assert.Equal(0, arc.SweepAngle);
        Assert.Equal(0, arc.SegmentArea);
        Assert.True(double.IsPositiveInfinity(arc.Radius));
        Assert.True(arc.Center.IsNaN());

        AssertPoint(5, 0, arc.PointAt(0.5));
        AssertPoint(3, 0, arc.NearestPoint(new Point(3, 4)));
        AssertPoint(10, 0, arc.NearestPoint(new Point(30, 4)), 0);
        Assert.Equal(4, arc.DistanceTo(new Point(3, 4)), 12);

        var box = arc.GetBoundingBox();
        Assert.Equal(0, box.XMin); Assert.Equal(0, box.YMin); Assert.Equal(10, box.XMax); Assert.Equal(0, box.YMax);
    }

    [Fact]
    public void SameStartAndEnd_IsAPointNotACircle()
    {
        // SQL Server: "not valid because curve degenerates to a point"; a full circle is two arcs
        var arc = Arc(0, 0, 2, 0, 0, 0);

        Assert.True(arc.IsStraight);
        Assert.Equal(0, arc.Length);
        AssertPoint(0, 0, arc.PointAt(0.5), 0);
        AssertPoint(0, 0, arc.NearestPoint(new Point(1, 1)), 0);
    }

    [Fact]
    public void NearlyStraightArc_IsStillAnArc()
    {
        // 1 micrometre off a 10 m chord: the centre is 12 500 km away
        var arc = Arc(0, 0, 5, 1e-6, 10, 0);

        Assert.False(arc.IsStraight);
        Assert.Equal(1.25e7, arc.Radius, 0);
        AssertPoint(5, 1e-6, arc.PointAt(0.5), 1e-13);
        AssertPoint(2.5, 0.75e-6, arc.PointAt(0.25), 1e-13);

        // two thirds of chord times height, for a flat arc
        Assert.Equal(2.0 / 3 * 10 * 1e-6, Math.Abs(arc.SegmentArea), 12);
    }
}
