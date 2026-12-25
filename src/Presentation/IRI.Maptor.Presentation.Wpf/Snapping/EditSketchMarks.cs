using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// What the map shows while the user draws a line in an edit (a cut, a new stretch, a hole or a part): the points
/// placed so far as a solid line, a dashed segment to the pointer (and, for a ring, from the pointer back to the
/// first point), and under them the shape it would make, as tinted areas. It lives on the overlay canvas, takes no
/// mouse input and draws in screen coordinates where it is told; what the line does is the edit's business.
/// </summary>
public sealed class EditSketchMarks
{
    /// <summary>The colour of the line being drawn.</summary>
    public static readonly Color LineColour = Color.FromRgb(0xF9, 0x73, 0x16);

    private readonly Canvas _overlay;

    private readonly Polyline _placed;
    private readonly Polyline _band;

    private readonly List<Path> _areas = new();

    private readonly List<Path> _outlines = new();

    public EditSketchMarks(Canvas overlay)
    {
        _overlay = overlay;

        var brush = new SolidColorBrush(LineColour);

        _placed = new Polyline { Stroke = brush, StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false, Visibility = Visibility.Collapsed };

        _band = new Polyline { Stroke = brush, StrokeThickness = 2.5, StrokeDashArray = new DoubleCollection { 3, 2 }, IsHitTestVisible = false, Visibility = Visibility.Collapsed };

        overlay.Children.Add(_placed);
        overlay.Children.Add(_band);
    }

    /// <summary>
    /// Shows the placed points, the dashed segment from the last one to <paramref name="pointer"/> and, when
    /// <paramref name="closesRing"/>, on from the pointer to the first point.
    /// </summary>
    public void ShowLine(IReadOnlyList<Point> placed, Point? pointer, bool closesRing)
    {
        _placed.Points = new PointCollection(placed);
        _placed.Visibility = placed.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;

        var band = new PointCollection();

        if (placed.Count > 0 && pointer is { } at)
        {
            band.Add(placed[placed.Count - 1]);
            band.Add(at);

            if (closesRing && placed.Count >= 2)
                band.Add(placed[0]);
        }

        _band.Points = band;
        _band.Visibility = band.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;

        PlacedCount = placed.Count;
    }

    /// <summary>Tints the areas: each a set of rings (even–odd, so a hole stays clear) with its colour and an outline when asked.</summary>
    public void ShowAreas(IReadOnlyList<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, bool Outlined)> areas)
    {
        while (_areas.Count < areas.Count)
        {
            var path = new Path { IsHitTestVisible = false, StrokeThickness = 1.5 };

            // under the line being drawn
            _overlay.Children.Insert(0, path);

            _areas.Add(path);
        }

        for (int i = 0; i < _areas.Count; i++)
        {
            if (i >= areas.Count)
            {
                _areas[i].Visibility = Visibility.Collapsed;

                continue;
            }

            var (rings, colour, outlined) = areas[i];

            var geometry = new PathGeometry { FillRule = FillRule.EvenOdd };

            foreach (var ring in rings.Where(r => r.Count >= 2))
                geometry.Figures.Add(new PathFigure(ring[0], new[] { new PolyLineSegment(ring.Skip(1), true) }, true));

            _areas[i].Data = geometry;
            _areas[i].Fill = new SolidColorBrush(Color.FromArgb(0x30, colour.R, colour.G, colour.B));
            _areas[i].Stroke = outlined ? new SolidColorBrush(colour) : null;
            _areas[i].Visibility = Visibility.Visible;
        }

        AreaCount = areas.Count;
    }

    public void HideAreas() => ShowAreas([]);

    /// <summary>Draws the outlines of shapes, with no fill: each a set of rings with its colour, its thickness and whether it is dashed.</summary>
    public void ShowOutlines(IReadOnlyList<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, double Thickness, bool Dashed)> outlines)
    {
        while (_outlines.Count < outlines.Count)
        {
            var path = new Path { IsHitTestVisible = false, StrokeLineJoin = PenLineJoin.Round };

            // under the line being drawn
            _overlay.Children.Insert(0, path);

            _outlines.Add(path);
        }

        for (int i = 0; i < _outlines.Count; i++)
        {
            if (i >= outlines.Count)
            {
                _outlines[i].Visibility = Visibility.Collapsed;

                continue;
            }

            var (rings, colour, thickness, dashed) = outlines[i];

            var geometry = new PathGeometry();

            foreach (var ring in rings.Where(r => r.Count >= 2))
                geometry.Figures.Add(new PathFigure(ring[0], new[] { new PolyLineSegment(ring.Skip(1), true) }, true));

            _outlines[i].Data = geometry;
            _outlines[i].Stroke = new SolidColorBrush(colour);
            _outlines[i].StrokeThickness = thickness;
            _outlines[i].StrokeDashArray = dashed ? new DoubleCollection { 3, 2 } : null;
            _outlines[i].Visibility = Visibility.Visible;
        }

        OutlineCount = outlines.Count;
    }

    public void Hide()
    {
        _placed.Visibility = Visibility.Collapsed;
        _band.Visibility = Visibility.Collapsed;

        HideAreas();

        ShowOutlines([]);

        PlacedCount = 0;
    }

    /// <summary>How many points are shown placed; for tests.</summary>
    public int PlacedCount { get; private set; }

    /// <summary>How many areas are tinted; for tests.</summary>
    public int AreaCount { get; private set; }

    /// <summary>How many outlines are drawn; for tests.</summary>
    public int OutlineCount { get; private set; }
}
