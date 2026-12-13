using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using MahApps.Metro.IconPacks;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The small box of an offset being set: its distance in ground metres, which follows the pointer until a value is
/// typed, and a button for the other side. It looks and behaves as <see cref="PositionBox"/> does (the same field,
/// frame, wheel steps and drag), with no percentage: an offset has no whole to be a part of.
/// <para>
/// It only holds what is typed. It does not know the shape or offset it: it asks through <see cref="Changed"/>,
/// <see cref="Commit"/>, <see cref="OtherSide"/> and <see cref="Closed"/>. It is put on the map by the map.
/// </para>
/// </summary>
public sealed class OffsetBox : Border
{
    private readonly MapNumberField _distance;

    // true while the field is filled in by the box itself, not typed
    private bool _isWriting;

    public OffsetBox()
    {
        var localization = LocalizationManager.Instance;

        FlowDirection = localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        MapBoxChrome.Frame(this);

        _distance = new MapNumberField("m");

        var otherSideContent = new StackPanel { Orientation = Orientation.Horizontal };

        otherSideContent.Children.Add(new PackIconMaterial { Kind = PackIconMaterialKind.SwapVertical, Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center });
        otherSideContent.Children.Add(new TextBlock { Text = localization["mapPanel_offset_otherSide"], Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

        var otherSide = new Button
        {
            Content = otherSideContent,
            Padding = new Thickness(7, 0, 7, 0),
            Margin = new Thickness(6, 0, 0, 0),
        };

        MapBoxChrome.Styled(otherSide);

        otherSide.Click += (s, e) => OtherSide?.Invoke();

        var rows = new StackPanel();

        rows.Children.Add(MapBoxChrome.Row(localization["mapPanel_position_distance"], _distance, otherSide));
        rows.Children.Add(MapBoxChrome.Hint(localization["mapPanel_offset_hint"]));

        Child = rows;

        _distance.Box.TextChanged += (s, e) => Typed();

        PreviewKeyDown += OnPreviewKeyDown;

        // the wheel over the field changes its number; anywhere on the box it is the box's, so the map does not zoom
        PreviewMouseWheel += OnPreviewMouseWheel;

        MapBoxChrome.MakeDraggable(this, DragOffset);
    }

    /// <summary>A value was typed or taken away: the offset is to be shown again.</summary>
    public Action? Changed;

    /// <summary>Enter: place the offset. Returns false when it could not be placed.</summary>
    public Func<bool>? Commit;

    /// <summary>The button: the offset goes to the other side of the shape.</summary>
    public Action? OtherSide;

    /// <summary>The box is done with: Esc.</summary>
    public Action? Closed;

    /// <summary>How far the box was dragged from where it was put; whoever puts the box on the map adds this to its transform.</summary>
    public TranslateTransform DragOffset { get; } = new();

    /// <summary>True once a value was typed: the pointer gives only the side from then on, until the field is emptied.</summary>
    public bool HasTyped { get; private set; }

    /// <summary>The typed distance in ground metres; null while nothing is typed or what is typed is not a distance.</summary>
    public double? TypedMetres => HasTyped && MapNumberField.Parse(_distance.Box.Text) is var value && value > 0 ? value : null;

    /// <summary>The field's text; setting it is typing; for tests.</summary>
    public string DistanceText
    {
        get => _distance.Box.Text;
        set => _distance.Box.Text = value;
    }

    /// <summary>True while the field is framed as not usable; for tests.</summary>
    public bool IsShownInvalid { get; private set; }

    /// <summary>Shows the distance the pointer gives (ground metres); left alone while a value is typed.</summary>
    public void ShowDistance(double metres)
    {
        if (HasTyped)
            return;

        _isWriting = true;

        _distance.Box.Text = MapNumberField.FormatMetres(metres);

        _isWriting = false;
    }

    /// <summary>Frames the field as not usable: the typed value is no distance, or the shape has no room for it.</summary>
    public void ShowValidity(bool isValid)
    {
        IsShownInvalid = !isValid;

        _distance.ShowFrame(!isValid);
    }

    /// <summary>
    /// Starts typing with <paramref name="character"/> as the first character and takes the keyboard focus: for a
    /// digit pressed while the focus is still on the map.
    /// </summary>
    public void BeginTyping(char character)
    {
        _distance.Box.Focus();

        _distance.Box.Text = character.ToString();

        _distance.Box.CaretIndex = _distance.Box.Text.Length;
    }

    /// <summary>Forgets what was typed: the pointer gives the distance again.</summary>
    public void ClearTyped()
    {
        HasTyped = false;

        ShowValidity(true);

        Changed?.Invoke();
    }

    /// <summary>
    /// Changes the distance by <paramref name="steps"/> times <paramref name="step"/> metres, as the mouse wheel over
    /// the field does: one notch is 1, with Ctrl 10, with Shift 0.1. The number goes to the next multiple of the
    /// step, and stays as it is where the next one would be zero or less. It counts as typed.
    /// </summary>
    public void StepBy(int steps, double step = 1.0)
    {
        if (steps == 0 || !(step > 0))
            return;

        var current = MapNumberField.Parse(_distance.Box.Text);

        if (double.IsNaN(current))
            current = 0;

        // a tolerance, so that a number already on a multiple moves a whole step
        var position = current / step;

        var next = (steps > 0 ? Math.Floor(position + 1e-6) + steps : Math.Ceiling(position - 1e-6) + steps) * step;

        if (!(next > 0))
            return;

        _distance.Box.Text = MapNumberField.FormatMetres(next);

        _distance.Box.CaretIndex = _distance.Box.Text.Length;
    }

    private void Typed()
    {
        if (_isWriting)
            return;

        // an emptied field gives the distance back to the pointer
        HasTyped = !string.IsNullOrWhiteSpace(_distance.Box.Text);

        ShowValidity(!HasTyped || TypedMetres is not null);

        Changed?.Invoke();
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;

        if (!_distance.Frame.IsMouseOver)
            return;

        var modifiers = Keyboard.Modifiers;

        StepBy(e.Delta > 0 ? 1 : -1, modifiers.HasFlag(ModifierKeys.Control) ? 10.0 : modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1.0);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;

            Closed?.Invoke();
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is TextBox)
        {
            e.Handled = true;

            Commit?.Invoke();
        }
    }
}
