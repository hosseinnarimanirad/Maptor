using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Ogc.Kml;
using IRI.Maptor.Core.Spatial.GeoJsonFormat;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// Reading problems found with files from other software (docs/spatial-formats/io-check-2026-11-30.md):
/// GeoJSON polygons with Z, DXF POLYLINE entities, KML attributes and KMZ archives with linked documents.
/// All data is built here; no files are read from the repository.
/// </summary>
public class FormatReadTests
{
    private const int Wgs84 = 4326;

    // ------------------------------------------------------------------ GeoJSON with Z

    private static Feature<Point> ReadGeoJsonFeature(string geometryJson)
    {
        var set = GeoJsonFeatureSet.Parse("{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"properties\":{\"name\":\"a\"},\"geometry\":" + geometryJson + "}]}");

        return set.Features[0].AsFeature(isLongitudeFirst: true);
    }

    [Fact]
    public void GeoJson_PolygonWithZ_IsReadAs2D()
    {
        var feature = ReadGeoJsonFeature("{\"type\":\"Polygon\",\"coordinates\":[[[0,0,5],[10,0,5],[10,10,5],[0,10,5],[0,0,5]],[[2,2,5],[2,8,5],[8,8,5],[8,2,5],[2,2,5]]]}");

        Assert.Equal(GeometryType.Polygon, feature.TheGeometry.Type);
        Assert.Equal(2, feature.TheGeometry.Geometries.Count);
        Assert.Equal(8, feature.TheGeometry.TotalNumberOfPoints);
    }

    [Fact]
    public void GeoJson_MultiGeometriesWithZ_AreReadAs2D()
    {
        var multiPolygon = ReadGeoJsonFeature("{\"type\":\"MultiPolygon\",\"coordinates\":[[[[0,0,1],[4,0,1],[4,4,1],[0,4,1],[0,0,1]]],[[[10,10,2],[14,10,2],[14,14,2],[10,14,2],[10,10,2]]]]}");
        var multiLine = ReadGeoJsonFeature("{\"type\":\"MultiLineString\",\"coordinates\":[[[0,0,1],[1,1,2]],[[2,2,3],[3,3,4],[4,4,5]]]}");

        Assert.Equal(GeometryType.MultiPolygon, multiPolygon.TheGeometry.Type);
        Assert.Equal(8, multiPolygon.TheGeometry.TotalNumberOfPoints);
        Assert.Equal(GeometryType.MultiLineString, multiLine.TheGeometry.Type);
        Assert.Equal(5, multiLine.TheGeometry.TotalNumberOfPoints);
    }

    [Fact]
    public void GeoJson_PointAndLineWithZ_StillRead()
    {
        Assert.Equal(1, ReadGeoJsonFeature("{\"type\":\"Point\",\"coordinates\":[51.4,35.7,1200]}").TheGeometry.TotalNumberOfPoints);
        Assert.Equal(3, ReadGeoJsonFeature("{\"type\":\"LineString\",\"coordinates\":[[0,0,1],[1,1,2],[2,0,3]]}").TheGeometry.TotalNumberOfPoints);
    }

    [Fact]
    public void GeoJson_PolygonWithZ_TransformsToWebMercator()
    {
        var set = GeoJsonFeatureSet.Parse("{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"properties\":{},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[[[0,0,5],[10,0,5],[10,10,5],[0,10,5],[0,0,5]]]}}]}");

        var mercator = set.Features[0].Geometry.TransformToWeMercator();

        Assert.Equal(GeometryType.Polygon, mercator.Type);
        Assert.Equal(4, mercator.TotalNumberOfPoints);
    }

    // ------------------------------------------------------------------ DXF POLYLINE / VERTEX / SEQEND

    private static IEnumerable<string> OldPolyline(string layer, bool closed, bool endsWithLayer, params (double X, double Y)[] vertices)
    {
        var lines = new List<string> { "0", "POLYLINE", "8", layer, "66", "1", "70", closed ? "1" : "0" };

        foreach (var (x, y) in vertices)
            lines.AddRange(new[] { "0", "VERTEX", "8", layer, "10", x.ToString(System.Globalization.CultureInfo.InvariantCulture), "20", y.ToString(System.Globalization.CultureInfo.InvariantCulture) });

        // SEQEND with the layer as its last pair, as AutoCAD and ezdxf write it
        lines.AddRange(endsWithLayer ? new[] { "0", "SEQEND", "5", "2E", "8", layer } : new[] { "0", "SEQEND" });

        return lines;
    }

    private static string Dxf(params IEnumerable<string>[] entities)
        => string.Join("\n", new[] { "0", "SECTION", "2", "ENTITIES" }.Concat(entities.SelectMany(e => e)).Concat(new[] { "0", "ENDSEC", "0", "EOF" }));

    [Theory]
    [InlineData("0", true)]
    [InlineData("0", false)]
    [InlineData("ROADS", true)]
    [InlineData("ROADS", false)]
    public void Dxf_OldPolyline_KeepsEveryVertex(string layer, bool endsWithLayer)
    {
        var dxf = Dxf(OldPolyline(layer, closed: false, endsWithLayer, (100, 200), (101, 201), (102, 202), (103, 203)));

        var line = Assert.Single(DxfReader.Read(dxf, defaultSrid: 32639));

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(new[] { 100d, 101d, 102d, 103d }, line.Points.Select(p => p.X));
        Assert.Equal(new[] { 200d, 201d, 202d, 203d }, line.Points.Select(p => p.Y));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("ROADS")]
    public void Dxf_EntityAfterAnOldPolyline_IsNotLost(string layer)
    {
        var dxf = Dxf(
            OldPolyline(layer, false, true, (0, 0), (1, 1)),
            OldPolyline(layer, false, true, (10, 10), (11, 11), (12, 12)),
            new[] { "0", "LINE", "8", layer, "10", "50", "20", "50", "11", "60", "21", "60" },
            new[] { "0", "POINT", "8", layer, "10", "7", "20", "8" });

        var features = DxfReader.ReadFeatures(dxf, defaultSrid: 32639);

        Assert.Equal(new[] { "POLYLINE", "POLYLINE", "LINE", "POINT" }, features.Select(f => f.EntityType));
        Assert.Equal(new[] { 2, 3, 2, 1 }, features.Select(f => f.Geometry.TotalNumberOfPoints));
        Assert.All(features, f => Assert.Equal(layer, f.DxfLayerName));
    }

    [Fact]
    public void Dxf_ClosedOldPolyline_IsAPolygonWithAllItsVertices()
    {
        var dxf = Dxf(OldPolyline("0", closed: true, endsWithLayer: true, (0, 0), (10, 0), (10, 10), (0, 10)));

        var polygon = Assert.Single(DxfReader.Read(dxf, defaultSrid: 32639));

        Assert.Equal(GeometryType.Polygon, polygon.Type);
        Assert.Equal(4, polygon.TotalNumberOfPoints);
    }

    [Fact]
    public void Dxf_LwPolylineOnLayerZero_StillReads()
    {
        var dxf = Dxf(
            new[] { "0", "LWPOLYLINE", "8", "0", "90", "3", "70", "0", "10", "1", "20", "1", "10", "2", "20", "2", "10", "3", "20", "1" },
            new[] { "0", "LWPOLYLINE", "8", "0", "90", "2", "70", "0", "10", "5", "20", "5", "10", "6", "20", "6" });

        var lines = DxfReader.Read(dxf, defaultSrid: 32639);

        Assert.Equal(new[] { 3, 2 }, lines.Select(l => l.TotalNumberOfPoints));
    }

    // ------------------------------------------------------------------ KML attributes

    private static List<KmlFeature> TwoFeatures() =>
    [
        new KmlFeature
        {
            Name = "first place",
            Geometry = Geometry<Point>.Create(51.4, 35.7, Wgs84),
            Attributes = new Dictionary<string, string> { ["kind"] = "school", ["note"] = "two words" },
        },
        new KmlFeature
        {
            Name = "second place",
            Geometry = Geometry<Point>.Create(51.5, 35.8, Wgs84),
            Attributes = new Dictionary<string, string> { ["kind"] = "park", ["height"] = "12.5" },
        },
    ];

    [Fact]
    public void Kml_Writer_DeclaresTheAttributesInASchema()
    {
        var kml = KmlWriter.ToKml(TwoFeatures(), "doc");

        var document = XDocument.Parse(kml);
        XNamespace ns = document.Root!.Name.Namespace;

        var schema = Assert.Single(document.Descendants(ns + "Schema"));
        var id = schema.Attribute("id")!.Value;

        // one field per attribute name, each declared once
        Assert.Equal(new[] { "kind", "note", "height" }, schema.Elements(ns + "SimpleField").Select(f => f.Attribute("name")!.Value));

        // every SchemaData points at it, and the Schema comes before the placemarks
        Assert.All(document.Descendants(ns + "SchemaData"), d => Assert.Equal("#" + id, d.Attribute("schemaUrl")!.Value));
        Assert.True(schema.ElementsAfterSelf(ns + "Placemark").Count() == 2);
    }

    [Fact]
    public void Kml_Writer_WithoutAttributes_WritesNoSchema()
    {
        var features = new List<KmlFeature> { new KmlFeature { Name = "a", Geometry = Geometry<Point>.Create(1, 2, Wgs84) } };

        var document = XDocument.Parse(KmlWriter.ToKml(features, "doc"));

        Assert.Empty(document.Descendants().Where(e => e.Name.LocalName == "Schema"));
    }

    [Fact]
    public void Kml_Reader_ReadsWhatTheWriterWrites()
    {
        var back = KmlReader.ParseFeatures(KmlWriter.ToKml(TwoFeatures(), "doc"));

        Assert.Equal(2, back.Count);
        Assert.Equal("first place", back[0].Name);
        Assert.Equal("school", back[0].Attributes["kind"]);
        Assert.Equal("two words", back[0].Attributes["note"]);
        Assert.Equal("12.5", back[1].Attributes["height"]);
        Assert.False(back[1].Attributes.ContainsKey("note"));
    }

    private static string KmlWith(string extendedData) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><kml xmlns=\"http://www.opengis.net/kml/2.2\"><Document>" +
        "<Placemark><name>p</name><ExtendedData>" + extendedData + "</ExtendedData><Point><coordinates>51.4,35.7</coordinates></Point></Placemark>" +
        "</Document></kml>";

    [Fact]
    public void Kml_Reader_StillReadsFilesWrittenWithoutASchema()
    {
        // what the writer produced before the Schema was added
        var back = KmlReader.ParseFeatures(KmlWith("<SchemaData><SimpleData name=\"kind\">school</SimpleData></SchemaData>"));

        Assert.Equal("school", Assert.Single(back).Attributes["kind"]);
    }

    [Fact]
    public void Kml_Reader_ReadsUntypedDataElements()
    {
        // the form Google Earth writes
        var back = KmlReader.ParseFeatures(KmlWith("<Data name=\"kind\"><value>school</value></Data><Data name=\"empty\"/>"));

        var attributes = Assert.Single(back).Attributes;
        Assert.Equal("school", attributes["kind"]);
        Assert.Equal(string.Empty, attributes["empty"]);
    }

    // ------------------------------------------------------------------ KMZ with linked documents

    private static string PointDocument(string name, double x, double y, string extra = "") =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><kml xmlns=\"http://www.opengis.net/kml/2.2\"><Document>" + extra +
        $"<Placemark><name>{name}</name><Point><coordinates>{x.ToString(System.Globalization.CultureInfo.InvariantCulture)},{y.ToString(System.Globalization.CultureInfo.InvariantCulture)}</coordinates></Point></Placemark>" +
        "</Document></kml>";

    private static string LinksDocument(params string[] hrefs) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><kml xmlns=\"http://www.opengis.net/kml/2.2\"><Document>" +
        string.Concat(hrefs.Select(h => $"<NetworkLink><name>l</name><Link><href>{h}</href></Link></NetworkLink>")) +
        "</Document></kml>";

    private static List<KmlFeature> ReadKmz(params (string Name, string Text)[] entries)
    {
        var path = Path.Combine(Path.GetTempPath(), $"maptor-test-{Guid.NewGuid():N}.kmz");
        try
        {
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var (name, text) in entries)
                {
                    using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                    writer.Write(text);
                }
            }

            return KmzReader.ReadFeaturesFromFile(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Kmz_SingleDocument_ReadsAsBefore()
    {
        var features = ReadKmz(("doc.kml", PointDocument("only", 1, 2)));

        Assert.Equal("only", Assert.Single(features).Name);
    }

    [Fact]
    public void Kmz_DocumentsLinkedFromDocKml_AreRead()
    {
        var features = ReadKmz(
            ("doc.kml", LinksDocument("layers/a.kml", "layers/b.kml")),
            ("layers/a.kml", PointDocument("a", 1, 2)),
            ("layers/b.kml", PointDocument("b", 3, 4)));

        Assert.Equal(new[] { "a", "b" }, features.Select(f => f.Name));
    }

    [Fact]
    public void Kmz_MainDocumentKeepsItsOwnFeatures_AndLinksAreFollowedOnce()
    {
        var features = ReadKmz(
            // the main document has a feature of its own and links twice to the same file
            ("doc.kml", PointDocument("main", 0, 0, "<NetworkLink><Link><href>sub/a.kml</href></Link></NetworkLink><NetworkLink><Link><href>sub/a.kml</href></Link></NetworkLink>")),
            // a links back to the main document and on to b, relative to its own folder
            ("sub/a.kml", PointDocument("a", 1, 1, "<NetworkLink><Link><href>../doc.kml</href></Link></NetworkLink><NetworkLink><Link><href>b.kml</href></Link></NetworkLink>")),
            ("sub/b.kml", PointDocument("b", 2, 2)));

        Assert.Equal(new[] { "main", "a", "b" }, features.Select(f => f.Name));
    }

    [Fact]
    public void Kmz_LinksOutsideTheArchive_AndBrokenLinkedDocuments_AreSkipped()
    {
        var features = ReadKmz(
            ("doc.kml", PointDocument("main", 0, 0, string.Concat(new[] { "https://example.com/x.kml", "missing.kml", "../outside.kml", "broken.kml", "photo.png", "good.kml" }
                .Select(h => $"<NetworkLink><Link><href>{h}</href></Link></NetworkLink>")))),
            ("broken.kml", "this is not xml"),
            ("photo.png", "not a document"),
            ("good.kml", PointDocument("good", 5, 5)));

        Assert.Equal(new[] { "main", "good" }, features.Select(f => f.Name));
    }

    [Fact]
    public void Kmz_WithoutAnyKml_StillThrows()
    {
        Assert.Throws<InvalidOperationException>(() => ReadKmz(("readme.txt", "nothing here")));
    }
}
