using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// A dark note at the top middle of the map that says what the user is doing and how it ends, while a step that
/// takes clicks on the map is on (merge drawings, a line drawn in an edit). It lives on the overlay canvas and takes
/// no mouse input.
/// </summary>
public sealed class MapNote
{
    private readonly Canvas _overlay;

    private readonly Border _note;
    private readonly TextBlock _text;

    public MapNote(Canvas overlay)
    {
        _overlay = overlay;

        _text = new TextBlock { FontSize = 12, Foreground = Brushes.White };
        _text.SetResourceReference(TextBlock.FontFamilyProperty, "iranSans");

        _note = new Border
        {
            Child = _text,
            Padding = new Thickness(12, 4, 12, 5),
            CornerRadius = new CornerRadius(13),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x1F, 0x29, 0x37)),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        overlay.Children.Add(_note);
    }

    /// <summary>The text while the note is shown, else null; for tests.</summary>
    public string? Text => IsShown ? _text.Text : null;

    public bool IsShown => _note.Visibility == Visibility.Visible;

    public void Show(string text, FlowDirection direction)
    {
        _text.Text = text;
        _text.FlowDirection = direction;

        _note.Visibility = Visibility.Visible;

        _note.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Canvas.SetLeft(_note, System.Math.Max(4, (_overlay.ActualWidth - _note.DesiredSize.Width) / 2));
        Canvas.SetTop(_note, 10);
    }

    public void Hide() => _note.Visibility = Visibility.Collapsed;
}
