using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The dashed segment from the end of an edited line to the pointer while the line is continued: where the next
/// click would add a vertex. It lives on the overlay canvas, takes no mouse input and only shows where it is told.
/// </summary>
public sealed class ContinueLineBand
{
    private const string AccentBrush = "MahApps.Brushes.Highlight";

    private readonly Line _band;

    public ContinueLineBand(Canvas overlay)
    {
        _band = new Line
        {
            StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        _band.SetResourceReference(Shape.StrokeProperty, AccentBrush);

        overlay.Children.Add(_band);
    }

    /// <param name="from">The end of the line, on the overlay.</param>
    /// <param name="to">The point the next vertex would be at, on the overlay.</param>
    public void Show(Point from, Point to)
    {
        _band.X1 = from.X;
        _band.Y1 = from.Y;
        _band.X2 = to.X;
        _band.Y2 = to.Y;

        _band.Visibility = Visibility.Visible;
    }

    public void Hide() => _band.Visibility = Visibility.Collapsed;
}
