using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// What a change of the edited shape would give while it is being set (an offset, a move, a turn, a copy), in the
/// colours of every offered change (<see cref="ChangePreview"/>): what is added as green dashed lines, what is taken
/// away as red bands over it, and a thin green line that measures (the distance of an offset, the way of a move).
/// Unlike <see cref="ChangePreview"/> it draws several lines and rings at once. It lives on the overlay canvas,
/// takes no mouse input and only shows where it is told; it does not work the change out.
/// </summary>
public sealed class ShapeChangeMarks
{
    private const string LightBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string AddBrush = "IRI.Maptor.Brushes.Valid";
    private const string RemoveBrush = "IRI.Maptor.Brushes.Invalid";

    // a light underlay, so the lines show on dark and on light maps
    private readonly Path _halo;
    private readonly Path _removed;
    private readonly Path _added;
    private readonly Line _distance;

    public ShapeChangeMarks(Canvas overlay)
    {
        _halo = new Path { StrokeThickness = 7, Opacity = .7, StrokeLineJoin = PenLineJoin.Round };
        _halo.SetResourceReference(Shape.StrokeProperty, LightBrush);

        _removed = new Path { StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round };
        _removed.SetResourceReference(Shape.StrokeProperty, RemoveBrush);

        _added = new Path { StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Miter, StrokeDashArray = new DoubleCollection { 4, 3 } };
        _added.SetResourceReference(Shape.StrokeProperty, AddBrush);

        _distance = new Line { StrokeThickness = 1 };
        _distance.SetResourceReference(Shape.StrokeProperty, AddBrush);

        foreach (var element in new Shape[] { _halo, _removed, _added, _distance })
        {
            element.IsHitTestVisible = false;
            element.Visibility = Visibility.Collapsed;

            overlay.Children.Add(element);
        }
    }

    /// <summary>True while a change is shown (also one that leaves nothing).</summary>
    public bool IsShown => _distance.Visibility == Visibility.Visible;

    /// <summary>The lines that would be added, on the overlay (none when nothing is left at the distance); for tests.</summary>
    public IReadOnlyList<IReadOnlyList<Point>> Lines { get; private set; } = [];

    /// <summary>The lines that would be taken away, on the overlay; for tests.</summary>
    public IReadOnlyList<IReadOnlyList<Point>> RemovedLines { get; private set; } = [];

    /// <param name="added">What the change adds, on the overlay; empty when it leaves nothing.</param>
    /// <param name="removed">What it takes away (the shape where it was), on the overlay; empty for a copy.</param>
    /// <param name="from">Where the measuring line starts, on the overlay.</param>
    /// <param name="to">Where it ends, on the overlay.</param>
    public void Show(IReadOnlyList<IReadOnlyList<Point>> added, IReadOnlyList<IReadOnlyList<Point>> removed, Point from, Point to)
    {
        Lines = added;
        RemovedLines = removed;

        _added.Data = Figures(added);
        _removed.Data = Figures(removed);
        _halo.Data = Figures(added.Concat(removed).ToList());

        _distance.X1 = from.X;
        _distance.Y1 = from.Y;
        _distance.X2 = to.X;
        _distance.Y2 = to.Y;

        foreach (var element in new Shape[] { _halo, _removed, _added, _distance })
            element.Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        Lines = [];
        RemovedLines = [];

        foreach (var element in new Shape[] { _halo, _removed, _added, _distance })
            element.Visibility = Visibility.Collapsed;
    }

    private static StreamGeometry Figures(IReadOnlyList<IReadOnlyList<Point>> lines)
    {
        var geometry = new StreamGeometry();

        using (var context = geometry.Open())
        {
            foreach (var line in lines.Where(l => l.Count >= 2))
            {
                context.BeginFigure(line[0], false, false);
                context.PolyLineTo(line.Skip(1).ToList(), true, false);
            }
        }

        geometry.Freeze();

        return geometry;
    }
}
