using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The overview map: a small picture of the base map around the main map, with the main map's view as a rectangle.
/// Its <see cref="FrameworkElement.DataContext"/> is an <see cref="OverviewMapViewModel"/>, which says what to show;
/// this draws it (tiles from <see cref="OverviewTileSource"/>, the rectangle from the layout).
/// </summary>
public partial class OverviewMapView : UserControl
{
    private const double CornerRadius = 2;

    private readonly Dictionary<TileInfo, Image> _shown = new();

    private OverviewMapViewModel? _viewModel;
    private OverviewTileSource? _source;
    private TileMapProvider? _shownProvider;

    // counts the pictures asked for: tiles that arrive for an older one are not placed
    private int _version;

    public OverviewMapView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) => Attach(DataContext as OverviewMapViewModel);

        Loaded += (_, _) =>
        {
            // the corner of the plate that lies in the corner of the map, from how the host aligns this control
            toggle.HorizontalAlignment = HorizontalAlignment == HorizontalAlignment.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            toggle.VerticalAlignment = VerticalAlignment == VerticalAlignment.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom;

            Attach(DataContext as OverviewMapViewModel);

            // the map may have had its extent before this was on the screen
            _viewModel?.Refresh();
        };

        Unloaded += (_, _) => Attach(null);

        picture.SizeChanged += (_, e) =>
        {
            picture.Clip = new RectangleGeometry(new Rect(e.NewSize), CornerRadius, CornerRadius);

            _viewModel?.SetSize(e.NewSize.Width, e.NewSize.Height);
        };

        picture.MouseLeftButtonDown += OnPressed;
        picture.MouseMove += OnMoved;
        picture.MouseLeftButtonUp += OnReleased;
        picture.LostMouseCapture += (_, _) => EndCarry(apply: false);

        // the wheel over the overview is not a zoom of anything, and must not scroll what the map sits in
        picture.MouseWheel += (_, e) => e.Handled = true;
    }

    #region Click and drag

    // While the left button is down the view rectangle is carried by the pointer; the main map moves when it is
    // let go. A press on the rectangle keeps the grip where it was taken; a press beside it brings the rectangle's
    // middle under the pointer, so a plain click centres the main map there.
    private bool _isCarrying;
    private Vector _grip;

    private void OnPressed(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_viewModel?.Layout is not { } layout)
            return;

        var pointer = e.GetPosition(picture);

        var centre = new Point(layout.ViewLeft + layout.ViewWidth / 2, layout.ViewTop + layout.ViewHeight / 2);

        var isOnView = layout.ShowsView
            && pointer.X >= layout.ViewLeft && pointer.X <= layout.ViewLeft + layout.ViewWidth
            && pointer.Y >= layout.ViewTop && pointer.Y <= layout.ViewTop + layout.ViewHeight;

        _grip = isOnView ? centre - pointer : new Vector();

        _isCarrying = true;

        picture.CaptureMouse();

        CarryTo(pointer, layout);

        e.Handled = true;
    }

    private void OnMoved(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isCarrying && _viewModel?.Layout is { } layout)
            CarryTo(e.GetPosition(picture), layout);
    }

    private void OnReleased(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_isCarrying)
            return;

        var centre = CarriedCentre(e.GetPosition(picture));

        EndCarry(apply: true);

        _viewModel?.CentreMainMapAt(centre.X, centre.Y);

        e.Handled = true;
    }

    // the middle of the carried rectangle, kept on the picture
    private Point CarriedCentre(Point pointer)
    {
        var centre = pointer + _grip;

        return new Point(
            Math.Max(0, Math.Min(picture.ActualWidth, centre.X)),
            Math.Max(0, Math.Min(picture.ActualHeight, centre.Y)));
    }

    private void CarryTo(Point pointer, OverviewMapLayout layout)
    {
        if (!layout.ShowsView)
            return;

        var centre = CarriedCentre(pointer);

        foreach (var rectangle in new[] { viewHalo, viewRectangle })
        {
            Canvas.SetLeft(rectangle, centre.X - layout.ViewWidth / 2);
            Canvas.SetTop(rectangle, centre.Y - layout.ViewHeight / 2);
        }
    }

    private void EndCarry(bool apply)
    {
        if (!_isCarrying)
            return;

        _isCarrying = false;

        picture.ReleaseMouseCapture();

        // given up (capture lost): the rectangle goes back to where the main map is
        if (!apply)
            PlaceView(_viewModel?.Layout);
    }

    #endregion

    /// <summary>
    /// Whether the overview is open. Folded, only its button is left on the map and nothing is drawn or fetched.
    /// Two-way by default, so a host binds it to the setting that remembers it.
    /// </summary>
    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(OverviewMapView),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) =>
        {
            // opened again: the main map may have moved meanwhile
            if ((bool)e.NewValue)
                ((OverviewMapView)d).Draw();
        }));

    private void Attach(OverviewMapViewModel? viewModel)
    {
        if (ReferenceEquals(viewModel, _viewModel))
            return;

        if (_viewModel is not null)
            _viewModel.Changed -= Draw;

        _viewModel = viewModel;
        _source = viewModel?.Map is { } map ? new OverviewTileSource(map) : null;

        Clear();

        if (viewModel is null)
            return;

        viewModel.Changed += Draw;

        if (picture.ActualWidth > 0 && picture.ActualHeight > 0)
            viewModel.SetSize(picture.ActualWidth, picture.ActualHeight);

        Draw();
    }

    private async void Draw()
    {
        try
        {
            var version = ++_version;

            // folded away: nothing to draw, and no tile is asked for
            if (!IsExpanded)
                return;

            var layout = _viewModel?.Layout;
            var provider = _viewModel?.Provider;

            // a rectangle in the user's hand stays there
            if (!_isCarrying)
                PlaceView(layout);

            // another base map: none of the tiles shown belong to it
            if (!ReferenceEquals(provider, _shownProvider))
            {
                Clear();

                _shownProvider = provider;
            }

            if (layout is null)
            {
                Clear();
                return;
            }

            // What is shown moves to its new place at once: after a pan the picture follows without a gap, and
            // after a zoom the old level stands in (stretched) until the new tiles are here.
            foreach (var pair in _shown)
                Place(pair.Value, pair.Key, layout);

            if (provider is null || _source is null)
                return;

            var wanted = WebMercatorUtility.WebMercatorBoundingBoxToGoogleTileRegions(layout.Extent, layout.ZoomLevel);

            foreach (var tile in wanted)
            {
                if (_shown.ContainsKey(tile))
                    continue;

                var image = await _source.GetAsync(provider, tile);

                if (version != _version)
                    return;

                if (image is null)
                    continue;

                var element = new Image { Source = image, Stretch = Stretch.Fill };

                RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.HighQuality);

                Place(element, tile, layout);

                _shown[tile] = element;
                tiles.Children.Add(element);
            }

            // the stand-ins go once the picture is complete
            foreach (var old in _shown.Keys.Where(tile => !wanted.Contains(tile)).ToList())
            {
                tiles.Children.Remove(_shown[old]);
                _shown.Remove(old);
            }
        }
        catch (Exception)
        {
            // the overview is a help: a tile that cannot be read or drawn leaves a gap, never an error on the map
        }
    }

    private static void Place(Image element, TileInfo tile, OverviewMapLayout layout)
    {
        var pixel = OverviewMapLayout.PixelSizeAt(layout.ZoomLevel);

        var extent = tile.WebMercatorExtent;

        Canvas.SetLeft(element, (extent.XMin - layout.Extent.XMin) / pixel);
        Canvas.SetTop(element, (layout.Extent.YMax - extent.YMax) / pixel);

        // a hair more than its share, so no seam shows between two tiles
        element.Width = extent.Width / pixel + 0.5;
        element.Height = extent.Height / pixel + 0.5;
    }

    private void PlaceView(OverviewMapLayout? layout)
    {
        var visibility = layout is { ShowsView: true } ? Visibility.Visible : Visibility.Collapsed;

        viewRectangle.Visibility = visibility;
        viewHalo.Visibility = visibility;

        if (layout is null || !layout.ShowsView)
            return;

        foreach (var rectangle in new[] { viewHalo, viewRectangle })
        {
            Canvas.SetLeft(rectangle, layout.ViewLeft);
            Canvas.SetTop(rectangle, layout.ViewTop);

            rectangle.Width = layout.ViewWidth;
            rectangle.Height = layout.ViewHeight;
        }
    }

    private void Clear()
    {
        _shown.Clear();
        tiles.Children.Clear();
    }
}
