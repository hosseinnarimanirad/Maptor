using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// A number field with its unit inside its frame, for the small boxes typed in on the map (<see cref="PositionBox"/>,
/// <see cref="MapValueBox"/>). The frame is drawn here, and the text box inside has none of its own, so the field looks
/// the same under any theme; the frame turns to the accent colour with the focus and to the invalid colour for a
/// value that cannot be used. It also reads and writes the numbers of those boxes.
/// </summary>
internal sealed class MapNumberField
{
    private const string InvalidBrush = "IRI.Maptor.Brushes.Invalid";
    private const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";
    private const string MutedBrush = "IRI.Maptor.Brushes.Muted";
    private const string SolidSurfaceBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string FieldBorderBrush = "IRI.Maptor.Brushes.Surface.Border";
    private const string AccentBrush = "MahApps.Brushes.Highlight";

    public MapNumberField(string unit)
    {
        Box = new TextBox
        {
            Width = 66,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Template = PlainTemplate(),
        };

        Box.SetResourceReference(TextBox.ForegroundProperty, TextBrush);
        Box.SetResourceReference(TextBox.CaretBrushProperty, TextBrush);

        var unitText = new TextBlock { Text = unit, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        unitText.SetResourceReference(TextBlock.ForegroundProperty, MutedBrush);

        var content = new StackPanel { Orientation = Orientation.Horizontal };

        content.Children.Add(Box);
        content.Children.Add(unitText);

        Frame = new Border
        {
            Child = content,
            Height = MapBoxChrome.RowHeight,
            Padding = new Thickness(7, 0, 7, 0),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            // numbers read left to right in every language
            FlowDirection = FlowDirection.LeftToRight,
            Cursor = Cursors.IBeam,
        };

        Frame.SetResourceReference(Border.BackgroundProperty, SolidSurfaceBrush);

        // a click anywhere in the frame goes to the text
        Frame.MouseLeftButtonDown += (s, e) => { e.Handled = true; Box.Focus(); };

        Box.GotKeyboardFocus += (s, e) => ShowFrame(_isInvalid);
        Box.LostKeyboardFocus += (s, e) => ShowFrame(_isInvalid);

        ShowFrame(false);
    }

    public TextBox Box { get; }

    public Border Frame { get; }

    private bool _isInvalid;

    public void ShowFrame(bool isInvalid)
    {
        _isInvalid = isInvalid;

        Frame.SetResourceReference(Border.BorderBrushProperty, isInvalid ? InvalidBrush : Box.IsKeyboardFocused ? AccentBrush : FieldBorderBrush);
    }

    public static string FormatMetres(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>The number in <paramref name="text"/>, with Latin, Persian or Arabic digits and a point or a comma for the decimals; NaN when it is none.</summary>
    public static double Parse(string? text, bool allowsNegative = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return double.NaN;

        var latin = new StringBuilder(text.Length);

        foreach (var c in text.Trim())
        {
            latin.Append(c switch
            {
                >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
                >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
                ',' or '٫' or '،' => '.',
                // the minus of other keyboards
                '−' or '–' => '-',
                _ => c,
            });
        }

        var style = allowsNegative ? NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign : NumberStyles.AllowDecimalPoint;

        return double.TryParse(latin.ToString(), style, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;
    }

    // only the text: no frame, underline or watermark of a theme
    private static ControlTemplate PlainTemplate()
    {
        var host = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };

        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(UIElement.FocusableProperty, false);

        return new ControlTemplate(typeof(TextBox)) { VisualTree = host };
    }
}
