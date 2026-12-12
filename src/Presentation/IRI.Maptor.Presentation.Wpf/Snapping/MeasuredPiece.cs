using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// Shows what the position box measures: the piece of the line from the end the distance is taken from to the place
/// asked for, as a solid band with an arrow towards that place, its length beside it and a square mark on the place.
/// It lives on the overlay canvas above the map, takes no mouse input and draws in screen coordinates where it is
/// told; it does not measure.
/// </summary>
public sealed class MeasuredPiece
{
    private const string LightBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string PieceBrush = "IRI.Maptor.Brushes.Warning";
    private const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";
    private const string SurfaceBrush = "IRI.Maptor.Brushes.OnMap.Surface";

    /// <summary>The width of the band, in pixels.</summary>
    public const double Thickness = 4;

    private const double MarkSize = 11;

    // a segment shorter than this on screen has no arrow, and one shorter than twice this no length beside it
    private const double MinArrowSegment = 28;

    // numbers are Latin in every language (as in the cursor box)
    private static readonly FontFamily LatinFont = new("Segoe UI");

    // a light underlay, so the piece shows on dark and on light maps
    private readonly Polyline _halo;
    private readonly Polyline _line;
    private readonly Polygon _arrow;
    private readonly Rectangle _mark;
    private readonly Border _label;
    private readonly TextBlock _labelText;

    public MeasuredPiece(Canvas overlay)
    {
        _halo = new Polyline { StrokeThickness = Thickness + 4, Opacity = .7, StrokeLineJoin = PenLineJoin.Round };
        _halo.SetResourceReference(Shape.StrokeProperty, LightBrush);

        _line = new Polyline { StrokeThickness = Thickness, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round };
        _line.SetResourceReference(Shape.StrokeProperty, PieceBrush);

        _arrow = new Polygon { StrokeThickness = 1 };
        _arrow.SetResourceReference(Shape.FillProperty, PieceBrush);
        _arrow.SetResourceReference(Shape.StrokeProperty, LightBrush);

        _mark = new Rectangle { Width = MarkSize, Height = MarkSize, StrokeThickness = 2 };
        _mark.SetResourceReference(Shape.FillProperty, PieceBrush);
        _mark.SetResourceReference(Shape.StrokeProperty, TextBrush);

        _labelText = new TextBlock { FontSize = 11.5, FontFamily = LatinFont };
        _labelText.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);

        _label = new Border { Child = _labelText, Padding = new Thickness(3, 0, 3, 1), CornerRadius = new CornerRadius(2), Opacity = .92 };
        _label.SetResourceReference(Border.BackgroundProperty, SurfaceBrush);

        foreach (var element in new FrameworkElement[] { _halo, _line, _arrow, _label, _mark })
        {
            element.IsHitTestVisible = false;
            element.Visibility = Visibility.Collapsed;

            overlay.Children.Add(element);
        }
    }

    /// <param name="points">The piece on the overlay, from the end the distance is taken from to the place asked for (its last point).</param>
    /// <param name="length">The length to write beside the piece; none when null or empty.</param>
    public void Show(IReadOnlyList<Point> points, string? length)
    {
        if (points is null || points.Count < 2)
        {
            Hide();

            return;
        }

        var collection = new PointCollection(points);

        _halo.Points = collection;
        _line.Points = collection;

        _halo.Visibility = Visibility.Visible;
        _line.Visibility = Visibility.Visible;

        var place = points[points.Count - 1];
        var before = points[points.Count - 2];

        Canvas.SetLeft(_mark, place.X - MarkSize / 2);
        Canvas.SetTop(_mark, place.Y - MarkSize / 2);

        _mark.Visibility = Visibility.Visible;

        // the arrow and the length go with the last segment: the one that ends on the place
        var dx = place.X - before.X;
        var dy = place.Y - before.Y;

        var segment = Math.Sqrt(dx * dx + dy * dy);

        if (segment < MinArrowSegment)
        {
            _arrow.Visibility = Visibility.Collapsed;
            _label.Visibility = Visibility.Collapsed;

            return;
        }

        var ux = dx / segment;
        var uy = dy / segment;

        // the side of the segment that is up on the screen (the right of a segment that runs straight up or down)
        var (nx, ny) = (uy, -ux);

        if (ny > 0 || (ny == 0 && nx < 0))
            (nx, ny) = (-nx, -ny);

        // the arrow: beside the segment, two thirds of the way along, pointing to the place
        var ax = before.X + dx * 0.66 + nx * 9;
        var ay = before.Y + dy * 0.66 + ny * 9;

        _arrow.Points = new PointCollection
        {
            new Point(ax + ux * 6, ay + uy * 6),
            new Point(ax - ux * 5 + nx * 4.5, ay - uy * 5 + ny * 4.5),
            new Point(ax - ux * 5 - nx * 4.5, ay - uy * 5 - ny * 4.5),
        };

        _arrow.Visibility = Visibility.Visible;

        if (string.IsNullOrEmpty(length) || segment < 2 * MinArrowSegment)
        {
            _label.Visibility = Visibility.Collapsed;

            return;
        }

        _labelText.Text = length;

        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var size = _label.DesiredSize;

        // along the segment, a third of the way, on the same side as the arrow; turned so that it reads upright
        var angle = Math.Atan2(uy, ux) * 180.0 / Math.PI;

        if (angle > 90)
            angle -= 180;
        else if (angle < -90)
            angle += 180;

        var cx = before.X + dx * 0.3 + nx * (9 + size.Height / 2);
        var cy = before.Y + dy * 0.3 + ny * (9 + size.Height / 2);

        Canvas.SetLeft(_label, cx - size.Width / 2);
        Canvas.SetTop(_label, cy - size.Height / 2);

        _label.RenderTransform = new RotateTransform(angle, size.Width / 2, size.Height / 2);

        _label.Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        foreach (var element in new FrameworkElement[] { _halo, _line, _arrow, _label, _mark })
            element.Visibility = Visibility.Collapsed;
    }

    #region For tests

    public bool IsShown => _line.Visibility == Visibility.Visible;

    /// <summary>The piece drawn last, on the overlay.</summary>
    public IReadOnlyList<Point> Points => new List<Point>(_line.Points ?? new PointCollection());

    /// <summary>The length written beside the piece, while it is shown.</summary>
    public string? VisibleLength => _label.Visibility == Visibility.Visible ? _labelText.Text : null;

    #endregion
}
