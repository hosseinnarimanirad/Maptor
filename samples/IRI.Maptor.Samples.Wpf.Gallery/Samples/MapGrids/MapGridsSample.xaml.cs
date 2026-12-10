using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.MapGrids;

/// <summary>
/// Map grids on their own: lat/long, UTM, MGRS and Web Mercator over a base map of the Alps, where UTM zones 32 and 33
/// meet. The grids are the map's own (<see cref="MapViewModelBase.MapGrids"/>), switched on and off as an application's
/// menu does it, and drawn together so they share the values along the edges of the map.
/// </summary>
public partial class MapGridsSample : UserControl
{
    /// <summary>Southern Germany, Austria and the Alps: the 12° E seam between UTM zones 32 and 33 runs down the middle.</summary>
    private static readonly BoundingBox Region = Box(8.6, 46.2, 15.4, 49.2);

    /// <summary>About 9 km by 6 km on the seam near the Chiemsee: kilometre squares, and both zones' grids side by side.</summary>
    private static readonly BoundingBox CloseUp = Box(11.94, 47.85, 12.06, 47.91);

    /// <summary>How the grids write their values; the page's buttons change it, the map's grids redraw with it.</summary>
    private readonly MapSettings _settings = new() { InitialExtent = Region };

    private GalleryMapViewModel? _presenter;

    private bool _initialized;

    /// <summary>Which grid each grid button switches, by the grid's key.</summary>
    private readonly Dictionary<Button, string> _gridKeys = new();

    public MapGridsSample()
    {
        InitializeComponent();

        _gridKeys[geodeticButton] = "geodetic";
        _gridKeys[utmButton] = "utm";
        _gridKeys[mgrsButton] = "mgrs";
        _gridKeys[webMercatorButton] = "webMercator";
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        _presenter = new GalleryMapViewModel();

        _presenter.InitializeSettings(ProxySettings.Default, BaseMapSettings.Default, _settings, GeneralSettings.Default);

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, _presenter);

        DataContext = _presenter;

        _presenter.SelectedMapProvider = TileMapProviderFactory.GoogleRoadMap;

        // a button is tinted (its Tag) while its grid is on the map; the grid says so itself, whether it was switched
        // here or removed some other way
        foreach (var (button, key) in _gridKeys)
            button.SetBinding(TagProperty, new Binding(nameof(MapGridItemViewModel.IsChecked)) { Source = GridOf(key), Mode = BindingMode.OneWay });

        ShowOptions();

        GridOf("geodetic").IsChecked = true;
        GridOf("utm").IsChecked = true;
    }

    /// <summary>The map's grid with this key: one of the drop-down's, or MGRS, which has a toggle of its own.</summary>
    private MapGridItemViewModel GridOf(string key)
    {
        var grids = _presenter!.MapGrids;

        return key == grids.MgrsItem.Key ? grids.MgrsItem : grids.Items.First(item => item.Key == key);
    }

    private void OnGrid(object sender, RoutedEventArgs e)
    {
        if (_presenter is null)
            return;

        var grid = GridOf(_gridKeys[(Button)sender]);

        grid.IsChecked = !grid.IsChecked;
    }

    private void OnOption(object sender, RoutedEventArgs e)
    {
        if (_presenter is null)
            return;

        if (sender == innerValuesButton)
            _settings.Grid_ShowInnerValues = !_settings.Grid_ShowInnerValues;
        else if (sender == minorValuesButton)
            _settings.Grid_LabelSubdivisions = !_settings.Grid_LabelSubdivisions;
        else if (sender == ticksButton)
            _settings.Grid_ShowGraticuleTicks = !_settings.Grid_ShowGraticuleTicks;
        else if (sender == turnButton)
            _settings.Grid_TurnSideValues = !_settings.Grid_TurnSideValues;

        // the grids on the map are drawn again with the new choices
        _presenter.MapGrids.ApplySettings(_settings);

        ShowOptions();
    }

    /// <summary>Tints each option button that is on.</summary>
    private void ShowOptions()
    {
        innerValuesButton.Tag = _settings.Grid_ShowInnerValues;
        minorValuesButton.Tag = _settings.Grid_LabelSubdivisions;
        ticksButton.Tag = _settings.Grid_ShowGraticuleTicks;
        turnButton.Tag = _settings.Grid_TurnSideValues;
    }

    private void OnRegion(object sender, RoutedEventArgs e) => _presenter?.ZoomToExtent(Region, isExactExtent: false, isNewExtent: true);

    private void OnCloseUp(object sender, RoutedEventArgs e) => _presenter?.ZoomToExtent(CloseUp, isExactExtent: false, isNewExtent: true);

    /// <summary>A Web Mercator box from its corners in degrees (west, south, east, north).</summary>
    private static BoundingBox Box(double west, double south, double east, double north)
    {
        var lowerLeft = MapProjects.GeodeticWgs84ToWebMercator(new Point(west, south));
        var upperRight = MapProjects.GeodeticWgs84ToWebMercator(new Point(east, north));

        return new BoundingBox(lowerLeft.X, lowerLeft.Y, upperRight.X, upperRight.Y);
    }
}
