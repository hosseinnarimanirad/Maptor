using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Linq;

using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Ogc.GML;
using IRI.Maptor.Core.Spatial.IO.OgcSFA;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Tests.Spatial;

using Microsoft.SqlServer.Types;

namespace IRI.Maptor.Tests.OGC;

/// <summary>
/// Curves read from GML: every one comes back as straight geometry that follows its arcs. The GML of the first
/// test is SQL Server's own (<c>AsGml()</c> of the curves of <see cref="CurveReferenceData.Texts"/>); the others
/// use the elements of the GML 3 standard that SQL Server does not write.
/// </summary>
public class GmlCurveTest
{
    private const string Gml = "xmlns=\"http://www.opengis.net/gml\"";

    public static IEnumerable<object[]> Texts => CurveReferenceData.Texts.Select(t => new[] { t[0], t[1] });

    private static List<(double X, double Y)> PointsOf(IGeometry geometry) => geometry switch
    {
        Geometry<Point> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        Geometry<PointZ> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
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
            Assert.Equal(a[i].X, b[i].X, 9);
            Assert.Equal(a[i].Y, b[i].Y, 9);
        }
    }

    private static Geometry<Point> Read(string gml) => Assert.IsType<Geometry<Point>>(Gml3Reader.Parse(gml, 32639));

    private static void AssertOnCircle(IEnumerable<Point> points, double centerX, double centerY, double radius)
        => Assert.All(points, p => Assert.Equal(radius, Math.Sqrt((p.X - centerX) * (p.X - centerX) + (p.Y - centerY) * (p.Y - centerY)), 9));

    [Theory]
    [MemberData(nameof(Texts))]
    public void TheGmlSqlServerWrites_GivesThePointsOfTheWktReader(string name, string wkt)
    {
        _ = name;

        // SQL Server writes no Z in GML
        string gml = SqlGeometry.STGeomFromText(new SqlChars(wkt), 32639).AsGml().Value;

        var read = Gml3Reader.Parse(gml, 32639);

        Assert.False(read.Type.IsCurve());
        AssertSamePoints(WktReader.Parse(wkt, 32639), read);
    }

    [Fact]
    public void ACurveOfSegments_IsFollowed()
    {
        var line = Read($"<Curve {Gml}><segments>" +
            "<LineStringSegment><posList>0 0 10 0</posList></LineStringSegment>" +
            "<Arc><posList>10 0 20 10 30 0</posList></Arc>" +
            "<LineStringSegment><pos>30 0</pos><pos>40 0</pos></LineStringSegment>" +
            "</segments></Curve>");

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(32639, line.Srid);

        // half a circle of radius 10: 112 segments
        Assert.Equal(1 + 113 + 1, line.Points!.Count);
        Assert.Equal((0.0, 0.0), (line.Points[0].X, line.Points[0].Y));
        Assert.Equal((40.0, 0.0), (line.Points[^1].X, line.Points[^1].Y));
        AssertOnCircle(line.Points.Skip(1).Take(113), 20, 0, 10);
    }

    [Fact]
    public void ACircleOfThreePositions_IsTheWholeCircle()
    {
        var line = Read($"<Curve {Gml}><segments><Circle><posList>10 0 0 10 -10 0</posList></Circle></segments></Curve>");

        Assert.Equal(225, line.Points!.Count);
        Assert.Equal((line.Points[0].X, line.Points[0].Y), (line.Points[^1].X, line.Points[^1].Y));
        AssertOnCircle(line.Points, 0, 0, 10);
        Assert.Contains(line.Points, p => p.Y < -9.99);
    }

    [Fact]
    public void AnOrientableCurveTurnedRound_StartsAtTheOtherEnd()
    {
        string curve = "<Curve><segments><LineStringSegment><posList>0 0 10 0</posList></LineStringSegment>" +
            "<Arc><posList>10 0 20 10 30 0</posList></Arc></segments></Curve>";

        var forward = Read($"<OrientableCurve {Gml} orientation=\"+\"><baseCurve>{curve}</baseCurve></OrientableCurve>");
        var backward = Read($"<OrientableCurve {Gml} orientation=\"-\"><baseCurve>{curve}</baseCurve></OrientableCurve>");

        Assert.Equal((0.0, 0.0), (forward.Points![0].X, forward.Points[0].Y));
        Assert.Equal((30.0, 0.0), (backward.Points![0].X, backward.Points[0].Y));
        Assert.Equal((0.0, 0.0), (backward.Points[^1].X, backward.Points[^1].Y));
        Assert.Equal(forward.Points.Count, backward.Points.Count);
    }

    [Fact]
    public void AnArcByBulge_IsFollowed()
    {
        // the point on the arc: off the middle of the chord by the bulge, to the left of the way for normal 1
        var line = Read($"<Curve {Gml}><segments><ArcByBulge><posList>0 0 20 0</posList><bulge>10</bulge><normal>1</normal></ArcByBulge></segments></Curve>");

        AssertOnCircle(line.Points!, 10, 0, 10);
        Assert.All(line.Points!, p => Assert.True(p.Y >= -1e-9));
    }

    [Fact]
    public void AMultiCurveOfCurves_IsAMultiLineString()
    {
        var multi = Read($"<MultiCurve {Gml}>" +
            "<curveMember><Curve><segments><Arc><posList>0 0 10 10 20 0</posList></Arc></segments></Curve></curveMember>" +
            "<curveMember><LineString><posList>0 5 20 5</posList></LineString></curveMember>" +
            "</MultiCurve>");

        Assert.Equal(GeometryType.MultiLineString, multi.Type);
        Assert.Equal(113, multi.Geometries![0].NumberOfPoints);
        Assert.Equal(2, multi.Geometries![1].NumberOfPoints);
    }

    [Fact]
    public void ASurfaceOfOnePatchWithARingOfCurves_IsAPolygon()
    {
        var polygon = Read($"<Surface {Gml}><patches><PolygonPatch><exterior><Ring>" +
            "<curveMember><Curve><segments><Arc><posList>0 0 10 10 20 0</posList></Arc></segments></Curve></curveMember>" +
            "<curveMember><LineString><posList>20 0 0 0</posList></LineString></curveMember>" +
            "</Ring></exterior></PolygonPatch></patches></Surface>");

        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(113, polygon.Geometries![0].NumberOfPoints);
        Assert.InRange(polygon.EuclideanArea, Math.PI * 50 * (1 - 5e-4), Math.PI * 50);
    }

    [Fact]
    public void ASurfaceOfTwoPatches_IsAMultiPolygon()
    {
        var multi = Read($"<Surface {Gml}><patches>" +
            "<PolygonPatch><exterior><LinearRing><posList>0 0 1 0 1 1 0 0</posList></LinearRing></exterior></PolygonPatch>" +
            "<PolygonPatch><exterior><LinearRing><posList>5 5 6 5 6 6 5 5</posList></LinearRing></exterior></PolygonPatch>" +
            "</patches></Surface>");

        Assert.Equal(GeometryType.MultiPolygon, multi.Type);
        Assert.Equal(2, multi.Geometries!.Count);
    }

    [Fact]
    public void AnArcWithZ_KeepsZ()
    {
        var line = Assert.IsType<Geometry<PointZ>>(Gml3Reader.Parse(
            $"<Curve {Gml} srsDimension=\"3\"><segments><Arc><posList>0 0 5 10 10 5 20 0 5</posList></Arc></segments></Curve>", 32639));

        Assert.Equal(113, line.Points!.Count);
        Assert.All(line.Points, p => Assert.Equal(5, p.Z, 12));
    }

    [Theory]
    [InlineData("<ArcByCenterPoint><pos>0 0</pos><radius uom=\"m\">5</radius><startAngle uom=\"deg\">0</startAngle><endAngle uom=\"deg\">90</endAngle></ArcByCenterPoint>", "ArcByCenterPoint")]
    [InlineData("<CircleByCenterPoint><pos>0 0</pos><radius uom=\"m\">5</radius></CircleByCenterPoint>", "CircleByCenterPoint")]
    [InlineData("<CubicSpline><posList>0 0 1 1 2 0</posList></CubicSpline>", "CubicSpline")]
    public void ASegmentThatIsNotRead_IsNamed(string segment, string name)
    {
        var error = Assert.Throws<FormatException>(() => Gml3Reader.Parse($"<Curve {Gml}><segments>{segment}</segments></Curve>", 0));

        Assert.Contains(name, error.Message);
    }

    [Fact]
    public void AFeatureWithACurve_GetsStraightGeometry()
    {
        string gml = "<wfs:FeatureCollection xmlns:wfs=\"http://www.opengis.net/wfs\" xmlns:gml=\"http://www.opengis.net/gml\" xmlns:app=\"http://example.org/app\">" +
            "<gml:featureMember><app:road><app:name>ring road</app:name><app:shape>" +
            "<gml:Curve srsName=\"EPSG:32639\"><gml:segments><gml:Arc><gml:posList>0 0 10 10 20 0</gml:posList></gml:Arc></gml:segments></gml:Curve>" +
            "</app:shape></app:road></gml:featureMember></wfs:FeatureCollection>";

        var feature = Assert.Single(GmlFeatureReader.Parse(gml));

        Assert.Equal(GeometryType.LineString, feature.TheGeometry.Type);
        Assert.Equal(32639, feature.TheGeometry.Srid);
        Assert.Equal(113, feature.TheGeometry.NumberOfPoints);
    }
}
