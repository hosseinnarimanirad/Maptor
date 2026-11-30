using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Ogc.GML;
using IRI.Maptor.Core.Persistence.Export;
using IRI.Maptor.Core.Spatial.IO.Gpx;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.FormatData;

/// <summary>One importable format of the sample town: the files written for it (one per layer where the format takes one geometry type).</summary>
public sealed record SampleFileSet(string Label, DataSourceKind Kind, IReadOnlyList<string> Paths)
{
    public override string ToString() => Label;
}

/// <summary>
/// Writes <see cref="SampleTownData"/> to every format the map can add, in a temp folder: with Maptor's own writers
/// where it has them (FeatureSetExporter, the GPX writer), and as plain text for CSV, GML and the elevation grid.
/// </summary>
public static class SampleTownFiles
{
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "maptor-gallery-formats");

    public static async Task<List<SampleFileSet>> WriteAllAsync()
    {
        Directory.CreateDirectory(Folder);

        var result = new List<SampleFileSet>();

        // the layer export formats, one file per layer
        foreach (var (label, kind, extension) in new[]
                 {
                     ("Shapefile", DataSourceKind.Shapefile, ".shp"),
                     ("GeoJSON", DataSourceKind.GeoJson, ".geojson"),
                     ("TopoJSON", DataSourceKind.TopoJson, ".topojson"),
                     ("Esri JSON", DataSourceKind.EsriJson, ".json"),
                     ("KML", DataSourceKind.Kml, ".kml"),
                     ("KMZ", DataSourceKind.Kmz, ".kmz"),
                     ("DXF", DataSourceKind.Dxf, ".dxf"),
                     ("GeoParquet", DataSourceKind.GeoParquet, ".parquet"),
                 })
        {
            var paths = new List<string>();

            foreach (var layer in SampleTownData.LayerNames)
            {
                var path = Path.Combine(Folder, $"{layer}_{label.Replace(" ", "")}{extension}");

                await FeatureSetExporter.ExportAsync(SampleTownData.Create(layer), path, kind, SrsBases.GeodeticWgs84);

                paths.Add(path);
            }

            result.Add(new SampleFileSet(label, kind, paths));
        }

        result.Add(new SampleFileSet("GML", DataSourceKind.GML, SampleTownData.LayerNames.Select(WriteGml).ToList()));

        result.Add(new SampleFileSet("GPX", DataSourceKind.Gpx, [WriteGpx()]));

        result.Add(new SampleFileSet("CSV", DataSourceKind.Csv, [WriteCsv()]));

        var grid = Path.Combine(Folder, "elevation.asc");
        await File.WriteAllTextAsync(grid, SampleTownData.ElevationGridText());
        result.Add(new SampleFileSet("Elevation grid (Esri ASCII)", DataSourceKind.Grd, [grid]));

        return result;
    }

    /// <summary>A GML 3.2 feature collection: Maptor writes single GML geometries, the collection around them is plain XML.</summary>
    private static string WriteGml(string layer)
    {
        XNamespace gml = "http://www.opengis.net/gml/3.2";
        XNamespace app = "http://example.com/sample-town";

        var collection = new XElement(app + "FeatureCollection",
            new XAttribute(XNamespace.Xmlns + "gml", gml.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "app", app.NamespaceName));

        foreach (var feature in SampleTownData.Create(layer).Features)
        {
            // AsGml3 names the CRS (srsName), so the map needs no options dialog
            var geometry = XElement.Parse(Gml3Writer.AsGml3(feature.TheGeometry, includeSrid: true));

            var element = new XElement(app + layer, new XElement(app + "geometry", geometry));

            foreach (var attribute in feature.Attributes)
                element.Add(new XElement(app + attribute.Key, attribute.Value?.ToString()));

            collection.Add(new XElement(gml + "featureMember", element));
        }

        var path = Path.Combine(Folder, $"{layer}_GML.gml");
        new XDocument(collection).Save(path);
        return path;
    }

    private static string WriteGpx()
    {
        var path = Path.Combine(Folder, "towns_and_roads.gpx");

        // waypoints and tracks: GPX has no polygons
        var features = SampleTownData.Create(SampleTownData.TownsLayer).Features
            .Concat(SampleTownData.Create(SampleTownData.RoadsLayer).Features);

        GpxFormat.WriteFromFeatures(path, features, p => p);

        return path;
    }

    private static string WriteCsv()
    {
        var path = Path.Combine(Folder, "towns.csv");

        // the coordinates first, as the CSV reader takes them
        var text = new StringBuilder("lon,lat,name,kind\n");

        foreach (var feature in SampleTownData.Create(SampleTownData.TownsLayer).Features)
        {
            var p = feature.TheGeometry.Points[0];
            text.Append(FormattableString.Invariant($"{p.X},{p.Y},{feature.Attributes["name"]},{feature.Attributes["kind"]}\n"));
        }

        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));

        return path;
    }
}
