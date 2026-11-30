using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Ogc.Kml;
using IRI.Maptor.Core.Persistence.Export;
using IRI.Maptor.Core.Spatial.IO.Gpx;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// E5 (.prj parameters), E4 (GPX multi-part lines and multi-points) and E2 (plain attribute values on export) of
/// docs/future-improvements/format-export-fixes.md. All data is built here; files go to the temp folder.
/// </summary>
public class ExportFixesTests
{
    private const int Wgs84 = 4326;

    private static string TempFile(string extension) => Path.Combine(Path.GetTempPath(), $"maptor-test-{Guid.NewGuid():N}{extension}");

    private static void Delete(params string[] paths)
    {
        foreach (var path in paths)
        {
            foreach (var file in Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ".*"))
                File.Delete(file);
        }
    }

    // ------------------------------------------------------------------ E5: .prj parameters

    private static MapProjectionBase RoundTrip(SrsBase srs)
        => (MapProjectionBase)EsriPrjFile.Parse(srs.AsEsriCrsWkt()).AsMapProjection();

    [Fact]
    public void Prj_TransverseMercator_KeepsLatitudeOfOrigin()
    {
        var tm = new TransverseMercator(Ellipsoids.WGS84, centralMeridian: 45, latitudeOfOrigin: 30, falseEasting: 400000, falseNorthing: 100000, scaleFactor: 0.9999);

        var back = RoundTrip(tm);

        Assert.Equal(30, back.LatitudeOfOrigin, 9);
        Assert.Equal(0.9999, back.ScaleFactor, 9);
        Assert.Equal(45, back.CentralMeridian, 9);
    }

    [Fact]
    public void Prj_LambertConformalConic_KeepsLatitudeOfOriginAndScale()
    {
        var lcc = new LambertConformalConic2P(Ellipsoids.WGS84, standardParallel1: 30, standardParallel2: 40, centralMeridian: 54, latitudeOfOrigin: 25, falseEasting: 2000000, falseNorthing: 0, scaleFactor: 1);

        var back = RoundTrip(lcc);

        // both used to be written as the second standard parallel (40)
        Assert.Equal(25, back.LatitudeOfOrigin, 9);
        Assert.Equal(1, back.ScaleFactor, 9);
        Assert.Equal(30, back.StandardParallel1, 9);
        Assert.Equal(40, back.StandardParallel2, 9);
    }

    // ------------------------------------------------------------------ E4: GPX

    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Wgs84);

    [Fact]
    public void Gpx_MultiLineIsOneTrackWithASegmentPerPart_MultiPointIsWaypoints()
    {
        var road = Geometry<Point>.Create([Line((51.0, 35.0), (51.1, 35.1)), Line((51.2, 35.2), (51.3, 35.3), (51.4, 35.3))], GeometryType.MultiLineString, Wgs84);
        var wells = Geometry<Point>.Create([Geometry<Point>.Create(51.5, 35.5, Wgs84), Geometry<Point>.Create(51.6, 35.6, Wgs84)], GeometryType.MultiPoint, Wgs84);
        var lane = Line((50.0, 34.0), (50.1, 34.1));

        var features = new List<Feature<Point>>
        {
            new(road, new Dictionary<string, object> { ["name"] = "road" }),
            new(wells, new Dictionary<string, object> { ["name"] = "well" }),
            new(lane, new Dictionary<string, object> { ["name"] = "lane" }),
        };

        var path = TempFile(".gpx");

        try
        {
            GpxFormat.WriteFromFeatures(path, features, p => p);

            var tracks = GpxFormat.GetTracks(path);
            Assert.Equal(2, tracks.Count);

            var roadTrack = tracks.Single(t => t.Name == "road");
            Assert.Equal(2, roadTrack.Segments.Count);
            Assert.Equal(3, roadTrack.Segments[1].TrackPoints.Count);

            // a single line is written as before: one segment
            Assert.Single(tracks.Single(t => t.Name == "lane").Segments);

            var waypoints = GpxFormat.GetWaypoints(path);
            Assert.Equal(2, waypoints.Count);
            Assert.All(waypoints, w => Assert.Equal("well", w.Name));
        }
        finally
        {
            Delete(path);
        }
    }

    // ------------------------------------------------------------------ E2: plain values on export

    private const string StyledKml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <kml xmlns="http://www.opengis.net/kml/2.2"><Document>
          <Placemark><name>yard</name>
            <Style><LineStyle><color>ff0000ff</color><width>3</width></LineStyle></Style>
            <LineString><coordinates>51.30,35.70,0 51.31,35.71,0</coordinates></LineString>
          </Placemark>
        </Document></kml>
        """;

    private static FeatureSet<Point> StyledKmlFeatures()
    {
        var features = KmlReader.ParseFeatures(StyledKml).ToFeatures();

        // a number JSON cannot write
        features[0].Attributes["ratio"] = double.NaN;
        features[0].Attributes["limit"] = double.PositiveInfinity;
        features[0].Attributes["count"] = 7;

        var set = FeatureSet<Point>.Create("yards", features);
        set.Srid = Wgs84;
        return set;
    }

    [Theory]
    [InlineData(DataSourceKind.GeoJson, ".geojson")]
    [InlineData(DataSourceKind.TopoJson, ".topojson")]
    [InlineData(DataSourceKind.EsriJson, ".json")]
    [InlineData(DataSourceKind.GeoParquet, ".parquet")]
    // no shapefile case: the dBASE writer needs the Windows code pages, which this test host does not register
    public async Task Export_KmlFeaturesWithStyleAndNaN_WritesPlainValues(DataSourceKind kind, string extension)
    {
        var set = StyledKmlFeatures();
        var path = TempFile(extension);

        try
        {
            // threw "object cycle" (the style holds XML elements) or "infinity" before
            await FeatureSetExporter.ExportAsync(set, path, kind, SrsBases.GeodeticWgs84);

            Assert.True(new FileInfo(path).Length > 0);

            if (kind is DataSourceKind.GeoJson or DataSourceKind.EsriJson or DataSourceKind.TopoJson)
            {
                var text = File.ReadAllText(path);
                Assert.Contains("yard", text);
                Assert.DoesNotContain("KmlStyleMetadata", text);
            }

            // the layer's own features keep everything
            Assert.True(set.Features[0].Attributes.ContainsKey(KmlAttributeKeys.StyleMetadata));
            Assert.True(double.IsNaN((double)set.Features[0].Attributes["ratio"]));
        }
        finally
        {
            Delete(path);
        }
    }

    [Fact]
    public async Task Export_Kml_StillWritesTheStyle()
    {
        var path = TempFile(".kml");

        try
        {
            await FeatureSetExporter.ExportAsync(StyledKmlFeatures(), path, DataSourceKind.Kml, SrsBases.GeodeticWgs84);

            var kml = XDocument.Load(path);
            Assert.Contains(kml.Descendants(), e => e.Name.LocalName == "LineStyle");
        }
        finally
        {
            Delete(path);
        }
    }

    [Fact]
    public void PlainValues_KeepsDataLeavesOutObjectsAndEmptiesNonFiniteNumbers()
    {
        var feature = new Feature<Point>(Geometry<Point>.Create(1, 2, Wgs84), new Dictionary<string, object>
        {
            ["text"] = "a",
            ["whole"] = 3,
            ["real"] = 2.5,
            ["date"] = new DateTime(2026, 11, 30),
            ["flag"] = true,
            ["empty"] = null!,
            ["nan"] = double.NaN,
            ["element"] = new XElement("x"),
            ["list"] = new List<int> { 1 },
        }) { Id = 9 };

        var plain = ExportAttributes.WithPlainValues(feature);

        Assert.Equal(9, plain.Id);
        Assert.Equal(new[] { "text", "whole", "real", "date", "flag", "empty", "nan" }, plain.Attributes.Keys);
        Assert.Null(plain.Attributes["nan"]);
        Assert.Equal(9, feature.Attributes.Count);
    }
}
