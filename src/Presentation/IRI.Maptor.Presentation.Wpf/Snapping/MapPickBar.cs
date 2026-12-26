using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The small bar at the top of the map while things are picked on it by clicks (the neighbours to align): what is
/// being done, a note (how to pick, how many are picked), and the buttons that end it, Apply and Cancel. It looks
/// as the boxes on the map do (<see cref="MapBoxChrome"/>) and is dragged by its background.
/// <para>
/// It only shows and asks: it does not know what is picked. It asks through <see cref="Applied"/> and
/// <see cref="Cancelled"/>, and is put on the map by the map.
/// </para>
/// </summary>
public sealed class MapPickBar : Border
{
    private readonly TextBlock _note;

    private readonly Button _apply;
    private readonly Button _cancel;

    /// <param name="title">What is being done.</param>
    /// <param name="applyText">The text of the button that applies the picks (Enter does the same).</param>
    /// <param name="cancelText">The text of the button that leaves with nothing changed (Esc does the same).</param>
    public MapPickBar(string title, string applyText, string cancelText)
    {
        FlowDirection = LocalizationManager.Instance.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        MapBoxChrome.Frame(this);

        var name = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.ForegroundProperty, MapBoxChrome.TextBrush);

        _note = new TextBlock { Margin = new Thickness(10, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        _note.SetResourceReference(TextBlock.ForegroundProperty, MapBoxChrome.MutedBrush);

        _apply = new Button { Content = applyText, Padding = new Thickness(10, 0, 10, 0), ToolTip = "Enter" };

        MapBoxChrome.Styled(_apply, isPrimary: true);

        _apply.Click += (s, e) => Applied?.Invoke();

        _cancel = new Button { Content = cancelText, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Esc" };

        MapBoxChrome.Styled(_cancel);

        _cancel.Click += (s, e) => Cancelled?.Invoke();

        var row = new StackPanel { Orientation = Orientation.Horizontal };

        row.Children.Add(name);
        row.Children.Add(_note);
        row.Children.Add(_apply);
        row.Children.Add(_cancel);

        Child = row;

        MapBoxChrome.MakeDraggable(this, DragOffset);
    }

    /// <summary>Apply was pressed.</summary>
    public Action? Applied;

    /// <summary>Cancel was pressed.</summary>
    public Action? Cancelled;

    /// <summary>How far the bar was dragged from where it was put; whoever puts the bar on the map adds this to its transform.</summary>
    public TranslateTransform DragOffset { get; } = new();

    /// <summary>The note beside the title.</summary>
    public string Note => _note.Text;

    /// <summary>True while Apply can be pressed.</summary>
    public bool CanApply => _apply.IsEnabled;

    /// <summary>The Apply button; for tests.</summary>
    public FrameworkElement ApplyButton => _apply;

    /// <summary>The Cancel button; for tests.</summary>
    public FrameworkElement CancelButton => _cancel;

    /// <summary>Shows the note and whether there is anything to apply.</summary>
    public void Show(string note, bool canApply)
    {
        _note.Text = note;

        _apply.IsEnabled = canApply;
    }
}
