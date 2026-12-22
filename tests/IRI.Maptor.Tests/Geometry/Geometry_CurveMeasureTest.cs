using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;
using IRI.Maptor.Tests.Spatial;

namespace IRI.Maptor.Tests.TheGeometry;

/// <summary>
/// The measures a curve geometry gives from its arcs themselves: length, area, extent, nearest point and point
/// along. Length, area and distance are held to SQL Server's numbers (<see cref="CurveReferenceData.Shapes"/>);
/// extent and point along, which SQL Server does not give exactly or at all, to shapes known by construction.
/// </summary>
public class Geometry_CurveMeasureTest
{
    private const int Srid = 32639;

    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static Geometry<Point> Line(params double[] xy) => Geometry<Point>.Create(Points(xy), GeometryType.LineString, Srid);

    private static Geometry<Point> Arcs(params double[] xy) => Geometry<Point>.CreateCircularString(Points(xy), Srid);

    private static Geometry<Point> Compound(params Geometry<Point>[] parts) => Geometry<Point>.CreateCompoundCurve(parts.ToList(), Srid);

    private static Geometry<Point> Surface(params Geometry<Point>[] rings) => Geometry<Point>.CreateCurvePolygon(rings.ToList(), Srid);

    private static Geometry<Point> Circle => Arcs(0, 0, 4, 4, 8, 0, 4, -4, 0, 0);

    private static Geometry<Point> LinesAndAnArc => Compound(Line(-3, 0, 0, 0), Arcs(0, 0, 1, 1, 2, 0), Line(2, 0, 5, 0));

    // a 100 x 60 rectangle with corners of radius 10, at the size of projected coordinates
    private static Geometry<Point> RoundedRectangle
    {
        get
        {
            const double x = 500000, y = 3900000, near = 2.9289321881345, far = 7.0710678118655;

            return Surface(Compound(
                Line(x + 10, y, x + 90, y),
                Arcs(x + 90, y, x + 90 + far, y + near, x + 100, y + 10),
                Line(x + 100, y + 10, x + 100, y + 50),
                Arcs(x + 100, y + 50, x + 90 + far, y + 50 + far, x + 90, y + 60),
                Line(x + 90, y + 60, x + 10, y + 60),
                Arcs(x + 10, y + 60, x + near, y + 50 + far, x, y + 50),
                Line(x, y + 50, x, y + 10),
                Arcs(x, y + 10, x + near, y + near, x + 10, y)));
        }
    }

    // the shapes of the generator script, built again under the same names
    private static Geometry<Point> Shape(string name) => name switch
    {
        "two arcs in a row" => Arcs(0, 0, 1, 1, 2, 0, 3, -1, 4, 0),
        "lines and an arc" => LinesAndAnArc,
        "half disc" => Surface(Compound(Arcs(0, 0, 1, 1, 2, 0), Line(2, 0, 0, 0))),
        "circle of two arcs" => Surface(Circle),
        "circle of two arcs, clockwise" => Surface(Arcs(0, 0, 4, -4, 8, 0, 4, 4, 0, 0)),
        "disc with a square hole" => Surface(Circle, Line(3, -1, 5, -1, 5, 1, 3, 1, 3, -1)),
        "disc with a round hole" => Surface(Circle, Arcs(3, 0, 4, 1, 5, 0, 4, -1, 3, 0)),
        "straight ring only" => Surface(Line(0, 0, 4, 0, 4, 4, 0, 4, 0, 0)),
        "rounded rectangle, projected" => RoundedRectangle,
        _ => throw new ArgumentException("No shape is built under the name: " + name),
    };

    public static IEnumerable<object[]> Shapes => CurveReferenceData.Shapes;

    private static void AssertClose(double expected, double actual, double relative)
        => Assert.True(Math.Abs(expected - actual) <= relative * Math.Max(1, Math.Abs(expected)), $"expected {expected:R}, got {actual:R}");

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Length_MatchesSqlServer(string name, double length, double area, double x, double y, double distance)
    {
        _ = (area, x, y, distance);

        AssertClose(length, Shape(name).GetEuclideanLength(), 1e-12);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Area_MatchesSqlServer(string name, double length, double area, double x, double y, double distance)
    {
        _ = (length, x, y, distance);

        // SQL Server's own area is good to about 1e-8 at projected coordinates
        AssertClose(area, Shape(name).EuclideanArea, 1e-8);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void NearestPoint_IsAsFarAsSqlServerSays(string name, double length, double area, double x, double y, double distance)
    {
        _ = (length, area);

        var probe = new Point(x, y);
        var nearest = Shape(name).GetNearestPoint(probe);

        AssertClose(distance, nearest.DistanceTo(probe), 1e-9);
    }

    [Fact]
    public void Area_IsTheClosedFormNotTheLinearisedOne()
    {
        var disc = Surface(Circle);

        Assert.Equal(16 * Math.PI, disc.EuclideanArea, 12);
        Assert.Equal(8 * Math.PI, disc.GetEuclideanLength(), 12);

        // the straight copy is inside the circle: a little less of both
        var straight = disc.Linearize();
        Assert.True(straight.EuclideanArea < disc.EuclideanArea);
        Assert.True(straight.GetEuclideanLength() < disc.GetEuclideanLength());

        // 100 x 60 less the four corners: 6000 - (4 - π) * 100, kept at projected coordinates
        Assert.Equal(6000 - (4 - Math.PI) * 100, RoundedRectangle.EuclideanArea, 6);
        Assert.Equal(2 * 80 + 2 * 40 + 20 * Math.PI, RoundedRectangle.GetEuclideanLength(), 6);
    }

    [Fact]
    public void Area_OfLinesIsZeroAndOfAMultiSurfaceTheSum()
    {
        Assert.Equal(0, Arcs(0, 0, 1, 1, 2, 0).EuclideanArea);
        Assert.Equal(0, LinesAndAnArc.EuclideanArea);
        Assert.Equal(0, Geometry<Point>.CreateMultiCurve([LinesAndAnArc], Srid).EuclideanArea);

        var square = Geometry<Point>.Create([Line(10, 10, 14, 10, 14, 14, 10, 14)], GeometryType.Polygon, Srid);
        var both = Geometry<Point>.CreateMultiSurface([Surface(Circle), square], Srid);

        Assert.Equal(16 * Math.PI + 16, both.EuclideanArea, 12);
        Assert.Equal(8 * Math.PI + 16, both.GetEuclideanLength(), 12);

        Assert.Equal(0, Geometry<Point>.CreateEmpty(GeometryType.CurvePolygon, Srid).EuclideanArea);
        Assert.Equal(0, Geometry<Point>.CreateEmpty(GeometryType.CompoundCurve, Srid).GetEuclideanLength());
    }

    [Fact]
    public void BoundingBox_ReachesWhereTheArcGoesNotWhereItsPointsAre()
    {
        // three quarters of the unit circle from (1,0) by (-1,0) to (0,-1): it passes the top, which is no point of it
        var box = Arcs(1, 0, -1, 0, 0, -1).GetBoundingBox();

        Assert.Equal(-1, box.XMin, 12); Assert.Equal(-1, box.YMin, 12);
        Assert.Equal(1, box.XMax, 12); Assert.Equal(1, box.YMax, 12);

        // a half circle bulging down between two lines
        box = Compound(Line(-3, 0, 0, 0), Arcs(0, 0, 0.2, -0.6, 2, 0), Line(2, 0, 5, 0)).GetBoundingBox();

        Assert.Equal(-3, box.XMin); Assert.Equal(5, box.XMax);
        Assert.Equal(-1, box.YMin, 12); Assert.Equal(0, box.YMax, 12);
    }

    [Fact]
    public void BoundingBox_OfSurfacesAndCollections()
    {
        // corners of radius 10: the extent is the rectangle, though no point of the ring is at a corner of it
        var box = RoundedRectangle.GetBoundingBox();

        Assert.Equal(500000, box.XMin, 6); Assert.Equal(3900000, box.YMin, 6);
        Assert.Equal(500100, box.XMax, 6); Assert.Equal(3900060, box.YMax, 6);

        var collection = Geometry<Point>.Create(
            [Arcs(1, 0, -1, 0, 0, -1), Geometry<Point>.Create(7, 0.5, Srid)], GeometryType.GeometryCollection, Srid);

        box = collection.GetBoundingBox();

        Assert.Equal(-1, box.XMin, 12); Assert.Equal(7, box.XMax, 12);
        Assert.Equal(1, box.YMax, 12);

        Assert.True(Geometry<Point>.CreateEmpty(GeometryType.CircularString, Srid).GetBoundingBox().IsNaN());
        Assert.True(Geometry<Point>.CreateEmpty(GeometryType.CurvePolygon, Srid).GetBoundingBox().IsNaN());

        // a geometry without curve types is measured as before
        box = Line(0, 0, 3, 4).GetBoundingBox();
        Assert.Equal(3, box.XMax); Assert.Equal(4, box.YMax);
    }

    [Fact]
    public void NearestPoint_IsOnTheArcNotAtAVertex()
    {
        // the half circle around (1,0): from (3,2) the nearest point is where the line to the centre crosses it
        var nearest = Arcs(0, 0, 1, 1, 2, 0).GetNearestPoint(new Point(3, 2));

        Assert.Equal(1 + Math.Sqrt(0.5), nearest.X, 12);
        Assert.Equal(Math.Sqrt(0.5), nearest.Y, 12);

        // on a straight part of a compound curve, between its points
        nearest = LinesAndAnArc.GetNearestPoint(new Point(-1.5, 2));
        Assert.Equal(-1.5, nearest.X, 12); Assert.Equal(0, nearest.Y, 12);

        // on the edge that closes a polygon's ring, which the ring does not store
        var square = Geometry<Point>.Create([Line(10, 10, 14, 10, 14, 14, 10, 14)], GeometryType.Polygon, Srid);
        nearest = Geometry<Point>.CreateMultiSurface([Surface(Circle), square], Srid).GetNearestPoint(new Point(9.5, 12));
        Assert.Equal(10, nearest.X, 12); Assert.Equal(12, nearest.Y, 12);

        Assert.Throws<InvalidOperationException>(() => Geometry<Point>.CreateEmpty(GeometryType.CircularString, Srid).GetNearestPoint(new Point(0, 0)));
    }

    [Fact]
    public void PointAtDistance_RunsAlongTheArcs()
    {
        var half = Arcs(0, 0, 1, 1, 2, 0);

        var point = half.GetPointAtDistance(Math.PI / 2);
        Assert.Equal(1, point.X, 12); Assert.Equal(1, point.Y, 12);

        point = half.GetPointAtDistance(Math.PI / 4);
        Assert.Equal(1 - Math.Sqrt(0.5), point.X, 12); Assert.Equal(Math.Sqrt(0.5), point.Y, 12);

        // 3 along the first line, then a quarter of the circle
        point = LinesAndAnArc.GetPointAtDistance(3 + Math.PI / 2);
        Assert.Equal(1, point.X, 12); Assert.Equal(1, point.Y, 12);

        point = LinesAndAnArc.GetPointAtDistance(3 + Math.PI + 1.5);
        Assert.Equal(3.5, point.X, 12); Assert.Equal(0, point.Y, 12);

        point = LinesAndAnArc.GetPointAtDistance(3 + Math.PI / 2, fromEnd: true);
        Assert.Equal(1, point.X, 12); Assert.Equal(1, point.Y, 12);

        // held to the ends
        Assert.Equal(-3, LinesAndAnArc.GetPointAtDistance(-1).X);
        Assert.Equal(5, LinesAndAnArc.GetPointAtDistance(1000).X, 12);
        Assert.Equal(5, LinesAndAnArc.GetPointAtDistance(0, fromEnd: true).X, 12);

        Assert.Throws<ArgumentException>(() => Surface(Circle).GetPointAtDistance(1));
    }

    [Fact]
    public void LengthOverTheGlobe_IsMeasuredOnTheStraightCopy()
    {
        // curves are for projected coordinates; a length over the globe still answers, through the straight copy
        var arcs = Geometry<Point>.CreateCircularString(Points(10, 50, 10.5, 50.5, 11, 50), 4326);

        Assert.Equal(arcs.Linearize().GetEllipsoidalLength(), arcs.GetEllipsoidalLength());
        Assert.True(arcs.GetEllipsoidalLength() > Geometry<Point>.Create(Points(10, 50, 11, 50), GeometryType.LineString, 4326).GetEllipsoidalLength());
    }
}
