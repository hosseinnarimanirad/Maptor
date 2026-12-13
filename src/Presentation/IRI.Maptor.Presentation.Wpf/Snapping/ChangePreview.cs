using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// Shows what an offered change of the edited line would do before it is chosen: a piece that would be added
/// (an end extended to an edge) as a green dashed line, a piece that would be taken away (a trim) as a red band over it.
/// It lives on the overlay canvas above the map, takes no mouse input and draws in screen coordinates where it is
/// told; it does not work out the change.
/// </summary>
public sealed class ChangePreview
{
    private const string LightBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string AddBrush = "IRI.Maptor.Brushes.Valid";
    private const string RemoveBrush = "IRI.Maptor.Brushes.Invalid";

    // frozen: shared by every map, on whatever thread it lives
    private static readonly DoubleCollection Dashes = Frozen(new DoubleCollection(new[] { 4.0, 3.0 }));

    private static DoubleCollection Frozen(DoubleCollection dashes)
    {
        dashes.Freeze();

        return dashes;
    }

    // a light underlay, so the piece shows on dark and on light maps
    private readonly Polyline _halo;
    private readonly Polyline _line;

    public ChangePreview(Canvas overlay)
    {
        _halo = new Polyline { StrokeThickness = 7, Opacity = .7, StrokeLineJoin = PenLineJoin.Round };
        _halo.SetResourceReference(Shape.StrokeProperty, LightBrush);

        _line = new Polyline { StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round };

        foreach (var element in new[] { _halo, _line })
        {
            element.IsHitTestVisible = false;
            element.Visibility = Visibility.Collapsed;

            overlay.Children.Add(element);
        }
    }

    /// <param name="points">The piece, on the overlay.</param>
    /// <param name="isRemoval">True when the piece would be taken away, false when it would be added.</param>
    public void Show(IEnumerable<Point> points, bool isRemoval)
    {
        var collection = new PointCollection(points);

        _halo.Points = collection;
        _line.Points = collection;

        _line.SetResourceReference(Shape.StrokeProperty, isRemoval ? RemoveBrush : AddBrush);
        _line.StrokeDashArray = isRemoval ? null : Dashes;

        IsRemoval = isRemoval;

        _halo.Visibility = Visibility.Visible;
        _line.Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        _halo.Visibility = Visibility.Collapsed;
        _line.Visibility = Visibility.Collapsed;
    }

    /// <summary>True while a piece is drawn; for tests.</summary>
    public bool IsShown => _line.Visibility == Visibility.Visible;

    /// <summary>Whether the piece drawn last is one that would be taken away; for tests.</summary>
    public bool IsRemoval { get; private set; }

    /// <summary>The piece drawn last, on the overlay; for tests.</summary>
    public IReadOnlyList<Point> Points => new List<Point>(_line.Points ?? new PointCollection());
}
