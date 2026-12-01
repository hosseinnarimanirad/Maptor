using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The sketch bar over the map while drawing, measuring or editing. Its place is the top centre of the map; its header is
/// a handle to drag it anywhere on the map (kept inside the map's edges, i.e. the first ancestor that is not a StackPanel). A moved bar stays where it was left for as long
/// as this view lives, and goes back with the header's button or a double click on the header. Moving is a matter of
/// the view only, so it is kept here, not in a view model.
/// </summary>
public partial class SketchBarView : UserControl
{
    private Point? _dragStart;

    private Vector _offsetAtDragStart;

    // the area the bar may move in: the first ancestor that is not a StackPanel (see FindArea)
    private FrameworkElement? _area;

    public SketchBarView()
    {
        InitializeComponent();

        // the map or the bar changed size (a window resized, the details opened): keep the moved bar on the map
        SizeChanged += (_, _) => MoveBarTo(CurrentOffset);
        bar.SizeChanged += (_, _) => MoveBarTo(CurrentOffset);

        Loaded += (_, _) =>
        {
            _area = FindArea();
            if (_area is not null)
                _area.SizeChanged += Area_SizeChanged;
        };
        Unloaded += (_, _) =>
        {
            if (_area is not null)
                _area.SizeChanged -= Area_SizeChanged;
            _area = null;
        };
    }

    private void Area_SizeChanged(object sender, SizeChangedEventArgs e) => MoveBarTo(CurrentOffset);

    /// <summary>
    /// The view is often put in a StackPanel at the top of the map, under other overlays; a StackPanel is only as big as
    /// what it holds, so the bar could not leave it (2026-11-29: the bar did not move in the applications). The area is the
    /// first ancestor that is not a StackPanel, i.e. the map's grid; the view itself when it has no such ancestor.
    /// </summary>
    private FrameworkElement? FindArea()
    {
        for (var e = VisualTreeHelper.GetParent(this); e is not null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is FrameworkElement element and not StackPanel)
                return element;
        }

        return null;
    }

    private Vector CurrentOffset => new Vector(barOffset.X, barOffset.Y);

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // a button in the header does its own job
        if (IsInButton(e.OriginalSource as DependencyObject))
            return;

        if (e.ClickCount == 2)
        {
            MoveBarTo(new Vector());
            e.Handled = true;
            return;
        }

        _dragStart = e.GetPosition(this);
        _offsetAtDragStart = CurrentOffset;
        header.CaptureMouse();
        e.Handled = true;
    }

    private void Header_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is null || !header.IsMouseCaptured)
            return;

        MoveBarTo(_offsetAtDragStart + (e.GetPosition(this) - _dragStart.Value));
        e.Handled = true;
    }

    private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStart is null)
            return;

        _dragStart = null;
        header.ReleaseMouseCapture();
        e.Handled = true;
    }

    // Alt+Tab, a dialog: the drag ends where it is
    private void Header_LostMouseCapture(object sender, MouseEventArgs e) => _dragStart = null;

    private void ResetPosition_Click(object sender, RoutedEventArgs e) => MoveBarTo(new Vector());

    /// <summary>Moves the bar by <paramref name="offset"/> from its place, as far as the map's edges allow.</summary>
    private void MoveBarTo(Vector offset)
    {
        var area = _area ?? this;

        if (bar.ActualWidth > 0 && area.ActualWidth > 0 && (area == this || area.IsAncestorOf(this)))
        {
            // the area and where the bar sits with no offset, both in this view's coordinates (they are mirrored when
            // the view is right-to-left, and so is the offset)
            var bounds = area == this
                ? new Rect(RenderSize)
                : area.TransformToDescendant(this).TransformBounds(new Rect(area.RenderSize));
            var place = bar.TranslatePoint(new Point(), this) - CurrentOffset;

            offset.X = Clamp(offset.X, bounds.Left - place.X, bounds.Right - bar.ActualWidth - place.X);
            offset.Y = Clamp(offset.Y, bounds.Top - place.Y, bounds.Bottom - bar.ActualHeight - place.Y);
        }

        barOffset.X = offset.X;
        barOffset.Y = offset.Y;

        var isMoved = offset.Length > 0.5;
        resetPositionButton.Visibility = isMoved ? Visibility.Visible : Visibility.Collapsed;
    }

    // the low end wins when the bar is bigger than the map, so its header stays reachable
    private static double Clamp(double value, double min, double max) => value > max ? (max < min ? min : max) : value < min ? min : value;

    private bool IsInButton(DependencyObject? element)
    {
        for (var e = element; e is not null && e != header; e = e is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
        {
            if (e is ButtonBase)
                return true;
        }

        return false;
    }
}
