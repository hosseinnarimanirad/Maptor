using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.SpatialAnalysis;

/// <summary>
/// Four analyses of Maptor's core library on made-up scenes, one at a time: line and ring simplification, the convex
/// hull of a set of points, clusters of points within a distance, and an IDW surface from a few measurements. The
/// scene is laid out in metres east and north of a corner (<see cref="MadeUpScene"/>); the analyses work in those
/// metres, and the results are drawn on the map. No base map and no data file.
/// </summary>
public partial class SpatialAnalysisSample : UserControl
{
    private enum Mode { Simplify, Hull, Clusters, Idw }

    /// <summary>The scene: 6 km by 3.4 km.</summary>
    private const double Width = 6000, Height = 3400;

    private static readonly BoundingBox Extent = new(MadeUpScene.At(-200, -200).X, MadeUpScene.At(-200, -200).Y, MadeUpScene.At(Width + 200, Height + 200).X, MadeUpScene.At(Width + 200, Height + 200).Y);

    /// <summary>Every layer the page draws; switching the analysis clears them all.</summary>
    private static readonly string[] LayerNames = { "Original", "Simplified", "Vertices", "Points", "Hull", "Cells", "Samples" };

    private static readonly (string Title, SimplificationType Type, bool ByArea)[] Methods =
    {
        ("Ramer–Douglas–Peucker", SimplificationType.RamerDouglasPeucker, false),
        ("Visvalingam–Whyatt", SimplificationType.VisvalingamWhyatt, true),
        ("Reumann–Witkam", SimplificationType.ReumannWitkam, false),
        ("APSC (area-preserving)", SimplificationType.APSC, true),
    };

    /// <summary>Distinct colours for clusters, then the grey of points in none.</summary>
    private static readonly string[] Palette = { "#2E5236", "#B15B34", "#3A6EA5", "#C99A2E", "#7A4E8C", "#3E8E7E", "#A23E5A", "#5C6B2E" };

    /// <summary>The IDW classes, from low to high.</summary>
    private static readonly string[] Ramp = { "#EAF2E3", "#CFE3C2", "#A9CF9C", "#7DB57A", "#4F955C", "#2E6E43", "#1B4A2E" };

    // the made-up scene, in metres
    private readonly List<(double X, double Y)> _coast;
    private readonly List<(double X, double Y)> _lake;
    private readonly List<(double X, double Y)> _blob;
    private readonly List<(double X, double Y)> _scatter;
    private readonly List<(double X, double Y, double Value)> _samples;

    private readonly Dictionary<Mode, double> _settings = new() { [Mode.Simplify] = 15, [Mode.Hull] = 60, [Mode.Clusters] = 150, [Mode.Idw] = 2000 };

    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(120) };

    private Mode _mode = Mode.Simplify;

    private GalleryMapViewModel? _presenter;

    private SceneFit? _sceneFit;

    private bool _initialized, _isSetting;

    public SpatialAnalysisSample()
    {
        InitializeComponent();

        var random = new Random(7);

        _coast = Coast(random);
        _lake = Lake(random);
        _blob = Enumerable.Range(0, 200).Select(_ => (3000 + Gaussian(random) * 700, 1700 + Gaussian(random) * 450)).ToList();
        _scatter = Scatter(random);
        _samples = Samples(random);

        foreach (var method in Methods)
            methodCombo.Items.Add(method.Title);

        methodCombo.SelectedIndex = 0;

        _redraw.Tick += (_, _) => { _redraw.Stop(); Draw(); };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        _presenter = new GalleryMapViewModel();

        _presenter.InitializeSettings(
            ProxySettings.Default,
            // no base map: the scene is drawn on the frame's own colour, with nothing to download
            new BaseMapSettings { InitialBaseMap = BaseMapType.None },
            new MapSettings { InitialExtent = Extent },
            GeneralSettings.Default);

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, _presenter);

        DataContext = _presenter;

        _sceneFit = new SceneFit(map, _presenter, Extent);

        Switch(Mode.Simplify);
    }

    private void OnMode(object sender, RoutedEventArgs e)
    {
        if (sender == simplifyButton) Switch(Mode.Simplify);
        else if (sender == hullButton) Switch(Mode.Hull);
        else if (sender == clustersButton) Switch(Mode.Clusters);
        else if (sender == idwButton) Switch(Mode.Idw);
    }

    /// <summary>Shows one analysis: its button tinted, its setting on the slider, its result on the map.</summary>
    private void Switch(Mode mode)
    {
        _mode = mode;

        simplifyButton.Tag = mode == Mode.Simplify;
        hullButton.Tag = mode == Mode.Hull;
        clustersButton.Tag = mode == Mode.Clusters;
        idwButton.Tag = mode == Mode.Idw;

        methodCombo.Visibility = mode == Mode.Simplify ? Visibility.Visible : Visibility.Collapsed;

        var (label, minimum, maximum, step) = mode switch
        {
            Mode.Simplify => ("Tolerance", 1.0, 150.0, 1.0),
            Mode.Hull => ("Points", 3.0, 200.0, 1.0),
            Mode.Clusters => ("Link distance", 20.0, 500.0, 10.0),
            _ => ("Search radius", 300.0, 4000.0, 100.0),
        };

        _isSetting = true;

        settingLabel.Text = label;
        settingSlider.Minimum = minimum;
        settingSlider.Maximum = maximum;
        settingSlider.SmallChange = step;
        settingSlider.TickFrequency = step;
        settingSlider.IsSnapToTickEnabled = true;
        settingSlider.Value = _settings[mode];

        _isSetting = false;

        Draw();
    }

    private void OnSettingChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSetting || !IsLoaded)
            return;

        _settings[_mode] = settingSlider.Value;

        ShowSetting();

        // a drag sends many values; the map is drawn again once it pauses
        _redraw.Stop();
        _redraw.Start();
    }

    private void OnMethodChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_presenter is not null && _mode == Mode.Simplify)
            Draw();
    }

    private void ShowSetting()
    {
        var value = _settings[_mode];

        settingValue.Text = _mode switch
        {
            Mode.Simplify => Methods[Math.Max(0, methodCombo.SelectedIndex)].ByArea ? $"{value:0} m (area {value * value:N0} m²)" : $"{value:0} m",
            Mode.Hull => $"{value:0}",
            _ => $"{value:N0} m",
        };
    }

    /// <summary>Clears the page's layers and draws the current analysis with its current setting.</summary>
    private void Draw()
    {
        if (_presenter is null)
            return;

        ShowSetting();

        foreach (var name in LayerNames)
            _presenter.ClearLayer(name);

        switch (_mode)
        {
            case Mode.Simplify: DrawSimplify(); break;
            case Mode.Hull: DrawHull(); break;
            case Mode.Clusters: DrawClusters(); break;
            case Mode.Idw: DrawIdw(); break;
        }
    }

    #region The analyses

    private void DrawSimplify()
    {
        var (title, type, byArea) = Methods[Math.Max(0, methodCombo.SelectedIndex)];

        var tolerance = _settings[Mode.Simplify];

        var parameters = byArea
            ? new SimplificationParameters { AreaThreshold = tolerance * tolerance, Retain3Points = true }
            : new SimplificationParameters { DistanceThreshold = tolerance, Retain3Points = true };

        // the analysis works on geometries in the scene's metres
        var coast = Geometry<Point>.Create(_coast.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString);
        var lake = Geometry<Point>.CreatePolygon(_lake.Select(p => new Point(p.X, p.Y)).ToList(), 0);

        var simpleCoast = coast.Simplify(type, parameters);
        var simpleLake = lake.Simplify(type, parameters);

        var before = coast.TotalNumberOfPoints + lake.TotalNumberOfPoints;
        var after = simpleCoast.TotalNumberOfPoints + simpleLake.TotalNumberOfPoints;

        Add("Original", new[] { ToMap(coast), ToMap(lake) }, new VisualParameters(null, MadeUpScene.Brush("#B15B34"), 1.5, 1));
        Add("Simplified", new[] { ToMap(simpleCoast), ToMap(simpleLake) }, new VisualParameters(MadeUpScene.Brush("#223A6EA5"), MadeUpScene.Brush("#2E5236"), 2, 0.85));

        var vertices = simpleCoast.Points!.Concat(simpleLake.Geometries![0].Points!).Select(p => Single(p.X, p.Y)).ToList();
        Add("Vertices", vertices, Dot("#2E5236", 5));

        Readout(title,
            $"Vertices: {before:N0} → {after:N0} ({100.0 * after / before:0.#}% kept)",
            $"Coast length: {Change(coast.GetEuclideanLength(), simpleCoast.GetEuclideanLength())}",
            $"Lake area: {Change(lake.EuclideanArea, simpleLake.EuclideanArea)}");
    }

    private void DrawHull()
    {
        var count = (int)_settings[Mode.Hull];

        var points = _blob.Take(count).Select(p => new Point(p.X, p.Y)).ToList();

        var hull = ComputationalGeometry.CreateConvexHull(points);

        Add("Hull", new[] { ToMap(Geometry<Point>.CreatePolygon(hull, 0)) }, new VisualParameters(MadeUpScene.Brush("#262E5236"), MadeUpScene.Brush("#2E5236"), 2.5, 1));
        Add("Points", points.Select(p => Single(p.X, p.Y)).ToList(), Dot("#B15B34", 7));

        Readout("Convex hull", $"Points: {points.Count}", $"Hull corners: {hull.Count}");
    }

    private void DrawClusters()
    {
        var distance = _settings[Mode.Clusters];

        var points = _scatter.Select(p => new Point(p.X, p.Y)).ToList();

        var clusters = PositionClusterer.Cluster<Point>(points, distance, isGeodetic: false);

        var group = new int[points.Count];
        Array.Fill(group, -1);

        for (int i = 0; i < clusters.Count; i++)
            foreach (var member in clusters[i].Members)
                group[member] = i % Palette.Length;

        var features = points.Select((p, i) => new Feature<Point>(Single(p.X, p.Y), new Dictionary<string, object> { ["Group"] = group[i] })).ToList();

        var symbolizers = new List<ISymbolizer> { new SimpleSymbolizer(Dot("#B8B3A8", 6)) { IsFilterPassed = f => (int)f.Attributes["Group"] < 0 } };

        for (int g = 0; g < Palette.Length; g++)
        {
            var colour = g;
            symbolizers.Add(new SimpleSymbolizer(Dot(Palette[g], 8)) { IsFilterPassed = f => (int)f.Attributes["Group"] == colour });
        }

        AddLayer("Points", features, symbolizers);

        var inClusters = clusters.Sum(c => c.Members.Count);

        Readout("Clusters",
            $"Clusters: {clusters.Count} ({clusters.Count(c => c.IsChain)} of them chains)",
            $"Points in a cluster: {inClusters} of {points.Count}",
            $"Largest: {(clusters.Count == 0 ? 0 : clusters.Max(c => c.Members.Count))} points");
    }

    private void DrawIdw()
    {
        var radius = _settings[Mode.Idw];

        var measured = _samples.Select(s => new PointZM(s.X, s.Y, s.Value)).ToList();

        const int columns = 60, rows = 34;
        const double cellWidth = Width / columns, cellHeight = Height / rows;

        var cells = new List<Feature<Point>>();
        var values = new List<double>();

        for (int c = 0; c < columns; c++)
        {
            for (int r = 0; r < rows; r++)
            {
                var value = Idw.Calculate(measured, new Point((c + 0.5) * cellWidth, (r + 0.5) * cellHeight), radius);

                if (value is not double v || double.IsNaN(v))
                    continue;

                values.Add(v);

                var ring = new List<Point>
                {
                    MadeUpScene.At(c * cellWidth, r * cellHeight), MadeUpScene.At((c + 1) * cellWidth, r * cellHeight),
                    MadeUpScene.At((c + 1) * cellWidth, (r + 1) * cellHeight), MadeUpScene.At(c * cellWidth, (r + 1) * cellHeight),
                };

                cells.Add(new Feature<Point>(Geometry<Point>.CreatePolygon(ring, SridHelper.WebMercator), new Dictionary<string, object> { ["Class"] = ClassOf(v) }));
            }
        }

        var symbolizers = new List<ISymbolizer>();

        for (int k = 0; k < Ramp.Length; k++)
        {
            var level = k;
            symbolizers.Add(new SimpleSymbolizer(new VisualParameters(MadeUpScene.Brush(Ramp[k]), MadeUpScene.Brush(Ramp[k]), 0.5, 1)) { IsFilterPassed = f => (int)f.Attributes["Class"] == level });
        }

        AddLayer("Cells", cells, symbolizers);

        // the measurements, written beside their points
        var samples = _samples.Select(s => new Feature<Point>(Single(s.X, s.Y), new Dictionary<string, object> { ["Value"] = s.Value.ToString("0", CultureInfo.InvariantCulture) })).ToList();

        var label = VisualParameters.CreateLabel(ScaleInterval.All, 11, MadeUpScene.Brush("#1B1B1B"), new FontFamily("Segoe UI"), g => g.GetCentroidPlusPoint(), isRtl: false);
        label.HaloRadius = 2;
        label.Halo = MadeUpScene.Brush("#FFFFFF");

        AddLayer("Samples", samples, new List<ISymbolizer> { new SimpleSymbolizer(Dot("#B15B34", 7)), new LabelSymbolizer(label, "Value") });

        Readout("Inverse distance weighting",
            $"Measured points: {_samples.Count}",
            $"Cells with a value: {values.Count:N0} of {columns * rows:N0}",
            values.Count == 0 ? "No cell is within the radius" : $"Values from {values.Min():0} to {values.Max():0}");

        // the classes span the measured values, so the colours mean the same at every radius
        int ClassOf(double v)
        {
            var low = _samples.Min(s => s.Value);
            var high = _samples.Max(s => s.Value);

            return Math.Clamp((int)((v - low) / (high - low) * Ramp.Length), 0, Ramp.Length - 1);
        }
    }

    #endregion

    #region The scene

    /// <summary>A long wavy coastline across the north of the scene: 500 vertices.</summary>
    private static List<(double X, double Y)> Coast(Random random)
        => Enumerable.Range(0, 500).Select(i =>
        {
            var x = i * Width / 499;

            return (x, 2700 + 320 * Math.Sin(x / 700) + 150 * Math.Sin(x / 230 + 1) + 55 * Math.Sin(x / 71) + (random.NextDouble() - 0.5) * 30);
        }).ToList();

    /// <summary>A lake in the south-west: a ring of 360 vertices.</summary>
    private static List<(double X, double Y)> Lake(Random random)
        => Enumerable.Range(0, 360).Select(i =>
        {
            var angle = i * Math.PI / 180;

            var r = 620 + 120 * Math.Sin(3 * angle) + 60 * Math.Sin(7 * angle + 1) + 22 * Math.Sin(17 * angle) + (random.NextDouble() - 0.5) * 16;

            return (1500 + r * Math.Cos(angle), 1150 + r * Math.Sin(angle) * 0.8);
        }).ToList();

    /// <summary>Five groups of points and a few points between them.</summary>
    private static List<(double X, double Y)> Scatter(Random random)
    {
        var centres = new[] { (900.0, 900.0, 160.0), (2300.0, 2500.0, 220.0), (3400.0, 1100.0, 120.0), (4700.0, 2400.0, 260.0), (5300.0, 700.0, 180.0) };

        var points = centres.SelectMany(c => Enumerable.Range(0, 28).Select(_ => (c.Item1 + Gaussian(random) * c.Item3, c.Item2 + Gaussian(random) * c.Item3))).ToList();

        points.AddRange(Enumerable.Range(0, 40).Select(_ => (random.NextDouble() * Width, random.NextDouble() * Height)));

        return points;
    }

    /// <summary>Made-up measurements (a noise level in dB, say) of a smooth field with two peaks.</summary>
    private static List<(double X, double Y, double Value)> Samples(Random random)
        => Enumerable.Range(0, 26).Select(_ =>
        {
            var x = 200 + random.NextDouble() * (Width - 400);
            var y = 200 + random.NextDouble() * (Height - 400);

            var value = 40
                + 30 * Math.Exp(-(Math.Pow(x - 1600, 2) + Math.Pow(y - 2300, 2)) / (2 * 900.0 * 900.0))
                + 22 * Math.Exp(-(Math.Pow(x - 4600, 2) + Math.Pow(y - 1100, 2)) / (2 * 1100.0 * 1100.0))
                + (random.NextDouble() - 0.5) * 4;

            return (x, y, value);
        }).ToList();

    private static double Gaussian(Random random)
        => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

    #endregion

    #region Drawing

    /// <summary>A geometry in the scene's metres, as a map geometry.</summary>
    private static Geometry<Point> ToMap(Geometry<Point> metres)
        => metres.Type == GeometryType.Polygon
            ? Geometry<Point>.CreatePolygon(metres.Geometries![0].Points!.Select(p => MadeUpScene.At(p.X, p.Y)).ToList(), SridHelper.WebMercator)
            : Geometry<Point>.Create(metres.Points!.Select(p => MadeUpScene.At(p.X, p.Y)).ToList(), metres.Type, SridHelper.WebMercator);

    private static Geometry<Point> Single(double x, double y)
        => Geometry<Point>.Create(new List<Point> { MadeUpScene.At(x, y) }, GeometryType.Point, SridHelper.WebMercator);

    private static VisualParameters Dot(string hex, double size) => new(MadeUpScene.Brush(hex), MadeUpScene.Brush("#FFFFFF"), 1, 1)
    {
        PointSymbol = new SimplePointSymbolizer { SymbolWidth = size, SymbolHeight = size },
    };

    private void Add(string name, IReadOnlyList<Geometry<Point>> geometries, VisualParameters style)
        => _presenter!.AddLayer(MadeUpScene.Layer(name, geometries, style));

    private void AddLayer(string name, List<Feature<Point>> features, List<ISymbolizer> symbolizers)
        => _presenter!.AddLayer(new VectorLayer(name, new MemoryDataSource(features), symbolizers,
            LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All));

    private void Readout(string title, params string[] lines)
    {
        readoutTitle.Text = title;
        readoutText.Text = string.Join(Environment.NewLine, lines);
    }

    private static string Change(double before, double after)
    {
        var change = (after - before) / before * 100;

        return $"{(change >= 0 ? "+" : "−")}{Math.Abs(change):0.0}%";
    }

    #endregion
}
