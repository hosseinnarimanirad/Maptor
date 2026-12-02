using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The geometry details of the current edit (a <see cref="ViewModels.CoordinateEditor.GeometryDetailsViewModel"/>).
/// An application places it where it wants, bound to the map view model's <c>CurrentGeometryDetails</c> and shown while
/// that is not null, and sets <see cref="MapViewer.ShowsGeometryDetailsWindow"/> to false (Saba and Gas: under the
/// map, above the attribute table). Docked, it sets its own height with the edge on top (kept while it lives) and has
/// a close button; in <see cref="Dialogs.GeometryDetailsWindow"/> it is not docked and fills the window.
/// </summary>
public partial class GeometryDetailsPane : UserControl
{
    /// <summary>The height the pane opens with, and goes back to on a double-click on its edge.</summary>
    public const double DefaultHeight = 210;

    // at most this part of the height of what it is in, so the map beside it is never squeezed out
    private const double MaxHeightRatio = 0.6;

    // the dragged height; NaN until the user drags
    private double _userHeight = double.NaN;

    private FrameworkElement? _host;

    public static readonly DependencyProperty IsDockedProperty = DependencyProperty.Register(
        nameof(IsDocked), typeof(bool), typeof(GeometryDetailsPane), new PropertyMetadata(true, (d, e) => ((GeometryDetailsPane)d).ApplyHeight()));

    /// <summary>
    /// True (the default): a pane in a window's layout, with a resize edge on top, its own height and a close button.
    /// False: in a window of its own, which it fills; the window's edges and close button do those jobs.
    /// </summary>
    public bool IsDocked
    {
        get => (bool)GetValue(IsDockedProperty);
        set => SetValue(IsDockedProperty, value);
    }

    public GeometryDetailsPane()
    {
        InitializeComponent();

        this.Loaded += (s, e) => AttachHost();
        this.Unloaded += (s, e) => DetachHost();
        this.IsVisibleChanged += (s, e) => { if (this.IsVisible) ApplyHeight(); };

        // shown while there are details to show: an application binds DataContext to CurrentGeometryDetails, which is
        // null while no edit has its details open
        this.DataContextChanged += (s, e) => UpdateVisibility();

        UpdateVisibility();

        ApplyHeight();
    }

    private void UpdateVisibility()
        => this.Visibility = this.DataContext is null ? Visibility.Collapsed : Visibility.Visible;

    private void AttachHost()
    {
        DetachHost();

        _host = VisualTreeHelper.GetParent(this) as FrameworkElement;

        if (_host != null)
            _host.SizeChanged += Host_SizeChanged;

        ApplyHeight();
    }

    private void DetachHost()
    {
        if (_host != null)
            _host.SizeChanged -= Host_SizeChanged;

        _host = null;
    }

    // a smaller window must not leave the map squeezed above a pane that kept its old height
    private void Host_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyHeight();

    private double Clamp(double height)
    {
        var hostHeight = _host?.ActualHeight ?? 0;

        var max = hostHeight > 0 ? Math.Max(this.MinHeight, hostHeight * MaxHeightRatio) : double.PositiveInfinity;

        return Math.Max(this.MinHeight, Math.Min(height, max));
    }

    private void ApplyHeight()
    {
        if (!IsDocked)
        {
            this.MinHeight = 0;
            this.Height = double.NaN;

            return;
        }

        this.MinHeight = 150;
        this.Height = Clamp(double.IsNaN(_userHeight) ? DefaultHeight : _userHeight);
    }

    // the edge is on top: dragging it up (negative) makes the pane taller
    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var current = double.IsNaN(this.Height) ? this.ActualHeight : this.Height;

        _userHeight = Clamp(current - e.VerticalChange);

        this.Height = _userHeight;
    }

    private void ResizeThumb_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        _userHeight = double.NaN;

        ApplyHeight();

        e.Handled = true;
    }
}
