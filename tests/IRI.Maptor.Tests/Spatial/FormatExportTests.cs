using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.GeoJsonFormat;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.IO.EsriJson;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// What the GeoJSON, Esri JSON and DXF writers must keep, found by reading their files with other
/// software (see docs/spatial-formats/io-check-2026-11-30.md). All data is built here; no files are read.
/// </summary>
public class FormatExportTests
{
    private const int Wgs84 = 4326;

    private static Geometry<Point> Ring(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Wgs84);

    /// <summary>A square with a square hole; the outer ring counter-clockwise, the hole clockwise, neither closed.</summary>
    private static Geometry<Point> PolygonWithHole(double x0 = 0)
        => Geometry<Point>.Create(
            [
                Ring((x0, 0), (x0 + 10, 0), (x0 + 10, 10), (x0, 10)),
                Ring((x0 + 2, 2), (x0 + 2, 8), (x0 + 8, 8), (x0 + 8, 2)),
            ],
            GeometryType.Polygon, Wgs84);

    private static FeatureSet<Point> SetOf(Geometry<Point> geometry)
        => FeatureSet<Point>.Create("test", [new Feature<Point>(geometry, new Dictionary<string, object> { ["name"] = "two words", ["note"] = "a  b c" })]);

    private static async Task<string> WithTempFile(string extension, Func<string, Task> write)
    {
        var path = Path.Combine(Path.GetTempPath(), $"maptor-test-{Guid.NewGuid():N}{extension}");
        try
        {
            await write(path);
            return await File.ReadAllTextAsync(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static double SignedArea(JsonElement ring)
    {
        // shoelace over the closed ring: negative is clockwise
        double sum = 0;
        var n = ring.GetArrayLength();
        for (int i = 0; i < n - 1; i++)
            sum += ring[i][0].GetDouble() * ring[i + 1][1].GetDouble() - ring[i + 1][0].GetDouble() * ring[i][1].GetDouble();
        return sum / 2;
    }

    [Fact]
    public async Task GeoJsonExport_KeepsSpacesInsideTextValues()
    {
        var text = await WithTempFile(".geojson", path => SetOf(PolygonWithHole()).Export(path, DataSourceKind.GeoJson, IRI.Maptor.Core.SpatialReferenceSystem.MapProjections.SrsBases.GeodeticWgs84, true));

        using var doc = JsonDocument.Parse(text);
        var properties = doc.RootElement.GetProperty("features")[0].GetProperty("properties");

        Assert.Equal("two words", properties.GetProperty("name").GetString());
        Assert.Equal("a  b c", properties.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GeoJsonFeatureSet_SaveAsync_RemoveSpacesMeansCompact_NotStrippedValues(bool indented)
    {
        var set = new GeoJsonFeatureSet { Features = [new Feature<Point>(PolygonWithHole(), new Dictionary<string, object> { ["name"] = "two words" }).AsGeoJsonFeature()] };

        var text = await WithTempFile(".geojson", path => set.SaveAsync(path, indented, removeSpaces: true));

        Assert.Contains("\"two words\"", text);
        Assert.DoesNotContain("\n", text);
    }

    [Fact]
    public async Task EsriJsonExport_KeepsSpacesInsideTextValues()
    {
        var text = await WithTempFile(".json", path => SetOf(PolygonWithHole()).Export(path, DataSourceKind.EsriJson, IRI.Maptor.Core.SpatialReferenceSystem.MapProjections.SrsBases.GeodeticWgs84));

        using var doc = JsonDocument.Parse(text);

        Assert.Equal("two words", doc.RootElement.GetProperty("features")[0].GetProperty("attributes").GetProperty("name").GetString());
    }

    [Fact]
    public void EsriJsonPolygon_RingsAreClosed_OuterClockwise_HoleCounterClockwise()
    {
        var json = PolygonWithHole().AsEsriJsonGeometry().ToString();

        using var doc = JsonDocument.Parse(json);
        var rings = doc.RootElement.GetProperty("rings");

        Assert.Equal(2, rings.GetArrayLength());

        foreach (var ring in rings.EnumerateArray())
        {
            Assert.Equal(5, ring.GetArrayLength());
            Assert.Equal(ring[0][0].GetDouble(), ring[4][0].GetDouble());
            Assert.Equal(ring[0][1].GetDouble(), ring[4][1].GetDouble());
        }

        Assert.True(SignedArea(rings[0]) < 0, "the outer ring must be clockwise");
        Assert.True(SignedArea(rings[1]) > 0, "a hole must be counter-clockwise");
    }

    [Fact]
    public void EsriJsonPolygon_OrientationDoesNotDependOnTheInputDirection()
    {
        // the same polygon with both rings the other way round
        var reversed = Geometry<Point>.Create(
            [
                Ring((0, 0), (0, 10), (10, 10), (10, 0)),
                Ring((2, 2), (8, 2), (8, 8), (2, 8)),
            ],
            GeometryType.Polygon, Wgs84);

        using var doc = JsonDocument.Parse(reversed.AsEsriJsonGeometry().ToString());
        var rings = doc.RootElement.GetProperty("rings");

        Assert.True(SignedArea(rings[0]) < 0);
        Assert.True(SignedArea(rings[1]) > 0);
    }

    [Fact]
    public void EsriJsonMultiPolygon_WritesEveryRingOfEveryPart()
    {
        var multi = Geometry<Point>.Create([PolygonWithHole(), PolygonWithHole(x0: 100)], GeometryType.MultiPolygon, Wgs84);

        using var doc = JsonDocument.Parse(multi.AsEsriJsonGeometry().ToString());
        var rings = doc.RootElement.GetProperty("rings");

        Assert.Equal(4, rings.GetArrayLength());
        Assert.All(rings.EnumerateArray(), ring => Assert.Equal(5, ring.GetArrayLength()));

        // read back: two polygons, each with its hole
        var back = EsriJsonFeatureSet.Parse(SetOf(multi))!.AsFeatureSet().Features[0].TheGeometry;

        Assert.Equal(GeometryType.MultiPolygon, back.Type);
        Assert.Equal(2, back.Geometries.Count);
        Assert.All(back.Geometries, polygon => Assert.Equal(2, polygon.Geometries.Count));
    }

    [Fact]
    public void EsriJsonFeatureSet_HasTheWkid()
    {
        var set = EsriJsonFeatureSet.Parse(SetOf(PolygonWithHole()))!;

        Assert.Equal(Wgs84, set.SpatialReference.Wkid);
        Assert.Equal(Wgs84, set.SpatialReference.LatestWkid);
    }

    [Fact]
    public void Dxf_EntitiesSectionComesBeforeObjects()
    {
        var lines = PolygonWithHole().ToDxf().Split('\n').Select(l => l.Trim()).ToList();

        var sections = new List<string>();
        for (int i = 0; i + 3 < lines.Count; i++)
            if (lines[i] == "0" && lines[i + 1] == "SECTION" && lines[i + 2] == "2")
                sections.Add(lines[i + 3]);

        Assert.Equal(new[] { "HEADER", "TABLES", "BLOCKS", "ENTITIES", "OBJECTS" }, sections);
    }

    [Fact]
    public void Dxf_PolygonWithHole_WritesOnePolylinePerRing_AndReadsBackAsOnePolygon()
    {
        var dxf = PolygonWithHole().ToDxf();

        Assert.Equal(2, dxf.Split('\n').Count(l => l.Trim() == "LWPOLYLINE"));

        var back = DxfReader.Read(dxf, defaultSrid: 0);

        var polygon = Assert.Single(back);
        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(2, polygon.Geometries.Count);
        Assert.Equal(8, polygon.TotalNumberOfPoints);
    }
}
