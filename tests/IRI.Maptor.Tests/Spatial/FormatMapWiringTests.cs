using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.GeoParquet;
using IRI.Maptor.Core.Ogc.GML;
using IRI.Maptor.Core.Persistence.Export;
using IRI.Maptor.Core.Persistence.Import;
using IRI.Maptor.Core.Spatial.IO;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.IO.ProjJson;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// What the map import (GML, GeoParquet, GRD) and export (GeoParquet, SVG, EPS) rely on: the GML feature
/// reader, the GRD header, the elevation picture, PROJJSON for GeoParquet and the layer pictures. All data is
/// built here; files go to the temp folder and are removed.
/// </summary>
public class FormatMapWiringTests
{
    private const int Wgs84 = 4326;
    private const int Utm39N = 32639;

    private static string TempFile(string extension) => Path.Combine(Path.GetTempPath(), $"maptor-test-{Guid.NewGuid():N}{extension}");

    private static void Delete(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    // ------------------------------------------------------------------ GML feature collections

    [Fact]
    public void Gml_Gml32CollectionFromGdal_ReadsFeaturesAttributesAndAxisOrder()
    {
        // GDAL's GML 3.2 output: urn srsName, so EPSG:4326 coordinates are latitude first
        var gml = """
            <ogr:FeatureCollection xmlns:ogr="http://ogr.maptools.org/" xmlns:gml="http://www.opengis.net/gml/3.2">
              <gml:boundedBy><gml:Envelope srsName="urn:ogc:def:crs:EPSG::4326"><gml:lowerCorner>35 51</gml:lowerCorner><gml:upperCorner>36 52</gml:upperCorner></gml:Envelope></gml:boundedBy>
              <ogr:featureMember>
                <ogr:town gml:id="town.0">
                  <gml:boundedBy><gml:Envelope srsName="urn:ogc:def:crs:EPSG::4326"><gml:lowerCorner>35.7 51.4</gml:lowerCorner><gml:upperCorner>35.7 51.4</gml:upperCorner></gml:Envelope></gml:boundedBy>
                  <ogr:geometryProperty><gml:Point srsName="urn:ogc:def:crs:EPSG::4326" gml:id="town.geom.0"><gml:pos>35.7 51.4</gml:pos></gml:Point></ogr:geometryProperty>
                  <ogr:name>Tehran</ogr:name>
                  <ogr:population>9000000</ogr:population>
                </ogr:town>
              </ogr:featureMember>
              <ogr:featureMember>
                <ogr:town gml:id="town.1">
                  <ogr:geometryProperty><gml:LineString srsName="urn:ogc:def:crs:EPSG::4326"><gml:posList>35.0 51.0 35.5 51.5 36.0 51.0</gml:posList></gml:LineString></ogr:geometryProperty>
                  <ogr:name>road</ogr:name>
                </ogr:town>
              </ogr:featureMember>
            </ogr:FeatureCollection>
            """;

        var features = GmlFeatureReader.Parse(gml);

        Assert.Equal(2, features.Count);

        var point = features[0].TheGeometry;
        Assert.Equal(GeometryType.Point, point.Type);
        Assert.Equal(Wgs84, point.Srid);
        Assert.Equal(51.4, point.Points[0].X, 9);
        Assert.Equal(35.7, point.Points[0].Y, 9);
        Assert.Equal("Tehran", features[0].Attributes["name"]);
        Assert.Equal("9000000", features[0].Attributes["population"]);
        Assert.False(features[0].Attributes.ContainsKey("boundedBy"));

        Assert.Equal(GeometryType.LineString, features[1].TheGeometry.Type);
        Assert.Equal(3, features[1].TheGeometry.Points.Count);
        Assert.Equal(51.5, features[1].TheGeometry.Points[1].X, 9);
    }

    [Fact]
    public void Gml_Gml2FeatureMembersAndWfsMember_AreRead()
    {
        var gml2 = """
            <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs" xmlns:gml="http://www.opengis.net/gml" xmlns:app="http://example.com/app">
              <gml:featureMember>
                <app:parcel>
                  <app:the_geom><gml:Polygon srsName="EPSG:32639"><gml:outerBoundaryIs><gml:LinearRing><gml:coordinates>500000,3900000 500100,3900000 500100,3900100 500000,3900000</gml:coordinates></gml:LinearRing></gml:outerBoundaryIs></gml:Polygon></app:the_geom>
                  <app:code>A-1</app:code>
                </app:parcel>
              </gml:featureMember>
            </wfs:FeatureCollection>
            """;

        var wfs2 = """
            <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:app="http://example.com/app">
              <wfs:member><app:well><app:geom><gml:Point><gml:pos>500050 3900050</gml:pos></gml:Point></app:geom></app:well></wfs:member>
              <wfs:member><app:well><app:depth>12</app:depth></app:well></wfs:member>
            </wfs:FeatureCollection>
            """;

        var parcels = GmlFeatureReader.Parse(gml2);
        Assert.Single(parcels);
        Assert.Equal(Utm39N, parcels[0].TheGeometry.Srid);
        Assert.Equal(3, parcels[0].TheGeometry.Geometries[0].Points.Count);
        Assert.Equal("A-1", parcels[0].Attributes["code"]);

        // no srsName anywhere: the fallback SRID; a member without a geometry is left out
        var wells = GmlFeatureReader.Parse(wfs2, Utm39N);
        Assert.Single(wells);
        Assert.Equal(Utm39N, wells[0].TheGeometry.Srid);
        Assert.Equal(500050, wells[0].TheGeometry.Points[0].X, 9);
    }

    [Fact]
    public void Gml_GeometryWithoutSrsName_TakesTheFirstOneOfTheFile()
    {
        // only the first geometry names its CRS and the collection has no envelope: FindSrid says 32639, so the
        // file is added without the options dialog, and the second geometry used to come back with no SRID
        const string gml = """<c xmlns:gml="http://www.opengis.net/gml"><gml:featureMember><f><g><gml:Point srsName="http://www.opengis.net/gml/srs/epsg.xml#32639"><gml:coordinates>500000,3900000</gml:coordinates></gml:Point></g></f></gml:featureMember><gml:featureMember><f><g><gml:Point><gml:coordinates>500100,3900100</gml:coordinates></gml:Point></g></f></gml:featureMember></c>""";

        var features = GmlFeatureReader.Parse(gml);

        Assert.Equal(2, features.Count);
        Assert.All(features, f => Assert.Equal(Utm39N, f.TheGeometry.Srid));
        Assert.Equal(500100, features[1].TheGeometry.Points[0].X, 9);

        // a fallback the caller chose still wins over the first srsName
        var chosen = GmlFeatureReader.Parse(gml, 3857);
        Assert.Equal(Utm39N, chosen[0].TheGeometry.Srid);
        Assert.Equal(3857, chosen[1].TheGeometry.Srid);
    }

    [Fact]
    public void Gml_FindSrid_FromFirstSrsName()
    {
        var path = TempFile(".gml");

        try
        {
            File.WriteAllText(path, """<c xmlns:gml="http://www.opengis.net/gml"><gml:featureMember><f><g><gml:Point srsName="http://www.opengis.net/gml/srs/epsg.xml#32639"><gml:coordinates>1,2</gml:coordinates></gml:Point></g></f></gml:featureMember></c>""");

            Assert.Equal(Utm39N, GmlFeatureReader.FindSrid(path));
            Assert.True(ImportFormatDetector.CanAddWithoutOptions(DataSourceKind.GML, path));

            File.WriteAllText(path, """<c xmlns:gml="http://www.opengis.net/gml"><gml:featureMember><f><g><gml:Point><gml:coordinates>1,2</gml:coordinates></gml:Point></g></f></gml:featureMember></c>""");

            Assert.Equal(0, GmlFeatureReader.FindSrid(path));
            Assert.False(ImportFormatDetector.CanAddWithoutOptions(DataSourceKind.GML, path));
        }
        finally
        {
            Delete(path);
        }
    }

    // ------------------------------------------------------------------ import detection

    [Theory]
    [InlineData(".gml", DataSourceKind.GML)]
    [InlineData(".parquet", DataSourceKind.GeoParquet)]
    [InlineData(".geoparquet", DataSourceKind.GeoParquet)]
    [InlineData(".asc", DataSourceKind.Grd)]
    [InlineData(".grd", DataSourceKind.Grd)]
    public void Detector_NewExtensions(string extension, DataSourceKind expected)
    {
        Assert.Equal(expected, ImportFormatDetector.DetectFromFile("c:\\data\\file" + extension));
        Assert.Contains(expected, ImportFormatDetector.FileKinds);
    }

    [Fact]
    public void Detector_GeoParquetNeedsNoOptions_GrdAlwaysDoes()
    {
        Assert.True(ImportFormatDetector.CanAddWithoutOptions(DataSourceKind.GeoParquet, "c:\\data\\file.parquet"));
        Assert.False(ImportFormatDetector.CanAddWithoutOptions(DataSourceKind.Grd, "c:\\data\\file.asc"));
    }

    // ------------------------------------------------------------------ GRD header (A12) and picture

    private static string WriteGrid(string text)
    {
        var path = TempFile(".asc");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Grd_HeaderWithoutNoData_CentersAndCulture()
    {
        var current = Thread.CurrentThread.CurrentCulture;

        // a culture whose decimal separator is not a dot
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

        var path = WriteGrid("ncols 3\nnrows 2\nxllcenter 500000.5\nyllcenter 3900000.5\ncellsize 1.0\n1.5 2.5 3.5\n4.5 5.5\n6.5\n");

        try
        {
            var grid = new GRDFileFormat(path);

            Assert.Equal(3, grid.NumberOfColumns);
            Assert.Equal(2, grid.NumberOfRows);
            Assert.Equal(500000.0, grid.LowerLeftX, 9);
            Assert.Equal(3900000.0, grid.LowerLeftY, 9);
            Assert.Equal(-9999, grid.NoDataValue);
            // a row may be split over lines
            Assert.Equal(6.5, grid.Values[1, 2], 9);
            Assert.Equal(6, grid.ReadToDouble().Length);

            var header = GRDFileFormat.ReadHeaderOnly(path);
            Assert.Null(header.Values);
            Assert.Equal(3, header.NumberOfColumns);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = current;
            Delete(path);
        }
    }

    [Fact]
    public void Grd_DxDyAndNoData()
    {
        var path = WriteGrid("NCOLS 2\nNROWS 2\nXLLCORNER 0\nYLLCORNER 0\nDX 10\nDY 10\nNODATA_VALUE -1\n1 -1\n3 4\n");

        try
        {
            var grid = new GRDFileFormat(path);

            Assert.Equal(10, grid.CellSize);
            Assert.True(double.IsNaN(grid.Values[0, 1]));
            Assert.Equal(4, grid.Values[1, 1]);
        }
        finally
        {
            Delete(path);
        }
    }

    [Fact]
    public void ElevationPicture_NoDataIsTransparent_OthersOpaque()
    {
        // 4 x 4 cells of 100 m in UTM 39N, the top-left cell NoData
        var path = WriteGrid("ncols 4\nnrows 4\nxllcorner 500000\nyllcorner 3900000\ncellsize 100\nNODATA_value -9999\n-9999 10 20 30\n10 20 30 40\n20 30 40 50\n30 40 50 60\n");

        try
        {
            var grid = new GRDFileFormat(path);

            var picture = ElevationGridPicture.Create(grid, SrsBase.Create(Utm39N)!, maxSize: 64);

            Assert.True(picture.Width > 0 && picture.Height > 0);
            Assert.Equal(picture.Width * picture.Height * 4, picture.Bgra.Length);

            // top-left pixel: NoData cell; bottom-right pixel: a value
            Assert.Equal(0, picture.Bgra[3]);
            Assert.Equal(255, picture.Bgra[picture.Bgra.Length - 1]);

            // the extent is in Web Mercator, around 51° E
            var centre = MapProjects.WebMercatorToGeodeticWgs84(new Point((picture.WebMercatorExtent.XMin + picture.WebMercatorExtent.XMax) / 2, (picture.WebMercatorExtent.YMin + picture.WebMercatorExtent.YMax) / 2));
            Assert.InRange(centre.X, 50.9, 51.1);
        }
        finally
        {
            Delete(path);
        }
    }

    // ------------------------------------------------------------------ PROJJSON and GeoParquet CRS

    [Fact]
    public void ProjJson_Utm_IsProjectedCrsWithTransverseMercator()
    {
        var json = ProjJsonWriter.Write(SrsBase.Create(Utm39N)!);

        Assert.NotNull(json);

        using var document = JsonDocument.Parse(json!);
        var root = document.RootElement;

        Assert.Equal("ProjectedCRS", root.GetProperty("type").GetString());
        Assert.Equal(Utm39N, root.GetProperty("id").GetProperty("code").GetInt32());
        Assert.Equal(Wgs84, root.GetProperty("base_crs").GetProperty("id").GetProperty("code").GetInt32());

        var conversion = root.GetProperty("conversion");
        Assert.Equal(9807, conversion.GetProperty("method").GetProperty("id").GetProperty("code").GetInt32());

        var parameters = conversion.GetProperty("parameters").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetProperty("code").GetInt32(), p => p.GetProperty("value").GetDouble());

        Assert.Equal(51, parameters[8802]);
        Assert.Equal(0.9996, parameters[8805], 9);
        Assert.Equal(500000, parameters[8806]);
    }

    [Fact]
    public void ProjJson_WebMercatorAndGeographic()
    {
        using var webMercator = JsonDocument.Parse(ProjJsonWriter.Write(SrsBases.WebMercator)!);
        Assert.Equal(3857, webMercator.RootElement.GetProperty("id").GetProperty("code").GetInt32());
        Assert.Equal(1024, webMercator.RootElement.GetProperty("conversion").GetProperty("method").GetProperty("id").GetProperty("code").GetInt32());

        using var geographic = JsonDocument.Parse(ProjJsonWriter.Write(SrsBases.GeodeticWgs84)!);
        Assert.Equal("GeographicCRS", geographic.RootElement.GetProperty("type").GetString());
        Assert.Equal("east", geographic.RootElement.GetProperty("coordinate_system").GetProperty("axis")[0].GetProperty("direction").GetString());
    }

    private static List<Feature<Point>> UtmFeatures() => new()
    {
        new(Geometry<Point>.Create(500000.5, 3900000.25, Utm39N), new Dictionary<string, object> { ["name"] = "a" }),
        new(Geometry<Point>.Create(500100, 3900100, Utm39N), new Dictionary<string, object> { ["name"] = "b" }),
    };

    [Fact]
    public async Task GeoParquet_ProjectedCrs_IsWrittenAsProjJsonAndReadBack()
    {
        var path = TempFile(".parquet");

        try
        {
            await GeoParquetWriter.WriteFeaturesAsync(path, UtmFeatures());

            var read = GeoParquetReader.ReadFeatures(path).ToList();

            Assert.Equal(2, read.Count);
            Assert.Equal(Utm39N, read[0].TheGeometry.Srid);
            Assert.Equal(500000.5, read[0].TheGeometry.Points[0].X, 9);

            // the metadata holds an object, not the text "EPSG:32639"
            var text = File.ReadAllBytes(path);
            var content = System.Text.Encoding.UTF8.GetString(text);
            Assert.Contains("\"ProjectedCRS\"", content);
        }
        finally
        {
            Delete(path);
        }
    }

    // ------------------------------------------------------------------ layer export

    [Fact]
    public async Task Exporter_GeoParquet_InChosenSrs()
    {
        var path = TempFile(".parquet");

        try
        {
            var set = FeatureSet<Point>.Create("towns", UtmFeatures());

            await FeatureSetExporter.ExportAsync(set, path, DataSourceKind.GeoParquet, SrsBases.GeodeticWgs84);

            var read = GeoParquetReader.ReadFeatures(path).ToList();

            Assert.Equal(2, read.Count);
            Assert.Equal(Wgs84, read[0].TheGeometry.Srid);
            Assert.InRange(read[0].TheGeometry.Points[0].X, 50.9, 51.1);
        }
        finally
        {
            Delete(path);
        }
    }

    private static List<Feature<Point>> PictureFeatures()
    {
        var outer = Geometry<Point>.Create(new List<Point> { new(0, 0), new(100, 0), new(100, 50), new(0, 50) }, GeometryType.LineString, 0);
        var hole = Geometry<Point>.Create(new List<Point> { new(40, 20), new(60, 20), new(60, 30), new(40, 30) }, GeometryType.LineString, 0);
        var polygon = Geometry<Point>.Create(new List<Geometry<Point>> { outer, hole }, GeometryType.Polygon, 0);

        return new()
        {
            new(polygon, new Dictionary<string, object> { ["name with space"] = "x" }),
            // the northern-most point
            new(Geometry<Point>.Create(50, 50, 0), new Dictionary<string, object>()),
        };
    }

    [Fact]
    public void Svg_LayerPicture_FitsWidthNorthUpHolesAndOpacity()
    {
        var options = new Core.Spatial.IO.Svg.SvgOptions
        {
            FillColor = new RgbColor(255, 0, 0, 128),
            StrokeColor = new RgbColor(0, 0, 0),
            CoordinatePrecision = 2,
        };

        var svg = Core.Spatial.IO.Svg.SvgWriter.WriteFeatures(PictureFeatures(), options, width: 1000, margin: 10);

        var document = System.Xml.Linq.XDocument.Parse(svg);
        var root = document.Root!;

        Assert.Equal("1000.00", root.Attribute("width")!.Value);
        // 100 x 50 extent in 980 px between the margins: 490 px high, plus the margins
        Assert.Equal("510.00", root.Attribute("height")!.Value);

        var path = root.Elements().First(e => e.Name.LocalName == "path");
        Assert.Equal("evenodd", path.Attribute("fill-rule")!.Value);
        Assert.Equal("#FF0000", path.Attribute("fill")!.Value);
        Assert.Equal("0.502", path.Attribute("fill-opacity")!.Value);

        // the northern-most point is at the top of the picture
        var circle = root.Elements().First(e => e.Name.LocalName == "circle");
        Assert.Equal("10.00", circle.Attribute("cy")!.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Eps_WrittenGeometries_ReadBackWithTheirTypes(bool filled)
    {
        // a point is written as a circle ("x y r 0 360 arc"), which the reader used to skip: points were lost
        var options = filled
            ? new Core.Spatial.IO.Eps.EpsOptions(new RgbColor(0, 0, 0), new RgbColor(255, 128, 0))
            : new Core.Spatial.IO.Eps.EpsOptions();

        var point = Geometry<Point>.Create(120.5, 80.25, 0);
        var line = Geometry<Point>.Create(new List<Point> { new(10, 10), new(60, 40), new(90, 10) }, GeometryType.LineString, 0);
        var ring = Geometry<Point>.Create(new List<Point> { new(200, 200), new(260, 200), new(260, 250), new(200, 250) }, GeometryType.LineString, 0);
        var polygon = Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, 0);
        var all = Geometry<Point>.Create(new List<Geometry<Point>> { point, line, polygon }, GeometryType.GeometryCollection, 0);

        var back = Core.Spatial.IO.Eps.EpsReader.Read(Core.Spatial.IO.Eps.EpsWriter.Write(all, options));

        Assert.Equal(GeometryType.GeometryCollection, back.Type);
        Assert.Equal(new[] { GeometryType.Point, GeometryType.LineString, GeometryType.Polygon }, back.Geometries.Select(g => g.Type).ToArray());
        Assert.Equal(120.5, back.Geometries[0].Points[0].X, 6);
        Assert.Equal(80.25, back.Geometries[0].Points[0].Y, 6);
        // lines and rings used to come back empty: the reader cleared the list it had just given to the geometry
        Assert.Equal(3, back.Geometries[1].Points.Count);
        Assert.Equal(60, back.Geometries[1].Points[1].X, 6);

        // the ring is not closed with a copy of its first point
        Assert.Equal(4, back.Geometries[2].TotalNumberOfPoints);
        Assert.Equal(250, back.Geometries[2].Geometries[0].Points[3].Y, 6);

        // a point alone comes back as a point, not as an empty geometry
        var alone = Core.Spatial.IO.Eps.EpsReader.Read(Core.Spatial.IO.Eps.EpsWriter.Write(point, options));
        Assert.Equal(GeometryType.Point, alone.Type);
        Assert.Equal(120.5, alone.Points[0].X, 6);
    }

    [Fact]
    public void Eps_LayerPicture_BoundingBoxFillThenStrokeInvariantColours()
    {
        var current = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

        try
        {
            var options = new Core.Spatial.IO.Eps.EpsOptions(new RgbColor(0, 0, 0), new RgbColor(255, 128, 0));

            var eps = Core.Spatial.IO.Eps.EpsWriter.WriteFeatures(PictureFeatures(), options, width: 540, margin: 18);

            // 504 pt between the margins, so 252 pt high plus the margins
            Assert.Contains("%%BoundingBox: 0 0 540 288", eps);
            Assert.Contains("1.000000 0.501961 0.000000 setrgbcolor", eps);
            Assert.Contains("eofill", eps);
            // the fill is wrapped so the outline is still there to stroke
            Assert.Contains("gsave\n1.000000", eps.Replace("\r\n", "\n"));
            Assert.Contains("0 360 arc", eps);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = current;
        }
    }

    [Fact]
    public async Task Exporter_SvgAndEps_WriteFiles()
    {
        var svg = TempFile(".svg");
        var eps = TempFile(".eps");

        try
        {
            var set = FeatureSet<Point>.Create("towns", UtmFeatures());
            var style = new PictureStyle { FillColor = new RgbColor(0, 128, 255, 100), StrokeWidth = 2 };

            await FeatureSetExporter.ExportAsync(set, svg, DataSourceKind.Svg, SrsBases.WebMercator, style: style);
            await FeatureSetExporter.ExportAsync(set, eps, DataSourceKind.Eps, SrsBases.WebMercator, style: style);

            Assert.Equal(2, System.Xml.Linq.XDocument.Load(svg).Root!.Elements().Count());
            Assert.StartsWith("%!PS-Adobe-3.0 EPSF-3.0", File.ReadAllText(eps));
        }
        finally
        {
            Delete(svg);
            Delete(eps);
        }
    }
}
