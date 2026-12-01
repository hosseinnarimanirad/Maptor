using System.Collections.Generic;
using System.Linq;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.TopoJson;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// TopoJSON with and without quantization (docs/spatial-formats/io-check-2026-11-30.md, A7). In a quantized
/// topology the arc positions are whole numbers, each the difference from the one before; without a
/// transform they are the coordinates themselves. All data is built here.
/// </summary>
public class TopoJsonQuantizationTests
{
    private const int Wgs84 = 4326;

    private static List<Feature<Point>> Read(string json)
        => TopoJson.ToFeature(TopoJson.Parse(json), Wgs84).Values.ToList();

    private static void AssertPoint(Point point, double x, double y, double tolerance = 1e-12)
    {
        Assert.InRange(point.X, x - tolerance, x + tolerance);
        Assert.InRange(point.Y, y - tolerance, y + tolerance);
    }

    // ------------------------------------------------------------------ reading

    [Fact]
    public void Read_WithoutTransform_DecimalArcsAreCoordinates()
    {
        var features = Read("""
            {"type":"Topology",
             "objects":{"data":{"type":"GeometryCollection","geometries":[
                 {"type":"LineString","arcs":[0],"properties":{"name":"road"}},
                 {"type":"Polygon","arcs":[[1]]}]}},
             "arcs":[[[51.25,35.5],[51.5,35.625],[51.75,35.75]],
                     [[51.0,35.0],[52.0,35.0],[52.0,36.0],[51.0,35.0]]]}
            """);

        Assert.Equal(2, features.Count);

        var line = features[0].TheGeometry;
        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(3, line.Points.Count);
        AssertPoint(line.Points[0], 51.25, 35.5);
        AssertPoint(line.Points[2], 51.75, 35.75);
        Assert.Equal("road", features[0].Attributes["name"]?.ToString());

        var polygon = features[1].TheGeometry;
        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(3, polygon.TotalNumberOfPoints); // the closing point is left out
        AssertPoint(polygon.Geometries[0].Points[1], 52.0, 35.0);
    }

    [Fact]
    public void Read_WithoutTransform_ReversedAndJoinedArcs()
    {
        // ring = arc 0 forwards, then arc 1 backwards (~1 = -2)
        var features = Read("""
            {"type":"Topology",
             "objects":{"p":{"type":"Polygon","arcs":[[0,-2]]}},
             "arcs":[[[0.5,0.5],[10.5,0.5],[10.5,10.5]],
                     [[0.5,0.5],[0.5,10.5],[10.5,10.5]]]}
            """);

        var ring = features.Single().TheGeometry.Geometries[0].Points;

        Assert.Equal(4, ring.Count);
        AssertPoint(ring[0], 0.5, 0.5);
        AssertPoint(ring[2], 10.5, 10.5);
        AssertPoint(ring[3], 0.5, 10.5);
    }

    [Fact]
    public void Read_WithTransform_StillDecodesDifferences()
    {
        var features = Read("""
            {"type":"Topology",
             "transform":{"scale":[0.5,0.25],"translate":[100,10]},
             "objects":{"data":{"type":"GeometryCollection","geometries":[
                 {"type":"LineString","arcs":[0]},
                 {"type":"Point","coordinates":[4,8]}]}},
             "arcs":[[[0,0],[2,4],[2,-4]]]}
            """);

        var line = features[0].TheGeometry.Points;
        AssertPoint(line[0], 100, 10);
        AssertPoint(line[1], 101, 11);
        AssertPoint(line[2], 102, 10);

        AssertPoint(features[1].TheGeometry.Points[0], 102, 12);
    }

    // ------------------------------------------------------------------ writing

    private static List<Feature<Point>> SampleFeatures()
    {
        var line = Geometry<Point>.Create(new List<Point> { new(51.3891, 35.6892), new(51.4215, 35.7019), new(51.4507, 35.7413) }, GeometryType.LineString, Wgs84);

        var ring = Geometry<Point>.Create(new List<Point> { new(51.30, 35.60), new(51.35, 35.60), new(51.35, 35.65), new(51.30, 35.65) }, GeometryType.LineString, Wgs84);
        var polygon = Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, Wgs84);

        return new List<Feature<Point>>
        {
            new(line, new Dictionary<string, object> { ["name"] = "road" }),
            new(polygon, new Dictionary<string, object> { ["name"] = "park" }),
        };
    }

    [Fact]
    public void Write_WithoutQuantization_KeepsDecimalsAndWritesCoordinates()
    {
        var topology = TopoJsonConverter.FromFeatures(SampleFeatures(), quantize: false);

        Assert.Null(topology.Transform);
        Assert.Equal(51.3891, topology.Arcs[0][0][0], 12);
        Assert.Equal(35.6892, topology.Arcs[0][0][1], 12);
        Assert.Equal(51.4215, topology.Arcs[0][1][0], 12); // a coordinate, not a difference

        var back = Read(TopoJson.Serialize(topology));

        Assert.Equal(2, back.Count);
        AssertPoint(back[0].TheGeometry.Points[2], 51.4507, 35.7413);
        Assert.Equal(4, back[1].TheGeometry.TotalNumberOfPoints);
        AssertPoint(back[1].TheGeometry.Geometries[0].Points[2], 51.35, 35.65);
    }

    [Fact]
    public void Write_WithQuantization_RoundTripsWithinOneStep()
    {
        var topology = TopoJsonConverter.FromFeatures(SampleFeatures(), quantize: true, quantizationFactor: 10000);

        Assert.NotNull(topology.Transform);
        Assert.All(topology.Arcs.SelectMany(a => a).SelectMany(p => p), v => Assert.Equal(System.Math.Round(v), v));

        var back = Read(TopoJson.Serialize(topology));
        var step = topology.Transform!.Scale.Max();

        AssertPoint(back[0].TheGeometry.Points[0], 51.3891, 35.6892, step);
        AssertPoint(back[0].TheGeometry.Points[2], 51.4507, 35.7413, step);
        AssertPoint(back[1].TheGeometry.Geometries[0].Points[2], 51.35, 35.65, step);
    }

    [Fact]
    public void Write_SinglePoint_HasNoTransformAndKeepsDecimals()
    {
        // one point has no extent, so the writer leaves quantization out
        var point = new Feature<Point>(Geometry<Point>.Create(51.3891, 35.6892, Wgs84), new Dictionary<string, object>());

        var back = Read(TopoJson.Serialize(TopoJsonConverter.FromFeatures(new List<Feature<Point>> { point })));

        AssertPoint(back.Single().TheGeometry.Points[0], 51.3891, 35.6892);
    }

    private static Feature<Point> PolygonFeature(params (double X, double Y)[] ring)
    {
        var points = Geometry<Point>.Create(ring.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Wgs84);

        return new Feature<Point>(Geometry<Point>.Create(new List<Geometry<Point>> { points }, GeometryType.Polygon, Wgs84), new Dictionary<string, object>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Write_TwoRingsFromOneCornerWithTheSameCount_KeepTheirOwnArcs(bool quantize)
    {
        // both rings start at (51, 35) and have four points: the second one used to be written with the first one's arc
        var east = PolygonFeature((51, 35), (52, 35), (52, 36), (51, 36));
        var west = PolygonFeature((51, 35), (50, 35), (50, 34), (51, 34));

        var topology = TopoJsonConverter.FromFeatures(new List<Feature<Point>> { east, west }, quantize: quantize);

        Assert.Equal(2, topology.Arcs.Count);

        var back = Read(TopoJson.Serialize(topology));

        Assert.Equal(2, back.Count);
        AssertPoint(back[0].TheGeometry.Geometries[0].Points[2], 52, 36, 1e-3);
        AssertPoint(back[1].TheGeometry.Geometries[0].Points[2], 50, 34, 1e-3);
    }

    [Fact]
    public void Write_TheSameLineTwice_SharesOneArc()
    {
        Feature<Point> Line() => new(
            Geometry<Point>.Create(new List<Point> { new(51.1, 35.1), new(51.2, 35.2), new(51.3, 35.1) }, GeometryType.LineString, Wgs84),
            new Dictionary<string, object>());

        var topology = TopoJsonConverter.FromFeatures(new List<Feature<Point>> { Line(), Line() }, quantize: false);

        Assert.Single(topology.Arcs);
        Assert.Equal(2, Read(TopoJson.Serialize(topology)).Count);
    }
}
