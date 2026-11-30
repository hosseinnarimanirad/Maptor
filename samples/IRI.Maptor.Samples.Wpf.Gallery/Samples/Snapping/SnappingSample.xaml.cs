using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Snapping;

/// <summary>
/// Snapping on its own: a made-up neighbourhood (<see cref="SnappingScene"/>) where each kind of snap target has a
/// clear spot, and a sketched plot to edit. No base map and no data file.
/// </summary>
public partial class SnappingSample : UserControl
{
    private const string SketchName = "New plot";

    private bool _initialized;

    public SnappingSample()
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
            new MapSettings { InitialExtent = SnappingScene.Extent },
            GeneralSettings.Default);

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, presenter);

        DataContext = presenter;

        foreach (var layer in SnappingScene.CreateLayers())
            presenter.AddLayer(layer);

        // the water and the park are there for the look: unticked in the snapping list, as a user would untick them
        presenter.SketchBar.Snapping.RestoreUncheckedLayerNames(SnappingScene.BackdropLayers);

        presenter.AddLayer(LabelsLayer());

        AddSketch(presenter);

        // the exact extent, not the nearest tile level: there are no tiles to stay sharp for, and the whole scene fits
        presenter.ZoomToExtent(SnappingScene.Extent, isExactExtent: true, isNewExtent: true);
    }

    /// <summary>
    /// The layer names written on the map. They are WPF elements at map positions, not features: nothing snaps to
    /// them, the layer list does not show them, and the pointer goes through them to the map.
    /// </summary>
    private static SpecialPointLayer LabelsLayer()
    {
        var labels = SnappingScene.Labels
            .Select(label => new Locateable(label.Position, AnchorFunctionHandlers.CenterCenter)
            {
                Element = new TextBlock
                {
                    Text = label.Text,
                    FontSize = 12,
                    FontStyle = FontStyles.Italic,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(label.Color)),
                    IsHitTestVisible = false,

                    // the map places an element through a TransformGroup that starts with its scale; the built-in
                    // markers come with one, a plain element has to bring it
                    RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1) } },
                },
            })
            .ToList();

        return new SpecialPointLayer("Labels", labels, opacity: 0.85, visibleRange: ScaleInterval.All, type: LayerType.Complex);
    }

    private static void AddSketch(MapViewModelBase presenter)
        => presenter.AddDrawingItem(SnappingScene.SketchedPlot(), SketchName, SnappingScene.SketchedPlotStyle());

    /// <summary>Removes every drawing and puts the sketched plot back.</summary>
    private void OnStartOver(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MapViewModelBase presenter)
            return;

        presenter.RemoveAllDrawingItems();

        AddSketch(presenter);
    }
}
