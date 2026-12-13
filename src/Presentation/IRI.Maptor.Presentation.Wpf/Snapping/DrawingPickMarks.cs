using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// What the map shows while the user clicks drawings to merge into another: a note at the top of the map saying
/// what to do, and the drawing under the pointer lit in its own colour with a name pill beside the pointer. It lives
/// on the overlay canvas, takes no mouse input and draws in screen coordinates where it is told; which drawing is
/// under the pointer, and what a click does, is the map's business.
/// </summary>
public sealed class DrawingPickMarks
{
    private const string LightBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";
    private const string BorderBrushKey = "IRI.Maptor.Brushes.Surface.Border";

    private readonly Canvas _overlay;

    private readonly Border _note;
    private readonly TextBlock _noteText;

    private readonly Border _pill;
    private readonly TextBlock _pillText;

    // one glow per part of the lit drawing
    private readonly List<Polyline> _glow = new();

    public DrawingPickMarks(Canvas overlay)
    {
        _overlay = overlay;

        _noteText = new TextBlock { FontSize = 12, Foreground = Brushes.White };
        _noteText.SetResourceReference(TextBlock.FontFamilyProperty, "iranSans");

        _note = new Border
        {
            Child = _noteText,
            Padding = new Thickness(12, 4, 12, 5),
            CornerRadius = new CornerRadius(13),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1F, 0x29, 0x37)),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        _pillText = new TextBlock { FontSize = 11.5 };
        _pillText.SetResourceReference(TextBlock.FontFamilyProperty, "iranSans");

        _pill = new Border
        {
            Child = _pillText,
            Padding = new Thickness(8, 1, 8, 2),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        _pill.SetResourceReference(Border.BackgroundProperty, LightBrush);

        overlay.Children.Add(_note);
        overlay.Children.Add(_pill);
    }

    /// <summary>Shows the note at the top middle of the overlay.</summary>
    public void ShowNote(string text, FlowDirection direction)
    {
        _noteText.Text = text;
        _noteText.FlowDirection = direction;

        _note.Visibility = Visibility.Visible;

        _note.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Canvas.SetLeft(_note, System.Math.Max(4, (_overlay.ActualWidth - _note.DesiredSize.Width) / 2));
        Canvas.SetTop(_note, 10);
    }

    /// <summary>Lights the drawing whose parts are <paramref name="parts"/> (on the overlay) and puts its pill beside <paramref name="pointer"/>.</summary>
    public void ShowLit(IReadOnlyList<IReadOnlyList<Point>> parts, Color colour, string label, Point pointer, FlowDirection direction)
    {
        while (_glow.Count < parts.Count)
        {
            var glow = new Polyline { StrokeThickness = 10, Opacity = .45, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };

            _overlay.Children.Insert(0, glow);

            _glow.Add(glow);
        }

        var brush = new SolidColorBrush(colour);

        for (int i = 0; i < _glow.Count; i++)
        {
            if (i < parts.Count)
            {
                _glow[i].Points = new PointCollection(parts[i]);
                _glow[i].Stroke = brush;
                _glow[i].Visibility = Visibility.Visible;
            }
            else
            {
                _glow[i].Visibility = Visibility.Collapsed;
            }
        }

        _pillText.Text = label;
        _pillText.FlowDirection = direction;
        _pillText.Foreground = brush;
        _pill.BorderBrush = brush;

        Canvas.SetLeft(_pill, pointer.X + 16);
        Canvas.SetTop(_pill, pointer.Y - 30);

        _pill.Visibility = Visibility.Visible;

        LitLabel = label;
    }

    public void HideLit()
    {
        foreach (var glow in _glow)
            glow.Visibility = Visibility.Collapsed;

        _pill.Visibility = Visibility.Collapsed;

        LitLabel = null;
    }

    /// <summary>Takes everything away.</summary>
    public void Hide()
    {
        HideLit();

        _note.Visibility = Visibility.Collapsed;
    }

    /// <summary>The pill's text while a drawing is lit, else null; for tests.</summary>
    public string? LitLabel { get; private set; }

    /// <summary>True while the note is shown; for tests.</summary>
    public bool IsNoteShown => _note.Visibility == Visibility.Visible;
}
