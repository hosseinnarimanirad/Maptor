using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.TheGeometry;

/// <summary>
/// The curve types in <see cref="Geometry{T}"/>: how they are built, what is refused (the layouts SQL Server and
/// PostGIS both refuse), and how they become the straight types (<see cref="Geometry{T}.Linearize()"/>).
/// </summary>
public class Geometry_CurveModelTest
{
    private const int Srid = 32639;

    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static Geometry<Point> Line(params double[] xy) => Geometry<Point>.Create(Points(xy), GeometryType.LineString, Srid);

    private static Geometry<Point> Arcs(params double[] xy) => Geometry<Point>.CreateCircularString(Points(xy), Srid);

    // the upper half of the circle around (1,0), from (0,0) over (1,1) to (2,0)
    private static Geometry<Point> HalfCircle => Arcs(0, 0, 1, 1, 2, 0);

    // the half disc under it: the arc, then the chord back
    private static Geometry<Point> HalfDisc => Geometry<Point>.CreateCurvePolygon(
        [Geometry<Point>.CreateCompoundCurve([HalfCircle, Line(2, 0, 0, 0)], Srid)], Srid);

    private static Geometry<Point> Circle => Geometry<Point>.CreateCurvePolygon([Arcs(0, 0, 1, 1, 2, 0, 1, -1, 0, 0)], Srid);

    private static double RingArea(List<Point> ring)
    {
        double sum = 0;

        for (int i = 0; i < ring.Count; i++)
        {
            Point a = ring[i], b = ring[(i + 1) % ring.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }

        return Math.Abs(sum) / 2;
    }

    [Fact]
    public void CurveTypes_AreKnownAsCurves()
    {
        Assert.True(GeometryType.CircularString.IsCurve());
        Assert.True(GeometryType.CompoundCurve.IsCurve());
        Assert.True(GeometryType.CurvePolygon.IsCurve());
        Assert.True(GeometryType.MultiCurve.IsCurve());
        Assert.True(GeometryType.MultiSurface.IsCurve());

        Assert.False(GeometryType.LineString.IsCurve());
        Assert.False(GeometryType.Polygon.IsCurve());
        Assert.False(GeometryType.GeometryCollection.IsCurve());

        // the numbers of WKB
        Assert.Equal(11, (int)GeometryType.MultiCurve);
        Assert.Equal(12, (int)GeometryType.MultiSurface);

        Assert.Equal(GeometryCategory.Polyline, GeometryType.MultiCurve.GetCategory());
        Assert.True(GeometryType.MultiCurve.IsMultiPartGeometry());
        Assert.Equal(GeometryCategory.Polygon, GeometryType.MultiSurface.GetCategory());
        Assert.True(GeometryType.MultiSurface.IsRingBase());
    }

    [Fact]
    public void ArcString_HoldsItsPoints()
    {
        var arcs = HalfCircle;

        Assert.Equal(GeometryType.CircularString, arcs.Type);
        Assert.Equal(Srid, arcs.Srid);
        Assert.True(arcs.IsLeafGeometry());
        Assert.Equal(3, arcs.TotalNumberOfPoints);
        Assert.True(arcs.HasCurves());
        Assert.True(arcs.IsValid());

        // the same through the general factory
        var same = Geometry<Point>.Create(Points(0, 0, 1, 1, 2, 0), GeometryType.CircularString, Srid);
        Assert.Equal(GeometryType.CircularString, same.Type);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]     // "geometry requires more points"
    [InlineData(4)]     // "geometry must have an odd number of points"
    [InlineData(6)]
    public void ArcString_NeedsAnOddNumberOfPoints(int count)
    {
        var points = Enumerable.Range(0, count).Select(i => new Point(i, i % 2)).ToList();

        var error = Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCircularString(points, Srid));

        Assert.Contains("odd number of points", error.Message);
    }

    [Fact]
    public void CompoundCurve_KeepsItsPartsAndTheirTypes()
    {
        var curve = Geometry<Point>.CreateCompoundCurve([Line(-3, 0, 0, 0), HalfCircle, Line(2, 0, 5, 0)], Srid);

        // parts of different types do not turn it into a collection
        Assert.Equal(GeometryType.CompoundCurve, curve.Type);
        Assert.False(curve.IsLeafGeometry());
        Assert.Equal(3, curve.NumberOfGeometries);
        Assert.Equal(7, curve.TotalNumberOfPoints);
        Assert.True(curve.HasCurves());
        Assert.True(curve.IsValid());

        var same = Geometry<Point>.Create([Line(-3, 0, 0, 0), HalfCircle], GeometryType.CompoundCurve, Srid);
        Assert.Equal(GeometryType.CompoundCurve, same.Type);
    }

    [Fact]
    public void CompoundCurve_PartsMustMeet()
    {
        // "Sequential parts of a compound curve must have one common endpoint" / "incontinuous compound curve"
        var error = Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCompoundCurve([Line(0, 0, 1, 0), Arcs(2, 0, 3, 1, 4, 0)], Srid));
        Assert.Contains("does not start on the point where part 1 ends", error.Message);

        // a part is a line string or an arc string, nothing else
        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCompoundCurve(
            [Geometry<Point>.CreateCompoundCurve([HalfCircle], Srid)], Srid));

        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCompoundCurve(
            [Geometry<Point>.Create(Points(0, 0), GeometryType.LineString, Srid)], Srid));
    }

    [Fact]
    public void CurvePolygon_RingsAreClosed()
    {
        Assert.Equal(GeometryType.CurvePolygon, Circle.Type);
        Assert.True(Circle.IsValid());
        Assert.True(Circle.Type.IsRingBase());
        Assert.Equal(5, Circle.TotalNumberOfPoints);
        Assert.True(HalfDisc.IsValid());

        // "geometry contains non-closed rings"
        var open = Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCurvePolygon([HalfCircle], Srid));
        Assert.Contains("not closed", open.Message);

        // a ring is a line, not a polygon
        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCurvePolygon([Circle], Srid));
    }

    [Fact]
    public void CurvePolygon_WithOnlyAStraightRingStaysACurvePolygon()
    {
        // CURVEPOLYGON((0 0, 4 0, 4 4, 0 4, 0 0)): the ring repeats its first point, unlike a polygon's ring
        var square = Geometry<Point>.CreateCurvePolygon([Line(0, 0, 4, 0, 4, 4, 0, 4, 0, 0)], Srid);

        Assert.Equal(GeometryType.CurvePolygon, square.Type);
        Assert.False(square.HasCurves());
        Assert.True(square.IsValid());

        // the same ring as a polygon stores it: four points, not closed, so no ring of a curve polygon
        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCurvePolygon([Line(0, 0, 4, 0, 4, 4, 0, 4)], Srid));
        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateCurvePolygon([Line(0, 0, 4, 0, 0, 0)], Srid));
    }

    [Fact]
    public void MultiCurveAndMultiSurface_TakeTheirOwnKindsOfParts()
    {
        var curves = Geometry<Point>.CreateMultiCurve([HalfCircle, Line(5, 5, 6, 6), Geometry<Point>.CreateCompoundCurve([HalfCircle, Line(2, 0, 0, 0)], Srid)], Srid);
        Assert.Equal(GeometryType.MultiCurve, curves.Type);
        Assert.Equal(3, curves.NumberOfGeometries);
        Assert.True(curves.IsValid());

        var polygon = Geometry<Point>.Create([Line(10, 10, 14, 10, 14, 14, 10, 14)], GeometryType.Polygon, Srid);
        var surfaces = Geometry<Point>.CreateMultiSurface([Circle, polygon], Srid);
        Assert.Equal(GeometryType.MultiSurface, surfaces.Type);
        Assert.True(surfaces.HasCurves());

        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateMultiCurve([Circle], Srid));
        Assert.Throws<ArgumentException>(() => Geometry<Point>.CreateMultiSurface([HalfCircle], Srid));
    }

    [Theory]
    [InlineData(GeometryType.CircularString)]
    [InlineData(GeometryType.CompoundCurve)]
    [InlineData(GeometryType.CurvePolygon)]
    [InlineData(GeometryType.MultiCurve)]
    [InlineData(GeometryType.MultiSurface)]
    public void EmptyCurveGeometries_CanBeMade(GeometryType type)
    {
        foreach (var empty in new[] { Geometry<Point>.CreateEmpty(type, Srid), Geometry<Point>.CreateNew(type, Srid) })
        {
            Assert.Equal(type, empty.Type);
            Assert.True(empty.IsEmpty());
            Assert.False(empty.HasCurves());
            Assert.False(empty.IsValid());
            Assert.Null(CurveStructure.FindProblem(empty));
            Assert.True(empty.Linearize().IsEmpty());
        }
    }

    [Fact]
    public void Clone_KeepsTheCurve()
    {
        var copy = HalfDisc.Clone();

        Assert.Equal(GeometryType.CurvePolygon, copy.Type);
        Assert.Equal(GeometryType.CompoundCurve, copy.Geometries![0].Type);
        Assert.Equal(GeometryType.CircularString, copy.Geometries[0].Geometries![0].Type);
        Assert.Equal(5, copy.TotalNumberOfPoints);
        Assert.NotSame(HalfDisc.Geometries![0].Geometries![0].Points![0], copy.Geometries[0].Geometries[0].Points![0]);
    }

    [Fact]
    public void Linearize_TurnsAnArcStringIntoALineString()
    {
        var tolerance = new CurveTolerance(0.001);

        var line = HalfCircle.Linearize(tolerance);

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(Srid, line.Srid);
        Assert.False(line.HasCurves());
        Assert.Equal(37, line.NumberOfPoints);      // as PostGIS at 0.001
        Assert.True(line.Points![0].X == 0 && line.Points[0].Y == 0);
        Assert.True(line.Points[^1].X == 2 && line.Points[^1].Y == 0);
        Assert.All(line.Points, p => Assert.Equal(1, p.DistanceTo(new Point(1, 0)), 12));
    }

    [Fact]
    public void Linearize_JoinsThePartsOfACompoundCurve()
    {
        var curve = Geometry<Point>.CreateCompoundCurve([Line(-3, 0, 0, 0), HalfCircle, Line(2, 0, 5, 0)], Srid);

        var line = curve.Linearize(new CurveTolerance(0.001));

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(1 + 36 + 1 + 1, line.NumberOfPoints);

        // the points where parts meet are there once
        Assert.Equal(1, line.Points!.Count(p => p.X == 0 && p.Y == 0));
        Assert.Equal(1, line.Points.Count(p => p.X == 2 && p.Y == 0));
        Assert.Equal(-3, line.Points[0].X);
        Assert.Equal(5, line.Points[^1].X);
    }

    [Fact]
    public void Linearize_TurnsACurvePolygonIntoAPolygonWithoutTheClosingPoint()
    {
        var tolerance = new CurveTolerance(0.0001);

        var polygon = HalfDisc.Linearize(tolerance);

        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(Srid, polygon.Srid);
        Assert.Single(polygon.Geometries!);

        var ring = polygon.Geometries![0].Points!;

        // the arc's points; the chord's end is the ring's first point and is not repeated
        Assert.False(ring[0].X == ring[^1].X && ring[0].Y == ring[^1].Y);
        Assert.Equal(CurveLinearizer.GetSegmentCount(CircularArc.FromThreePoints(0, 0, 1, 1, 2, 0), tolerance) + 1, ring.Count);

        // the half disc, less what the segments cut off: at most the tolerance along the arc
        double area = RingArea(ring);
        Assert.True(area < Math.PI / 2 && area > Math.PI / 2 - 0.0001 * Math.PI);

        // the curve itself is untouched: its ring still repeats its first point
        Assert.Equal(5, HalfDisc.TotalNumberOfPoints);
    }

    [Fact]
    public void Linearize_KeepsHolesAndStraightRings()
    {
        // a disc of radius 4 around (4,0) with a 2 x 2 hole: area 16π - 4
        var disc = Geometry<Point>.CreateCurvePolygon(
            [Arcs(0, 0, 4, 4, 8, 0, 4, -4, 0, 0), Line(3, -1, 5, -1, 5, 1, 3, 1, 3, -1)], Srid);

        var polygon = disc.Linearize(new CurveTolerance(0.0001));

        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(2, polygon.NumberOfGeometries);
        Assert.Equal(4, polygon.Geometries![1].NumberOfPoints);
        Assert.Equal(4, RingArea(polygon.Geometries[1].Points!), 12);

        double area = RingArea(polygon.Geometries[0].Points!) - 4;
        Assert.True(Math.Abs(area - (16 * Math.PI - 4)) < 0.0001 * 2 * Math.PI * 4);
    }

    [Fact]
    public void Linearize_TurnsMultiTypesAndCollections()
    {
        var tolerance = new CurveTolerance(0.01);

        var lines = Geometry<Point>.CreateMultiCurve([HalfCircle, Line(5, 5, 6, 6)], Srid).Linearize(tolerance);
        Assert.Equal(GeometryType.MultiLineString, lines.Type);
        Assert.All(lines.Geometries!, g => Assert.Equal(GeometryType.LineString, g.Type));
        Assert.Equal(2, lines.Geometries![1].NumberOfPoints);

        var polygon = Geometry<Point>.Create([Line(10, 10, 14, 10, 14, 14, 10, 14)], GeometryType.Polygon, Srid);
        var polygons = Geometry<Point>.CreateMultiSurface([Circle, polygon], Srid).Linearize(tolerance);
        Assert.Equal(GeometryType.MultiPolygon, polygons.Type);
        Assert.All(polygons.Geometries!, g => Assert.Equal(GeometryType.Polygon, g.Type));
        Assert.Same(polygon, polygons.Geometries![1]);

        var collection = Geometry<Point>.Create([HalfCircle, Geometry<Point>.Create(7, 7, Srid)], GeometryType.GeometryCollection, Srid).Linearize(tolerance);
        Assert.Equal(GeometryType.GeometryCollection, collection.Type);
        Assert.Equal(GeometryType.LineString, collection.Geometries![0].Type);
        Assert.Equal(GeometryType.Point, collection.Geometries[1].Type);
    }

    [Fact]
    public void Linearize_ReturnsAGeometryWithoutArcTypesAsItIs()
    {
        var line = Line(0, 0, 1, 1);
        var polygon = Geometry<Point>.Create([Line(0, 0, 4, 0, 4, 4, 0, 4)], GeometryType.Polygon, Srid);
        var collection = Geometry<Point>.Create([line, Geometry<Point>.Create(7, 7, Srid)], GeometryType.GeometryCollection, Srid);

        Assert.Same(line, line.Linearize());
        Assert.Same(polygon, polygon.Linearize());
        Assert.Same(collection, collection.Linearize());
    }

    [Fact]
    public void Linearize_RunsZAlongTheArcAsPostGisDoes()
    {
        // ST_CurveToLine('CIRCULARSTRING Z (0 0 10, 1 1 20, 2 0 40)', 2) in PostGIS 3.5.2:
        // LINESTRING Z (0 0 10, 0.2929 0.7071 15, 1 1 20, 1.7071 0.7071 30, 2 0 40)
        var arcs = Geometry<PointZ>.CreateCircularString(
            [new PointZ { X = 0, Y = 0, Z = 10 }, new PointZ { X = 1, Y = 1, Z = 20 }, new PointZ { X = 2, Y = 0, Z = 40 }], Srid);

        var line = arcs.Linearize(new CurveTolerance(0.08));    // four segments

        Assert.Equal(5, line.NumberOfPoints);
        Assert.Equal(new[] { 10.0, 15, 20, 30, 40 }, line.Points!.Select(p => Math.Round(p.Z, 9)));
        Assert.Equal(0.292893218813453, line.Points[1].X, 12);
        Assert.Equal(0.707106781186548, line.Points[1].Y, 12);
    }

    [Fact]
    public void Linearize_RunsZAndMFromAMiddlePointThatIsNotHalfWay()
    {
        // the middle point is a quarter of the way along the half circle
        double quarter = Math.Sqrt(0.5);
        var arcs = Geometry<PointZM>.CreateCircularString(
        [
            new PointZM { X = 0, Y = 0, Z = 0, M = 100 },
            new PointZM { X = 1 - quarter, Y = quarter, Z = 10, M = 200 },
            new PointZM { X = 2, Y = 0, Z = 40, M = 500 },
        ], Srid);

        var line = arcs.Linearize(new CurveTolerance(0.08));

        Assert.Equal(5, line.NumberOfPoints);
        Assert.Equal(new[] { 0.0, 10, 20, 30, 40 }, line.Points!.Select(p => Math.Round(p.Z, 9)));
        Assert.Equal(new[] { 100.0, 200, 300, 400, 500 }, line.Points.Select(p => Math.Round(p.M, 9)));
    }
}
