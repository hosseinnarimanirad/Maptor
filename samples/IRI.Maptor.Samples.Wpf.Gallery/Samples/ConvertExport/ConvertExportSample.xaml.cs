using System;
using System.Linq;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Models;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Persistence.Export;
using IRI.Maptor.Core.Persistence.Import;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.FormatData;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.OpenFile;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.ConvertExport;

/// <summary>
/// Writes a layer in any export format with <see cref="FeatureSetExporter"/>, the call behind the layer export tab,
/// says what the format could not carry, and adds the written file back to the map beside the original.
/// </summary>
public partial class ConvertExportSample : UserControl
{
    private sealed record ExportFormat(string Label, DataSourceKind Kind, string Extension, bool KeepsChosenCrs, string Note)
    {
        public override string ToString() => Label;
    }

    private sealed record CrsChoice(string Label, int Srid)
    {
        public override string ToString() => Label;
    }

    private static readonly ExportFormat[] Formats =
    [
        new("Shapefile", DataSourceKind.Shapefile, ".shp", true, "One geometry type per file; field names cut to 10 characters; the CRS goes in a .prj file."),
        new("GeoJSON", DataSourceKind.GeoJson, ".geojson", false, "Always WGS 84, as the specification says. Keeps every attribute."),
        new("TopoJSON", DataSourceKind.TopoJson, ".topojson", false, "WGS 84; coordinates quantized to a 10 000 × 10 000 grid over the layer, so a little precision is lost."),
        new("Esri JSON", DataSourceKind.EsriJson, ".json", false, "WGS 84, with the spatial reference written in the file."),
        new("KML", DataSourceKind.Kml, ".kml", false, "Always WGS 84; attributes are written as text."),
        new("KMZ", DataSourceKind.Kmz, ".kmz", false, "A zipped KML: always WGS 84, attributes as text."),
        new("DXF", DataSourceKind.Dxf, ".dxf", true, "Geometry only, no attributes; a multi-part feature becomes one entity per part."),
        new("GeoParquet", DataSourceKind.GeoParquet, ".parquet", true, "Keeps the CRS (PROJJSON) and typed attributes."),
        new("SVG", DataSourceKind.Svg, ".svg", true, "A picture in the layer's own colours, 1000 px wide: no attributes, cannot be added back."),
        new("EPS", DataSourceKind.Eps, ".eps", true, "A picture for print (540 pt wide), see-through colours mixed with white: cannot be added back."),
    ];

    private static readonly CrsChoice[] CrsChoices =
    [
        new("WGS 84 (EPSG:4326)", SridHelper.GeodeticWGS84),
        new("Web Mercator (EPSG:3857)", SridHelper.WebMercator),
        new("UTM 39N (EPSG:32639)", 32639),
    ];

    private string? _lastFile;
    private ExportFormat? _lastFormat;
    private int _lastSrid;
    private bool _initialized;

    public ConvertExportSample()
    {
        InitializeComponent();
    }

    private MapViewModelBase? Presenter => DataContext as MapViewModelBase;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        var presenter = new GalleryMapViewModel();

        presenter.InitializeSettings(ProxySettings.Default, BaseMapSettings.Default, new MapSettings { InitialExtent = OpenFileSample.TownExtent }, GeneralSettings.Default);

        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, presenter);

        DataContext = presenter;

        presenter.SelectedMapProvider = TileMapProviderFactory.GoogleRoadMap;

        // the originals, from memory
        var colours = new[] { Colors.Crimson, Colors.DarkOrange, Colors.SeaGreen };

        for (int i = 0; i < SampleTownData.LayerNames.Count; i++)
        {
            var name = SampleTownData.LayerNames[i];

            var features = SampleTownData.Create(name).Project(SrsBases.WebMercator).Features;

            presenter.AddLayer(new VectorLayer(name, new MemoryDataSource(features),
                new VisualParameters(fill: Color.FromArgb(110, colours[i].R, colours[i].G, colours[i].B), stroke: colours[i], strokeThickness: 2, opacity: 1),
                LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All));
        }

        layers.ItemsSource = SampleTownData.LayerNames;
        layers.SelectedIndex = 2;

        formats.ItemsSource = Formats;
        formats.SelectedIndex = 0;

        crs.ItemsSource = CrsChoices;
        crs.SelectedIndex = 0;

        presenter.ZoomToExtent(OpenFileSample.TownExtent, isExactExtent: false, isNewExtent: true);
    }

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        if (Presenter is not { } presenter || layers.SelectedItem is not string layerName
            || formats.SelectedItem is not ExportFormat format || crs.SelectedItem is not CrsChoice choice)
            return;

        var folder = Path.Combine(SampleTownFiles.Folder, "exports");
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, $"{layerName}_{choice.Srid}{format.Extension}");

        // as the export tab does: formats that are WGS 84 by definition ignore the choice
        var srid = format.KeepsChosenCrs ? choice.Srid : SridHelper.GeodeticWGS84;

        var layer = presenter.AllNonGroupLayers.OfType<VectorLayer>().FirstOrDefault(l => l.LayerName == layerName);

        try
        {
            await FeatureSetExporter.ExportAsync(
                SampleTownData.Create(layerName),
                path,
                format.Kind,
                SrsBase.Create(srid)!,
                isLongitudeFirst: true,
                PictureStyleFactory.FromSymbology(layer?.GetMainOrDefaultSymbology()));
        }
        catch (System.Exception ex)
        {
            result.Text = $"{format.Label} could not be written: {ex.Message}";
            reopen.IsEnabled = false;
            return;
        }

        _lastFile = path;
        _lastFormat = format;
        _lastSrid = srid;

        var size = Directory.GetFiles(folder, Path.GetFileNameWithoutExtension(path) + ".*").Sum(f => new FileInfo(f).Length);

        result.Text = $"{Path.GetFileName(path)}\n{size:N0} bytes (with its companion files)\nEPSG:{srid}\n\n{format.Note}";

        reopen.IsEnabled = format.Kind is not (DataSourceKind.Svg or DataSourceKind.Eps);
    }

    private async void OnReopen(object sender, RoutedEventArgs e)
    {
        if (Presenter is not { } presenter || _lastFile is null || _lastFormat is null)
            return;

        var before = presenter.AllNonGroupLayers.ToHashSet();

        if (ImportFormatDetector.CanAddWithoutOptions(_lastFormat.Kind, _lastFile))
            await presenter.AddDataFromFile(_lastFile, Window.GetWindow(this)!);
        else
            await presenter.AddData(new ImportOptionsDialogResult(_lastFormat.Kind, _lastFile, null, _lastSrid, true, true, GeometryType.Point), Window.GetWindow(this)!);

        var added = presenter.AllNonGroupLayers.Where(l => !before.Contains(l)).ToList();

        result.Text += "\n\nAdded back:\n" + (added.Count == 0 ? "nothing" : await LayerSummary.DescribeAsync(added));
    }
}
