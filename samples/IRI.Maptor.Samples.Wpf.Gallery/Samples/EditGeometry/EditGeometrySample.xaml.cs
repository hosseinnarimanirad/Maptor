using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.EditGeometry;

/// <summary>
/// Drawing and editing with everything that helps: snapping to layers and to other drawings, guides, the cursor box
/// with typed lengths and angles, the length labels, the geometry details under the map, and the measure panel of
/// the sketch bar. The scene is made up (<see cref="EditGeometryScene"/>): no base map and no data file.
/// </summary>
public partial class EditGeometrySample : UserControl
{
    // where the long line is laid out (WGS 84): the origin of the made-up scene
    private const double West = MadeUpScene.OriginLongitude;
    private const double South = MadeUpScene.OriginLatitude;

    private bool _initialized;

    private SceneFit? _sceneFit;

    public EditGeometrySample()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        var presenter = new GalleryMapViewModel();

        presenter.InitializeSettings(
            ProxySettings.Default,
            // no base map: the scene is drawn on the frame's own colour, with nothing to download
            new BaseMapSettings { InitialBaseMap = BaseMapType.None },
            new MapSettings { InitialExtent = EditGeometryScene.Extent },
            GeneralSettings.Default);

        // an edit shows the length of each edge, and its bar has the button that opens the geometry details
        presenter.MapSettings.EditingOptions.IsMeasureVisible = true;
        presenter.MapSettings.EditingOptions.IsEdgeLabelVisible = true;
        presenter.MapSettings.EditingOptions.IsGeometryDetailsAvailable = true;

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, presenter);

        DataContext = presenter;

        foreach (var layer in EditGeometryScene.CreateLayers())
            presenter.AddLayer(layer);

        // the pond and the wood are there for the look: unticked in the snapping list, as a user would untick them
        presenter.SketchBar.Snapping.RestoreUncheckedLayerNames(EditGeometryScene.BackdropLayers);

        AddSketch(presenter);

        _sceneFit = new SceneFit(map, presenter, EditGeometryScene.Extent);
    }

    private static void AddSketch(MapViewModelBase presenter)
        => presenter.AddDrawingItem(EditGeometryScene.Sketch(), EditGeometryScene.SketchName, EditGeometryScene.DrawingStyle());

    /// <summary>Removes every drawing, puts the playground back and shows the whole scene.</summary>
    private void OnStartOver(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MapViewModelBase presenter)
            return;

        presenter.RemoveAllDrawingItems();

        AddSketch(presenter);

        _sceneFit?.Reset();
    }

    private static Point ToWebMercator(double longitude, double latitude)
        => MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude, latitude));

    /// <summary>
    /// A drawing of 2,500 vertices to edit as a big geometry: a line that winds over about 4 km around the block,
    /// about 27 km long, with its vertices at equal distances of about 11 m: 14 px apart at zoom 17, more beyond. More than the 2,000
    /// vertices in view that get handles, so zoomed out the map asks to zoom in.
    /// </summary>
    private void OnAddLongLine(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MapViewModelBase presenter)
            return;

        const int count = 2_500;

        // west to east over about 4.4 km, swinging about 1.1 km north and south six times; the curve is traced finely
        // first and the vertices then put at equal distances along it, so none bunch up where the curve turns
        Point Curve(double t) => ToWebMercator(West - 0.028 + t * 0.06, South + 0.001 + 0.01 * Math.Sin(t * Math.PI * 12));

        const int fine = 100_000;

        var trace = new Point[fine + 1];
        var along = new double[fine + 1];

        for (int i = 0; i <= fine; i++)
        {
            trace[i] = Curve(i / (double)fine);

            if (i > 0)
                along[i] = along[i - 1] + Math.Sqrt(Math.Pow(trace[i].X - trace[i - 1].X, 2) + Math.Pow(trace[i].Y - trace[i - 1].Y, 2));
        }

        var points = new List<Point>(count);

        for (int i = 0, j = 0; i < count; i++)
        {
            var wanted = along[fine] * i / (count - 1);

            while (j < fine && along[j + 1] < wanted)
                j++;

            var span = j < fine ? along[j + 1] - along[j] : 0;
            var f = span > 0 ? (wanted - along[j]) / span : 0;
            var next = trace[Math.Min(j + 1, fine)];

            points.Add(new Point(trace[j].X + f * (next.X - trace[j].X), trace[j].Y + f * (next.Y - trace[j].Y)));
        }

        presenter.AddDrawingItem(Geometry<Point>.Create(points, GeometryType.LineString, SridHelper.WebMercator), "Long line (2,500 vertices)");
    }
}
