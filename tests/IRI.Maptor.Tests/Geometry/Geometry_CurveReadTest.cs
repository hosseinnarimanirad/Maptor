using System.Collections.Generic;
using System.IO;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.OgcSFA;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;
using IRI.Maptor.Tests.Spatial;

namespace IRI.Maptor.Tests.TheGeometry;

/// <summary>
/// Curves read from WKT and WKB: every one comes back as straight geometry that follows its arcs. The texts and
/// bytes are SQL Server's own (<see cref="CurveReferenceData.Texts"/>), and the straight result is held to the
/// length and area SQL Server gives for the curve.
/// </summary>
public class Geometry_CurveReadTest
{
    public static IEnumerable<object[]> Texts => CurveReferenceData.Texts;

    private static readonly GeometryType[] StraightTypes =
        [GeometryType.LineString, GeometryType.Polygon, GeometryType.MultiLineString, GeometryType.MultiPolygon];

    private static List<(double X, double Y)> PointsOf(IGeometry geometry) => geometry switch
    {
        Geometry<Point> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        Geometry<PointZ> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        Geometry<PointM> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        Geometry<PointZM> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        _ => throw new ArgumentException("An unknown point type."),
    };

    private static void AssertSamePoints(IGeometry expected, IGeometry actual)
    {
        Assert.Equal(expected.Type, actual.Type);

        var a = PointsOf(expected);
        var b = PointsOf(actual);

        Assert.Equal(a.Count, b.Count);

        for (int i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].X, b[i].X, 6);
            Assert.Equal(a[i].Y, b[i].Y, 6);
        }
    }

    private static double SignedArea(List<(double X, double Y)> ring)
    {
        double sum = 0;

        for (int i = 0; i < ring.Count; i++)
        {
            var (ax, ay) = ring[i];
            var (bx, by) = ring[(i + 1) % ring.Count];

            sum += ax * by - bx * ay;
        }

        return sum / 2;
    }

    // straight segments are inside their arcs: never longer, and short by little
    private static void AssertJustUnder(double exact, double straight, double relative)
        => Assert.True(straight <= exact + 1e-9 * Math.Max(1, exact) && straight >= exact * (1 - relative), $"exact {exact:R}, straight {straight:R}");

    [Theory]
    [MemberData(nameof(Texts))]
    public void Wkt_IsReadAsStraightGeometryThatFollowsTheCurve(string name, string wkt, string sqlText, string wkbHex, double length, double area)
    {
        _ = (sqlText, wkbHex);

        var read = WktReader.Parse(wkt, 32639);

        Assert.Contains(read.Type, StraightTypes);
        Assert.Equal(32639, read.Srid);

        if (name.Contains("with z"))
        {
            var withZ = Assert.IsType<Geometry<PointZ>>(read);

            Assert.False(withZ.HasCurves());
            Assert.All(withZ.GetAllPoints(), p => Assert.True(p.Z == 5 || p.Z == 7));
            AssertJustUnder(length, withZ.GetEuclideanLength(), 5e-4);
        }
        else
        {
            var flat = Assert.IsType<Geometry<Point>>(read);

            Assert.False(flat.HasCurves());
            AssertJustUnder(length, flat.GetEuclideanLength(), 5e-4);

            // a polygon whose arcs bulge inwards (a round hole) may be a little larger, so both ways
            Assert.True(Math.Abs(flat.EuclideanArea - area) <= 2e-3 * Math.Max(1, area), $"area {area:R}, straight {flat.EuclideanArea:R}");
        }
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void SqlServerTextAndBytes_GiveTheSamePoints(string name, string wkt, string sqlText, string wkbHex, double length, double area)
    {
        _ = (name, length, area);

        var fromWkt = WktReader.Parse(wkt, 0);

        AssertSamePoints(fromWkt, SqlServerWktReader.Parse(sqlText, 0));
        AssertSamePoints(fromWkt, WkbReader.Parse(Convert.FromHexString(wkbHex), 0)!);
    }

    [Fact]
    public void AHalfCircleOfRadiusOne_Gets36Segments()
    {
        // 1 mm, the smallest distance of the tolerance, decides at this radius
        var line = Assert.IsType<Geometry<Point>>(WktReader.Parse("CIRCULARSTRING(0 0, 1 1, 2 0)", 32639));

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(37, line.NumberOfPoints);
        Assert.All(line.Points!, p => Assert.Equal(1, p.DistanceTo(new Point(1, 0)), 12));
    }

    [Fact]
    public void AFullCircleGivenAsOneArc_IsReadAsPostGisReadsIt()
    {
        // PostGIS 3.5.2: ST_Length('CIRCULARSTRING(0 0, 2 0, 0 0)') = 2π, the circle on (0 0)-(2 0) as a diameter,
        // counter-clockwise. SQL Server refuses this text.
        var line = Assert.IsType<Geometry<Point>>(WktReader.Parse("CIRCULARSTRING(0 0, 2 0, 0 0)", 0));

        Assert.Equal(GeometryType.LineString, line.Type);
        AssertJustUnder(2 * Math.PI, line.GetEuclideanLength(), 5e-4);
        Assert.All(line.Points!, p => Assert.Equal(1, p.DistanceTo(new Point(1, 0)), 12));
        Assert.True(SignedArea(PointsOf(line)) > 3.13);

        var disc = Assert.IsType<Geometry<Point>>(WktReader.Parse("CURVEPOLYGON(CIRCULARSTRING(0 0, 2 0, 0 0))", 0));

        Assert.Equal(GeometryType.Polygon, disc.Type);
        Assert.True(Math.Abs(disc.EuclideanArea - Math.PI) < 5e-3);

        // inside a longer arc string too, with Z half-way on the points that were added
        var withZ = Assert.IsType<Geometry<PointZ>>(WktReader.Parse("CIRCULARSTRING Z (-2 0 0, -1 1 0, 0 0 0, 2 0 10, 0 0 0)", 0));

        AssertJustUnder(Math.PI + 2 * Math.PI, withZ.GetEuclideanLength(), 5e-4);
        Assert.Equal(10, withZ.Points!.Max(p => p.Z), 9);
    }

    [Fact]
    public void TheOgcForm_WithItsSuffixes()
    {
        var z = Assert.IsType<Geometry<PointZ>>(WktReader.Parse("CIRCULARSTRING Z (0 0 10, 1 1 20, 2 0 40)", 0));

        Assert.Equal(10, z.Points![0].Z);
        Assert.Equal(40, z.Points[^1].Z);
        Assert.Equal(20, z.Points[z.Points.Count / 2].Z, 9);
        Assert.True(z.Points.Zip(z.Points.Skip(1), (a, b) => b.Z > a.Z).All(rising => rising));

        var m = Assert.IsType<Geometry<PointM>>(WktReader.Parse("CIRCULARSTRING M (0 0 1, 1 1 2, 2 0 3)", 0));
        Assert.Equal(3, m.Points![^1].M);

        var zm = Assert.IsType<Geometry<PointZM>>(WktReader.Parse("COMPOUNDCURVE ZM (CIRCULARSTRING ZM (0 0 1 100, 1 1 1 150, 2 0 1 200), (2 0 1 200, 5 0 1 500))", 0));
        Assert.Equal(GeometryType.LineString, zm.Type);
        Assert.Equal(500, zm.Points![^1].M);
        Assert.All(zm.Points, p => Assert.Equal(1, p.Z));

        // any case, any spacing
        var lower = WktReader.Parse("  circularstring(0 0,1 1,2 0)", 0);
        Assert.Equal(GeometryType.LineString, lower.Type);
    }

    [Fact]
    public void MultiCurveAndMultiSurface_WhichSqlServerDoesNotHave()
    {
        var lines = Assert.IsType<Geometry<Point>>(WktReader.Parse(
            "MULTICURVE((0 0, 5 5), CIRCULARSTRING(0 0, 1 1, 2 0), COMPOUNDCURVE((2 0, 3 0), CIRCULARSTRING(3 0, 4 1, 5 0)))", 0));

        Assert.Equal(GeometryType.MultiLineString, lines.Type);
        Assert.Equal(3, lines.NumberOfGeometries);
        Assert.Equal(2, lines.Geometries![0].NumberOfPoints);
        AssertJustUnder(Math.Sqrt(50) + Math.PI + 1 + Math.PI, lines.GetEuclideanLength(), 5e-4);

        var polygons = Assert.IsType<Geometry<Point>>(WktReader.Parse(
            "MULTISURFACE(CURVEPOLYGON(CIRCULARSTRING(0 0, 4 4, 8 0, 4 -4, 0 0)), ((10 10, 14 10, 14 14, 10 14, 10 10)))", 0));

        Assert.Equal(GeometryType.MultiPolygon, polygons.Type);
        Assert.Equal(2, polygons.NumberOfGeometries);

        // the plain polygon's ring is held as every polygon ring is: without its closing point
        Assert.Equal(4, polygons.Geometries![1].Geometries![0].NumberOfPoints);
        Assert.True(Math.Abs(polygons.EuclideanArea - (16 * Math.PI + 16)) < 0.05);
    }

    [Theory]
    [InlineData("CIRCULARSTRING EMPTY", GeometryType.LineString)]
    [InlineData("COMPOUNDCURVE EMPTY", GeometryType.LineString)]
    [InlineData("CURVEPOLYGON EMPTY", GeometryType.Polygon)]
    [InlineData("MULTICURVE EMPTY", GeometryType.MultiLineString)]
    [InlineData("MULTISURFACE EMPTY", GeometryType.MultiPolygon)]
    public void EmptyCurves_AreEmptyStraightGeometries(string wkt, GeometryType expected)
    {
        var read = Assert.IsType<Geometry<Point>>(WktReader.Parse(wkt, 0));

        Assert.Equal(expected, read.Type);
        Assert.True(read.IsEmpty());
    }

    [Fact]
    public void WrongCurves_AreRefusedWithAReason()
    {
        // layout: the rules SQL Server and PostGIS both hold
        Assert.Contains("odd number", Assert.Throws<ArgumentException>(() => WktReader.Parse("CIRCULARSTRING(0 0, 1 1)", 0)).Message);
        Assert.Contains("does not start", Assert.Throws<ArgumentException>(() => WktReader.Parse("COMPOUNDCURVE((0 0, 1 0), CIRCULARSTRING(2 0, 3 1, 4 0))", 0)).Message);
        Assert.Contains("not closed", Assert.Throws<ArgumentException>(() => WktReader.Parse("CURVEPOLYGON(CIRCULARSTRING(0 0, 1 1, 2 0))", 0)).Message);

        // text
        Assert.Contains("')'", Assert.Throws<FormatException>(() => WktReader.Parse("CIRCULARSTRING(0 0, 1 1, 2 0", 0)).Message);
        Assert.Throws<FormatException>(() => WktReader.Parse("CIRCULARSTRING(0 0, 1 x, 2 0)", 0));
        Assert.Throws<FormatException>(() => WktReader.Parse("CIRCULARSTRING(0 0, 1, 2 0)", 0));
        Assert.Throws<FormatException>(() => WktReader.Parse("CURVEPOLYGON(POINT(1 1))", 0));
        Assert.Throws<FormatException>(() => WktReader.Parse("CIRCULARSTRING(0 0, 1 1, 2 0) 5", 0));
    }

    [Fact]
    public void GeometryOfT_FromWktAndFromWkb_ReadCurvesToo()
    {
        var line = Geometry<Point>.FromWkt("CIRCULARSTRING Z (0 0 10, 1 1 20, 2 0 40)", 32639);

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(37, line.NumberOfPoints);

        string oneArc = (string)CurveReferenceData.Texts.Single(t => (string)t[0] == "one arc")[3];

        Assert.Equal(37, Geometry<Point>.FromWkb(Convert.FromHexString(oneArc), 32639).NumberOfPoints);
    }

    [Fact]
    public void Wkb_OtherByteOrderPostGisFlagsAndMultiCurve()
    {
        string oneArc = (string)CurveReferenceData.Texts.Single(t => (string)t[0] == "one arc")[3];
        string twoArcs = (string)CurveReferenceData.Texts.Single(t => (string)t[0] == "two arcs in a row")[3];
        var expected = WkbReader.Parse(Convert.FromHexString(oneArc), 0)!;

        // big-endian: the same three points, every number turned round
        var bigEndian = new List<byte> { 0, 0, 0, 0, 8, 0, 0, 0, 3 };

        foreach (double value in new[] { 0.0, 0, 1, 1, 2, 0 })
            bigEndian.AddRange(BitConverter.GetBytes(value).Reverse());

        AssertSamePoints(expected, WkbReader.Parse(bigEndian.ToArray(), 0)!);

        // EWKB: the SRID flag on the type, then the SRID (4326)
        var ewkb = WkbReader.Parse(Convert.FromHexString("0108000020E6100000" + oneArc.Substring(10)), 0)!;

        Assert.Equal(4326, ewkb.Srid);
        Assert.Equal(GeometryType.LineString, ewkb.Type);

        // a multi curve: its header, then whole geometries
        var multi = Assert.IsType<Geometry<Point>>(WkbReader.Parse(Convert.FromHexString("010B00000002000000" + oneArc + twoArcs), 0));

        Assert.Equal(GeometryType.MultiLineString, multi.Type);
        Assert.Equal(2, multi.NumberOfGeometries);
        AssertJustUnder(3 * Math.PI, multi.GetEuclideanLength(), 5e-4);

        // EWKB's Z flag in place of the ISO code 1008
        string withZ = (string)CurveReferenceData.Texts.Single(t => (string)t[0] == "arc with z")[3];
        var iso = Assert.IsType<Geometry<PointZ>>(WkbReader.Parse(Convert.FromHexString(withZ), 0));
        var flagged = Assert.IsType<Geometry<PointZ>>(WkbReader.Parse(Convert.FromHexString("0108000080" + withZ.Substring(10)), 0));

        Assert.All(iso.Points!, p => Assert.Equal(5, p.Z));
        AssertSamePoints(iso, flagged);

        // a part of another dimension than its geometry
        Assert.Throws<InvalidDataException>(() => WkbReader.Parse(Convert.FromHexString("010B00000001000000" + withZ), 0));
    }

    [Fact]
    public void ArcsInDegrees_AreFollowedByTheShareOfTheirRadiusAlone()
    {
        // a half circle of radius 0.0001 degrees: 1 mm "in degrees" would be ten times its radius
        var line = Assert.IsType<Geometry<Point>>(WktReader.Parse("CIRCULARSTRING(10 50, 10.0001 50.0001, 10.0002 50)", 4326));

        Assert.Equal(113, line.NumberOfPoints);

        // the same numbers as metres are held to 1 mm, which is all of this arc
        Assert.True(Assert.IsType<Geometry<Point>>(WktReader.Parse("CIRCULARSTRING(10 50, 10.0001 50.0001, 10.0002 50)", 32639)).NumberOfPoints < 5);
    }
}
