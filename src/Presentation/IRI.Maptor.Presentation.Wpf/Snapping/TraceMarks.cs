using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The way a click would trace, while drawing: a broad line along the edges it follows, and a small label beside
/// the pointer ("Trace · 12 points", and the Tab hint when there is another way round). It lives on the overlay
/// canvas, takes no mouse input and only shows where it is told.
/// </summary>
public sealed class TraceMarks
{
    private const string AccentBrush = "MahApps.Brushes.Highlight";

    // from the pointer to the label's near corner: right of the pointer and below the snap marker's own label, which
    // sits just right of the pointer
    private const double OffsetX = 16;
    private const double OffsetY = 36;

    private readonly Canvas _overlay;
    private readonly Polyline _way;
    private readonly Border _label;
    private readonly TextBlock _text;

    public TraceMarks(Canvas overlay)
    {
        _overlay = overlay;

        _way = new Polyline
        {
            StrokeThickness = 5,
            Opacity = 0.55,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _way.SetResourceReference(Shape.StrokeProperty, AccentBrush);

        _text = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.NoWrap };
        _text.SetResourceReference(TextBlock.ForegroundProperty, "IRI.Maptor.Brushes.OnMap.Text");
        _text.SetResourceReference(TextBlock.FontFamilyProperty, "iranSans");

        _label = new Border
        {
            Child = _text,
            Padding = new Thickness(6, 2, 6, 3),
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _label.SetResourceReference(Border.BackgroundProperty, "IRI.Maptor.Brushes.OnMap.Surface");
        _label.SetResourceReference(Border.BorderBrushProperty, AccentBrush);

        _overlay.Children.Add(_way);
        _overlay.Children.Add(_label);
    }

    public bool IsShown => _way.Visibility == Visibility.Visible;

    /// <summary>The label's text as shown; for tests.</summary>
    public string Text => _text.Text;

    /// <summary>The way's points on the overlay; for tests.</summary>
    public IReadOnlyList<Point> Points => _way.Points.ToList();

    /// <param name="way">The way, on the overlay.</param>
    /// <param name="pointer">The pointer, on the overlay.</param>
    public void Show(IReadOnlyList<Point> way, Point pointer, string text, FlowDirection direction = FlowDirection.LeftToRight)
    {
        _way.Points = new PointCollection(way);
        _way.Visibility = Visibility.Visible;

        _text.Text = text;
        _text.FlowDirection = direction;

        _label.Visibility = Visibility.Visible;

        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var left = pointer.X + OffsetX;
        var top = pointer.Y + OffsetY;

        // kept inside the map
        if (_overlay.ActualWidth > 0 && left + _label.DesiredSize.Width > _overlay.ActualWidth)
            left = pointer.X - OffsetX - _label.DesiredSize.Width;

        if (_overlay.ActualHeight > 0 && top + _label.DesiredSize.Height > _overlay.ActualHeight)
            top = pointer.Y - OffsetY - _label.DesiredSize.Height;

        Canvas.SetLeft(_label, left);
        Canvas.SetTop(_label, top);
    }

    public void Hide()
    {
        _way.Visibility = Visibility.Collapsed;
        _label.Visibility = Visibility.Collapsed;
    }
}
