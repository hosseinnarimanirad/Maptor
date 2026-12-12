using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The small tag beside a piece of an edited line that says what the piece becomes when the edit is accepted
/// ("keeps ID 57", "new"). It is drawn in the piece's colour: filled for the piece that stays the feature, outlined
/// for one that becomes a new feature, and that one can be clicked. It only shows and reports the click; which
/// piece keeps the ID is the edit's business.
/// </summary>
public sealed class PieceTag : Border
{
    private const string LightBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";

    // how far the tag stands off the line it is anchored on (its anchor is the middle of its bottom edge)
    private const double Gap = 9;

    // numbers and Latin words read the same in every language (as in the cursor box)
    private static readonly FontFamily TagFont = new("Segoe UI");

    /// <param name="text">What the piece becomes.</param>
    /// <param name="brushKey">The resource key of the piece's colour.</param>
    /// <param name="isKeeper">True for the piece that stays the feature: filled.</param>
    /// <param name="canClick">True when a click on the tag makes its piece the one that keeps the ID.</param>
    public PieceTag(string text, string brushKey, bool isKeeper, bool canClick)
    {
        Text = text;
        IsKeeper = isKeeper;
        CanClick = canClick && !isKeeper;

        var caption = new TextBlock { Text = text, FontSize = 11.5, FontFamily = TagFont, FontWeight = isKeeper ? FontWeights.SemiBold : FontWeights.Normal };

        var chip = new Border
        {
            Child = caption,
            Padding = new Thickness(8, 1, 8, 2),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1.5),
            Cursor = CanClick ? Cursors.Hand : Cursors.Arrow,
        };

        chip.SetResourceReference(Border.BorderBrushProperty, brushKey);

        if (isKeeper)
        {
            chip.SetResourceReference(Border.BackgroundProperty, brushKey);
            caption.SetResourceReference(TextBlock.ForegroundProperty, LightBrush);
        }
        else
        {
            chip.SetResourceReference(Border.BackgroundProperty, LightBrush);
            caption.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        }

        // a press on the tag is the tag's: it must not start a pan or take the vertex choice away
        chip.MouseLeftButtonDown += (s, e) => e.Handled = true;

        chip.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;

            if (CanClick)
                Clicked?.Invoke();
        };

        // only the chip takes the mouse: the gap under it lets clicks through to the line
        Child = chip;
        Padding = new Thickness(0, 0, 0, Gap);

        // the map puts an item of a point layer in place through this group, and expects a scale first
        RenderTransform = new TransformGroup { Children = { new ScaleTransform() } };
    }

    public string Text { get; }

    public bool IsKeeper { get; }

    public bool CanClick { get; }

    /// <summary>The tag of a piece that would become a new feature was clicked: that piece is to keep the ID.</summary>
    public Action? Clicked;

    /// <summary>Does what a click on the tag does; for tests.</summary>
    public void ClickNow()
    {
        if (CanClick)
            Clicked?.Invoke();
    }
}
