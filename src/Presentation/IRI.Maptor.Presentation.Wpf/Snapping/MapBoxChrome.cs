using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using IRI.Maptor.Presentation.Wpf.Helpers;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The look and the drag shared by the small boxes on the map that take the mouse (<see cref="PositionBox"/>,
/// <see cref="MapValueBox"/>, <see cref="MapPickBar"/>): the opaque frame, a row of a name, a field and what follows it, Maptor's button at the
/// height of the rows, the hint under the rows, and dragging the box by its background. It holds no values.
/// </summary>
internal static class MapBoxChrome
{
    public const double RowHeight = 26;

    public const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";
    public const string MutedBrush = "IRI.Maptor.Brushes.Muted";
    private const string SolidSurfaceBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string FieldBorderBrush = "IRI.Maptor.Brushes.Surface.Border";

    private static readonly Uri ButtonStyles = new("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.Button.xaml");

    private const string ButtonStyleKey = "IRI.Maptor.Styles.Button.Secondary";

    private const string PrimaryButtonStyleKey = "IRI.Maptor.Styles.Button.Primary";

    /// <summary>The frame of a box and what it owns of the keyboard: opaque, sharp, and Enter and the like are its own while the focus is in it.</summary>
    public static void Frame(Border box)
    {
        // the buttons of Maptor (a grey outline, flat), at the height of the rows
        box.Resources.MergedDictionaries.Add(new SharedResourceDictionary { Source = ButtonStyles });

        box.Padding = new Thickness(8, 6, 8, 7);
        box.CornerRadius = new CornerRadius(5);
        box.BorderThickness = new Thickness(1);

        // a panel that is typed in: fully opaque, so the map does not show through and dim it
        box.SetResourceReference(Border.BackgroundProperty, SolidSurfaceBrush);
        box.SetResourceReference(Border.BorderBrushProperty, FieldBorderBrush);

        // flat, with no shadow: an effect draws the box through a bitmap, which blurs its text; whole pixels keep it sharp
        box.UseLayoutRounding = true;
        box.SnapsToDevicePixels = true;

        // Enter, Delete and the like belong to the box while the focus is in it, not to the edit on the map
        MapKeyScope.SetIsOwnScope(box, true);
    }

    /// <summary>A Maptor button at the height of the rows; the primary one is the button that ends the step.</summary>
    public static void Styled(Button button, bool isPrimary = false)
    {
        button.SetResourceReference(FrameworkElement.StyleProperty, isPrimary ? PrimaryButtonStyleKey : ButtonStyleKey);

        button.Height = RowHeight;
        button.MinHeight = RowHeight;
        button.MinWidth = 0;
        button.Focusable = false;
    }

    public static FrameworkElement Row(string label, MapNumberField field, FrameworkElement last)
    {
        var name = new TextBlock { Text = label, MinWidth = 58, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };

        row.Children.Add(name);
        row.Children.Add(field.Frame);
        row.Children.Add(last);

        return row;
    }

    public static TextBlock Hint(string text)
    {
        var hint = new TextBlock { Text = text, FontSize = 11, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
        hint.SetResourceReference(TextBlock.ForegroundProperty, MutedBrush);

        return hint;
    }

    /// <summary>
    /// A press in the box is the box's: it must not pan the map or take the box away. On its background (not on a
    /// field or a button, which take their own presses) it drags the box: <paramref name="offset"/> is changed, and
    /// whoever puts the box on the map adds it to the box's transform.
    /// </summary>
    public static void MakeDraggable(Border box, TranslateTransform offset)
    {
        // where the pointer was, in the parent's coordinates, at the last step of a drag; null while none is on
        Point? dragFrom = null;

        box.Cursor = Cursors.SizeAll;

        box.MouseDown += (s, e) =>
        {
            e.Handled = true;

            if (e.ChangedButton != MouseButton.Left || VisualTreeHelper.GetParent(box) is not IInputElement parent || !box.CaptureMouse())
                return;

            dragFrom = e.GetPosition(parent);
        };

        box.MouseMove += (s, e) =>
        {
            if (dragFrom is not { } from || VisualTreeHelper.GetParent(box) is not IInputElement parent)
                return;

            e.Handled = true;

            var now = e.GetPosition(parent);

            offset.X += now.X - from.X;
            offset.Y += now.Y - from.Y;

            dragFrom = now;
        };

        box.MouseUp += (s, e) =>
        {
            e.Handled = true;

            if (dragFrom is null)
                return;

            dragFrom = null;

            box.ReleaseMouseCapture();
        };

        box.LostMouseCapture += (s, e) => dragFrom = null;
    }
}
