using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.EsriJson;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.Esri;

/// <summary>
/// Z and M in Esri JSON, as the ArcGIS REST API "Geometry objects" reference defines them: a point has
/// z and m values; the other types say with hasZ / hasM that a position is [x, y, z], [x, y, m] or [x, y, z, m].
/// </summary>
public class EsriJson_ZmTest
{
    private const int Wgs84 = 4326;

    private static IGeometry Read(string json) => EsriJsonGeometry.Parse(json)!.Parse(Wgs84);

    [Fact]
    public void Point_WithZ_IsReadAsPointZ()
    {
        var g = Assert.IsType<Geometry<PointZ>>(Read("{\"x\":51.4,\"y\":35.7,\"z\":1200.5}"));

        var p = g.Points[0];
        Assert.Equal((51.4, 35.7, 1200.5), (p.X, p.Y, p.Z));
    }

    [Fact]
    public void Point_WithZAndM_IsReadAsPointZM()
    {
        var g = Assert.IsType<Geometry<PointZM>>(Read("{\"x\":1,\"y\":2,\"z\":3,\"m\":4}"));

        var p = g.Points[0];
        Assert.Equal((1d, 2d, 3d, 4d), (p.X, p.Y, p.Z, p.M));
    }

    [Fact]
    public void Point_WithOnlyM_IsReadAsPointM()
    {
        var g = Assert.IsType<Geometry<PointM>>(Read("{\"x\":1,\"y\":2,\"m\":4}"));

        Assert.Equal(4d, g.Points[0].M);
    }

    [Fact]
    public void Polyline_WithHasZ_ReadsTheThirdValueAsZ()
    {
        var g = Assert.IsType<Geometry<PointZ>>(Read("{\"hasZ\":true,\"paths\":[[[0,0,10],[1,1,11],[2,0,12]]]}"));

        Assert.Equal(GeometryType.LineString, g.Type);
        Assert.Equal(new[] { 10d, 11d, 12d }, g.Points.Select(p => p.Z));
    }

    [Fact]
    public void Polyline_WithOnlyHasM_ReadsTheThirdValueAsM()
    {
        var g = Assert.IsType<Geometry<PointM>>(Read("{\"hasM\":true,\"paths\":[[[0,0,100],[1,1,200]]]}"));

        Assert.Equal(new[] { 100d, 200d }, g.Points.Select(p => p.M));
    }

    [Fact]
    public void Polygon_WithHasZAndHasM_ReadsBoth()
    {
        var g = Assert.IsType<Geometry<PointZM>>(Read("{\"hasZ\":true,\"hasM\":true,\"rings\":[[[0,0,5,1],[0,10,5,2],[10,10,5,3],[10,0,5,4],[0,0,5,1]]]}"));

        Assert.Equal(GeometryType.Polygon, g.Type);
        var ring = g.Geometries[0].Points;
        Assert.Equal(4, ring.Count);
        Assert.All(ring, p => Assert.Equal(5d, p.Z));
        Assert.Equal(new[] { 1d, 2d, 3d, 4d }, ring.Select(p => p.M).OrderBy(m => m));
    }

    [Fact]
    public void Multipoint_WithHasZ_IsRead()
    {
        var g = Assert.IsType<Geometry<PointZ>>(Read("{\"hasZ\":true,\"points\":[[1,2,3],[4,5,6]]}"));

        Assert.Equal(GeometryType.MultiPoint, g.Type);
        Assert.Equal(new[] { 3d, 6d }, g.GetAllPoints().Select(p => p.Z));
    }

    [Fact]
    public void WithoutFlags_ExtraValuesAreIgnored()
    {
        // "Omitting an hasZ or hasM field is equivalent to setting it to false"
        var g = Assert.IsType<Geometry<Point>>(Read("{\"paths\":[[[0,0,10],[1,1,11]]]}"));

        Assert.Equal(2, g.Points.Count);
    }

    [Fact]
    public void PositionWithoutItsValue_GetsNaN()
    {
        var g = Assert.IsType<Geometry<PointM>>(Read("{\"hasM\":true,\"paths\":[[[0,0,7],[1,1]]]}"));

        Assert.Equal(7d, g.Points[0].M);
        Assert.True(double.IsNaN(g.Points[1].M));
    }

    [Fact]
    public void Feature_WithZ_GivesA2DFeatureInsteadOfThrowing()
    {
        var feature = new EsriJsonFeature
        {
            Geometry = EsriJsonGeometry.Parse("{\"hasZ\":true,\"rings\":[[[0,0,5],[0,10,5],[10,10,5],[10,0,5],[0,0,5]]]}")!,
            Attributes = new Dictionary<string, object> { ["name"] = "a" },
        };

        var result = feature.AsFeature(Wgs84);

        Assert.Equal(GeometryType.Polygon, result.TheGeometry.Type);
        Assert.Equal(4, result.TheGeometry.TotalNumberOfPoints);
    }

    [Fact]
    public void Writing_SetsTheFlags_AndReadsBack()
    {
        var line = Geometry<PointZM>.Create(
            new List<PointZM> { new PointZM { X = 0, Y = 0, Z = 10, M = 1 }, new PointZM { X = 1, Y = 1, Z = 11, M = 2 } },
            GeometryType.LineString, Wgs84);

        var json = line.AsEsriJsonGeometry().ToString();

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("hasZ").GetBoolean());
        Assert.True(doc.RootElement.GetProperty("hasM").GetBoolean());
        Assert.Equal(4, doc.RootElement.GetProperty("paths")[0][0].GetArrayLength());

        var back = Assert.IsType<Geometry<PointZM>>(Read(json));
        Assert.Equal(new[] { 10d, 11d }, back.Points.Select(p => p.Z));
        Assert.Equal(new[] { 1d, 2d }, back.Points.Select(p => p.M));
    }

    [Fact]
    public void Writing_A2DGeometry_HasNoFlags()
    {
        var line = Geometry<Point>.Create(new List<Point> { new Point(0, 0), new Point(1, 1) }, GeometryType.LineString, Wgs84);

        using var doc = JsonDocument.Parse(line.AsEsriJsonGeometry().ToString());

        Assert.False(doc.RootElement.TryGetProperty("hasZ", out _));
        Assert.False(doc.RootElement.TryGetProperty("hasM", out _));
    }
}
