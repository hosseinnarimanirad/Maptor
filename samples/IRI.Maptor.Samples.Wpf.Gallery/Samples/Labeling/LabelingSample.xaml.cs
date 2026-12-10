using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Labeling;

/// <summary>
/// Labels of points, lines and polygons, placed by Maptor's labelling engine: European cities, a few made-up rail
/// routes between them, and a made-up grid of survey sectors, over satellite imagery. The buttons change the layers'
/// <see cref="LabelPlacementOptions"/> and halo, and the layers are drawn again with them.
/// </summary>
public partial class LabelingSample : UserControl
{
    /// <summary>Western and central Europe, close enough for all three kinds of label; zoom out to see labels left out.</summary>
    private static readonly BoundingBox Europe = Box(-2, 42.5, 20, 55.5);

    /// <summary>Name, longitude, latitude and population in millions (rounded) of each city.</summary>
    private static readonly (string Name, double Longitude, double Latitude, double Population)[] Cities =
    {
        ("London", -0.13, 51.51, 8.9),
        ("Paris", 2.35, 48.86, 2.1),
        ("Berlin", 13.40, 52.52, 3.7),
        ("Madrid", -3.70, 40.42, 3.3),
        ("Rome", 12.50, 41.90, 2.8),
        ("Vienna", 16.37, 48.21, 2.0),
        ("Hamburg", 9.99, 53.55, 1.9),
        ("Warsaw", 21.01, 52.23, 1.8),
        ("Bucharest", 26.10, 44.43, 1.8),
        ("Budapest", 19.04, 47.50, 1.7),
        ("Barcelona", 2.17, 41.39, 1.6),
        ("Munich", 11.58, 48.14, 1.5),
        ("Milan", 9.19, 45.46, 1.4),
        ("Prague", 14.42, 50.08, 1.3),
        ("Sofia", 23.32, 42.70, 1.2),
        ("Belgrade", 20.46, 44.82, 1.2),
        ("Brussels", 4.35, 50.85, 1.2),
        ("Cologne", 6.96, 50.94, 1.1),
        ("Stockholm", 18.07, 59.33, 1.0),
        ("Naples", 14.27, 40.85, 0.9),
        ("Amsterdam", 4.90, 52.37, 0.9),
        ("Marseille", 5.37, 43.30, 0.87),
        ("Turin", 7.69, 45.07, 0.85),
        ("Krakow", 19.94, 50.06, 0.8),
        ("Valencia", -0.38, 39.47, 0.79),
        ("Frankfurt", 8.68, 50.11, 0.77),
        ("Zagreb", 15.98, 45.81, 0.77),
        ("Oslo", 10.75, 59.91, 0.7),
        ("Seville", -5.98, 37.39, 0.68),
        ("Helsinki", 24.94, 60.17, 0.66),
        ("Athens", 23.73, 37.98, 0.66),
        ("Copenhagen", 12.57, 55.68, 0.65),
        ("Rotterdam", 4.48, 51.92, 0.65),
        ("Glasgow", -4.25, 55.86, 0.63),
        ("Stuttgart", 9.18, 48.78, 0.63),
        ("Riga", 24.11, 56.95, 0.6),
        ("Gothenburg", 11.97, 57.71, 0.6),
        ("Dublin", -6.26, 53.35, 0.59),
        ("Vilnius", 25.28, 54.69, 0.59),
        ("Lisbon", -9.14, 38.72, 0.55),
        ("Manchester", -2.24, 53.48, 0.55),
        ("Antwerp", 4.40, 51.22, 0.53),
        ("Edinburgh", -3.19, 55.95, 0.53),
        ("Lyon", 4.84, 45.76, 0.52),
        ("Toulouse", 1.44, 43.60, 0.49),
        ("Bratislava", 17.11, 48.15, 0.48),
        ("Tallinn", 24.75, 59.44, 0.45),
        ("Zurich", 8.54, 47.37, 0.42),
        ("Florence", 11.26, 43.77, 0.36),
        ("Ljubljana", 14.51, 46.06, 0.29),
        ("Bordeaux", -0.58, 44.84, 0.26),
        ("Venice", 12.33, 45.44, 0.25),
        ("Porto", -8.61, 41.15, 0.23),
        ("Geneva", 6.14, 46.20, 0.2),
    };

    /// <summary>Made-up rail routes, each through cities of the list, in order.</summary>
    private static readonly (string Name, string[] Stops)[] Routes =
    {
        ("Atlantic Express", new[] { "Lisbon", "Madrid", "Barcelona", "Marseille", "Turin", "Milan" }),
        ("Northern Arrow", new[] { "Paris", "Brussels", "Cologne", "Hamburg", "Copenhagen", "Stockholm" }),
        ("Danube Line", new[] { "Munich", "Vienna", "Bratislava", "Budapest", "Belgrade", "Sofia" }),
        ("Baltic Coast", new[] { "Berlin", "Warsaw", "Vilnius", "Riga", "Tallinn" }),
        ("Alpine Link", new[] { "Amsterdam", "Frankfurt", "Stuttgart", "Zurich", "Milan", "Florence", "Rome" }),
    };

    private readonly LabelPlacementOptions _cityPlacement = new();
    private readonly LabelPlacementOptions _routePlacement = new();
    private readonly LabelPlacementOptions _sectorPlacement = new();

    private readonly List<VisualParameters> _labels = new();

    private readonly List<VectorLayer> _layers = new();

    private bool _avoidOverlaps = true, _bestPosition = true, _bigFirst = true, _alongLines = true, _halo = true;

    private GalleryMapViewModel? _presenter;

    private bool _initialized;

    public LabelingSample()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        _presenter = new GalleryMapViewModel();

        _presenter.InitializeSettings(ProxySettings.Default, BaseMapSettings.Default, new MapSettings { InitialExtent = Europe }, GeneralSettings.Default);

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, _presenter);

        DataContext = _presenter;

        _presenter.SelectedMapProvider = TileMapProviderFactory.GoogleSatellite;

        Apply();

        // the polygons under the lines, the points on top
        _layers.Add(SectorsLayer());
        _layers.Add(RoutesLayer());
        _layers.Add(CitiesLayer());

        foreach (var layer in _layers)
            _presenter.AddLayer(layer);

        ShowOptions();
    }

    private void OnOption(object sender, RoutedEventArgs e)
    {
        if (sender == overlapButton) _avoidOverlaps = !_avoidOverlaps;
        else if (sender == autoButton) _bestPosition = !_bestPosition;
        else if (sender == priorityButton) _bigFirst = !_bigFirst;
        else if (sender == followButton) _alongLines = !_alongLines;
        else if (sender == haloButton) _halo = !_halo;

        Apply();
        ShowOptions();
        Redraw();
    }

    /// <summary>The buttons' choices, written into the layers' placement options and label parameters.</summary>
    private void Apply()
    {
        foreach (var placement in new[] { _cityPlacement, _routePlacement, _sectorPlacement })
            placement.AllowOverlap = !_avoidOverlaps;

        // a city's label: on whichever side of the point is free, or always on its right (and left out when that
        // place is taken)
        _cityPlacement.AutoPosition = _bestPosition;
        _cityPlacement.AnchorX = 0;
        _cityPlacement.AnchorY = 0.5;
        _cityPlacement.DisplacementX = 7;
        _cityPlacement.PriorityAttribute = _bigFirst ? "Population" : null;

        _routePlacement.FollowLine = _alongLines;

        foreach (var label in _labels)
            label.HaloRadius = _halo ? 2 : 0;
    }

    /// <summary>Tints each button whose choice is on.</summary>
    private void ShowOptions()
    {
        overlapButton.Tag = _avoidOverlaps;
        autoButton.Tag = _bestPosition;
        priorityButton.Tag = _bigFirst;
        followButton.Tag = _alongLines;
        haloButton.Tag = _halo;
    }

    /// <summary>Draws the layers again, in place, with their changed labels.</summary>
    private void Redraw()
    {
        if (_presenter is null)
            return;

        foreach (var layer in _layers)
        {
            _presenter.ClearLayer(layer, remove: false);
            _presenter.AddLayer(layer);
        }
    }

    #region The layers

    private VectorLayer CitiesLayer()
    {
        var features = Cities.Select(c => new Feature<Point>(
            Geometry<Point>.Create(new List<Point> { At(c.Longitude, c.Latitude) }, GeometryType.Point, SridHelper.WebMercator),
            new Dictionary<string, object> { ["Name"] = c.Name, ["Population"] = c.Population })).ToList();

        var dots = new VisualParameters(MadeUpScene.Brush("#FFFFFF"), MadeUpScene.Brush("#2E5236"), 2, 1)
        {
            PointSymbol = new SimplePointSymbolizer { SymbolWidth = 8, SymbolHeight = 8 },
        };

        return Layer("Cities", features, dots, Label(13, "#FFFFFF", FontWeights.SemiBold, _cityPlacement));
    }

    private VectorLayer RoutesLayer()
    {
        var byName = Cities.ToDictionary(c => c.Name);

        var features = Routes.Select(r => new Feature<Point>(
            Geometry<Point>.Create(r.Stops.Select(s => At(byName[s].Longitude, byName[s].Latitude)).ToList(), GeometryType.LineString, SridHelper.WebMercator),
            new Dictionary<string, object> { ["Name"] = r.Name })).ToList();

        var line = new VisualParameters(null, MadeUpScene.Brush("#F2C14E"), 3, 0.9);

        return Layer("Rail routes", features, line, Label(13, "#FFE9A8", FontWeights.SemiBold, _routePlacement, FontStyles.Italic));
    }

    /// <summary>Made-up survey sectors: 5° by 4° cells over the land in the middle of the map.</summary>
    private VectorLayer SectorsLayer()
    {
        var features = new List<Feature<Point>>();

        for (var west = -5; west < 25; west += 5)
        {
            for (var south = 41; south < 57; south += 4)
            {
                var ring = new List<Point> { At(west, south), At(west + 5, south), At(west + 5, south + 4), At(west, south + 4) };

                var name = $"Sector {(char)('A' + (south - 41) / 4)}{(west + 5) / 5 + 1}";

                features.Add(new Feature<Point>(Geometry<Point>.CreatePolygon(ring, SridHelper.WebMercator), new Dictionary<string, object> { ["Name"] = name }));
            }
        }

        var cells = new VisualParameters(MadeUpScene.Brush("#182E5236"), MadeUpScene.Brush("#CCFFFFFF"), 1, 1);

        return Layer("Survey sectors", features, cells, Label(15, "#D6F5E0", FontWeights.Bold, _sectorPlacement));
    }

    /// <summary>The label parameters of one layer: its font, colour and placement; kept, so the halo button can change them.</summary>
    private VisualParameters Label(int size, string hex, FontWeight weight, LabelPlacementOptions placement, FontStyle? style = null)
    {
        var label = VisualParameters.CreateLabel(ScaleInterval.All, size, MadeUpScene.Brush(hex), new FontFamily("Segoe UI"), g => g.GetCentroidPlusPoint(), isRtl: false);

        label.FontWeight = weight;
        label.FontStyle = style ?? FontStyles.Normal;
        label.Halo = MadeUpScene.Brush("#1B1B1B");
        label.LabelPlacement = placement;

        _labels.Add(label);

        return label;
    }

    private static VectorLayer Layer(string name, List<Feature<Point>> features, VisualParameters style, VisualParameters label)
    {
        var symbolizers = new List<ISymbolizer> { new SimpleSymbolizer(style), new LabelSymbolizer(label, "Name") };

        return new VectorLayer(name, new MemoryDataSource(features), symbolizers,
            LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);
    }

    #endregion

    private static Point At(double longitude, double latitude) => MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude, latitude));

    /// <summary>A Web Mercator box from its corners in degrees (west, south, east, north).</summary>
    private static BoundingBox Box(double west, double south, double east, double north)
    {
        var lowerLeft = At(west, south);
        var upperRight = At(east, north);

        return new BoundingBox(lowerLeft.X, lowerLeft.Y, upperRight.X, upperRight.Y);
    }
}
