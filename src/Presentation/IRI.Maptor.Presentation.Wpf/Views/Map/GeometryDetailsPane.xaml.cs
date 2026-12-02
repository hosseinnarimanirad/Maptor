using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The geometry details of the current edit (a <see cref="ViewModels.CoordinateEditor.GeometryDetailsViewModel"/>),
/// in a pane under the map: <see cref="MapViewer"/> shows it in its last row while the edit lasts, so it never covers
/// the map. The user sets its height with the edge on top; the height is kept while the map lives.
/// </summary>
public partial class GeometryDetailsPane : UserControl
{
    /// <summary>The height the pane opens with, and goes back to on a double-click on its edge.</summary>
    public const double DefaultHeight = 240;

    // at most this part of the map's height, so the map is never squeezed out
    private const double MaxHeightRatio = 0.6;

    // the dragged height; NaN until the user drags
    private double _userHeight = double.NaN;

    private FrameworkElement? _host;

    /// <summary>The close button: the map hides the pane, the edit goes on.</summary>
    public event Action? CloseRequested;

    public GeometryDetailsPane()
    {
        InitializeComponent();

        this.MinHeight = 150;

        this.Height = DefaultHeight;

        this.Loaded += (s, e) => AttachHost();
        this.Unloaded += (s, e) => DetachHost();
        this.IsVisibleChanged += (s, e) => { if (this.IsVisible) ApplyHeight(); };
    }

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
        => this.Height = Clamp(double.IsNaN(_userHeight) ? DefaultHeight : _userHeight);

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

    private void CloseButton_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    // The pane is inside the map control, whose own MouseUp handlers belong to clicks on the map (the map's mouse-up
    // event for the applications, closing the right-click options): a click in the pane stops here.
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);

        e.Handled = true;
    }
}
