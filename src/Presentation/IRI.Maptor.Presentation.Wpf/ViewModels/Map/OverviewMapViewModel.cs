using System;
using System.ComponentModel;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.TileServices;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Map;

/// <summary>
/// The overview map of a main map: it follows the main map's extent and base map, and says what the overview shows
/// (<see cref="Layout"/>, <see cref="Provider"/>). It does not fetch tiles or draw; the view does.
/// </summary>
public class OverviewMapViewModel : Notifier
{
    /// <summary>The size the overview is laid out for until its view reports its own.</summary>
    public const double DefaultWidth = 220;

    public const double DefaultHeight = 160;

    private double _width = DefaultWidth;
    private double _height = DefaultHeight;
    private BoundingBox _mainExtent = BoundingBox.NaN;

    /// <summary>The main map, or null for an overview that is fed by hand (<see cref="Update"/>).</summary>
    public MapViewModelBase? Map { get; }

    public OverviewMapViewModel(MapViewModelBase? map = null)
    {
        Map = map;

        if (map is null)
            return;

        map.OnMapExtentChanged += (_, _) => Update(map.CurrentExtent);

        map.PropertyChanged += OnMapPropertyChanged;
    }

    /// <summary>What the overview shows now, or null while the main map has no extent.</summary>
    public OverviewMapLayout? Layout { get; private set; }

    /// <summary>The base map the overview draws: the main map's own. Null when it has none.</summary>
    public TileMapProvider? Provider => Map?.SelectedMapProvider;

    /// <summary>Raised when <see cref="Layout"/> or <see cref="Provider"/> has changed.</summary>
    public event Action? Changed;

    /// <summary>The main map shows <paramref name="mainExtent"/> (Web Mercator) now.</summary>
    public void Update(BoundingBox mainExtent)
    {
        _mainExtent = mainExtent;

        Refresh();
    }

    /// <summary>The size of the overview's picture on the screen, in pixels.</summary>
    public void SetSize(double width, double height)
    {
        if (width == _width && height == _height)
            return;

        _width = width;
        _height = height;

        Refresh();
    }

    /// <summary>Reads the main map's extent again: for a view that is shown after the map already has one.</summary>
    public void Refresh()
    {
        if (_mainExtent.IsNaN() && Map?.RequestCurrentExtent is not null)
            _mainExtent = Map.CurrentExtent;

        Layout = OverviewMapLayout.Create(_mainExtent, _width, _height);

        RaisePropertyChanged(nameof(Layout));

        Changed?.Invoke();
    }

    private void OnMapPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MapViewModelBase.SelectedMapProvider))
            return;

        RaisePropertyChanged(nameof(Provider));

        Changed?.Invoke();
    }
}
