using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using IRI.Maptor.Presentation.Wpf.Controls;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The small box of one value being set on the map (the distance of an offset, the angle of a turn): the value
/// follows the pointer until one is typed, and an optional button beside it does one thing (the other side of an
/// offset). It looks and behaves as <see cref="PositionBox"/> does (the same field, frame, wheel steps and drag).
/// <para>
/// It only holds what is typed. It does not know the shape or change it: it asks through <see cref="Changed"/>,
/// <see cref="Commit"/>, <see cref="ButtonPressed"/> and <see cref="Closed"/>. It is put on the map by the map.
/// </para>
/// </summary>
public sealed class MapValueBox : Border
{
    private readonly MapNumberField _field;

    // true when the value may be zero or less (an angle); false for a distance
    private readonly bool _allowsNegative;

    // true while the field is filled in by the box itself, not typed
    private bool _isWriting;

    /// <param name="label">The name of the value, before its field.</param>
    /// <param name="unit">Its unit, inside the field ("m", "°").</param>
    /// <param name="hint">The line under the row: the keys.</param>
    /// <param name="buttonText">The text of the button after the field; null for no button.</param>
    /// <param name="allowsNegative">True when the value may be zero or less (an angle); false for a distance.</param>
    public MapValueBox(string label, string unit, string hint, string? buttonText = null, bool allowsNegative = false)
    {
        _allowsNegative = allowsNegative;

        FlowDirection = LocalizationManager.Instance.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        MapBoxChrome.Frame(this);

        _field = new MapNumberField(unit);

        FrameworkElement last = new Border();

        if (buttonText is not null)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };

            content.Children.Add(new MaptorIcon { Kind = MaptorIconKind.SwitchOffsetSide, Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock { Text = buttonText, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

            var button = new Button
            {
                Content = content,
                Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(6, 0, 0, 0),
            };

            MapBoxChrome.Styled(button);

            button.Click += (s, e) => ButtonPressed?.Invoke();

            last = button;
        }

        var rows = new StackPanel();

        rows.Children.Add(MapBoxChrome.Row(label, _field, last));
        rows.Children.Add(MapBoxChrome.Hint(hint));

        Child = rows;

        _field.Box.TextChanged += (s, e) => Typed();

        PreviewKeyDown += OnPreviewKeyDown;

        // the wheel over the field changes its number; anywhere on the box it is the box's, so the map does not zoom
        PreviewMouseWheel += OnPreviewMouseWheel;

        MapBoxChrome.MakeDraggable(this, DragOffset);
    }

    /// <summary>A value was typed or taken away: the change is to be shown again.</summary>
    public Action? Changed;

    /// <summary>Enter: make the change. Returns false when it could not be made.</summary>
    public Func<bool>? Commit;

    /// <summary>The button was pressed.</summary>
    public Action? ButtonPressed;

    /// <summary>The box is done with: Esc.</summary>
    public Action? Closed;

    /// <summary>How far the box was dragged from where it was put; whoever puts the box on the map adds this to its transform.</summary>
    public TranslateTransform DragOffset { get; } = new();

    /// <summary>True once a value was typed: the pointer gives only the side from then on, until the field is emptied.</summary>
    public bool HasTyped { get; private set; }

    /// <summary>The typed value; null while nothing is typed or what is typed cannot be used (not a number; zero or less where that is not allowed).</summary>
    public double? TypedValue => HasTyped && Parse(_field.Box.Text) is var value && (_allowsNegative ? !double.IsNaN(value) : value > 0) ? value : null;

    /// <summary>The field's text; setting it is typing; for tests.</summary>
    public string ValueText
    {
        get => _field.Box.Text;
        set => _field.Box.Text = value;
    }

    /// <summary>True while the field is framed as not usable; for tests.</summary>
    public bool IsShownInvalid { get; private set; }

    /// <summary>Shows the value the pointer gives; left alone while a value is typed.</summary>
    public void ShowValue(double value)
    {
        if (HasTyped)
            return;

        _isWriting = true;

        _field.Box.Text = MapNumberField.FormatMetres(value);

        _isWriting = false;
    }

    /// <summary>Frames the field as not usable: the typed value is none, or the shape has no room for it.</summary>
    public void ShowValidity(bool isValid)
    {
        IsShownInvalid = !isValid;

        _field.ShowFrame(!isValid);
    }

    /// <summary>
    /// Starts typing with <paramref name="character"/> as the first character and takes the keyboard focus: for a
    /// digit pressed while the focus is still on the map.
    /// </summary>
    public void BeginTyping(char character)
    {
        _field.Box.Focus();

        _field.Box.Text = character.ToString();

        _field.Box.CaretIndex = _field.Box.Text.Length;
    }

    /// <summary>Forgets what was typed: the pointer gives the distance again.</summary>
    public void ClearTyped()
    {
        HasTyped = false;

        ShowValidity(true);

        Changed?.Invoke();
    }

    /// <summary>
    /// Changes the value by <paramref name="steps"/> times <paramref name="step"/>, as the mouse wheel over the field
    /// does: one notch is 1, with Ctrl 10, with Shift 0.1. The number goes to the next multiple of the step, and
    /// stays as it is where the next one would be zero or less and that is not allowed. It counts as typed.
    /// </summary>
    public void StepBy(int steps, double step = 1.0)
    {
        if (steps == 0 || !(step > 0))
            return;

        var current = Parse(_field.Box.Text);

        if (double.IsNaN(current))
            current = 0;

        // a tolerance, so that a number already on a multiple moves a whole step
        var position = current / step;

        var next = (steps > 0 ? Math.Floor(position + 1e-6) + steps : Math.Ceiling(position - 1e-6) + steps) * step;

        if (!_allowsNegative && !(next > 0))
            return;

        _field.Box.Text = MapNumberField.FormatMetres(next);

        _field.Box.CaretIndex = _field.Box.Text.Length;
    }

    private void Typed()
    {
        if (_isWriting)
            return;

        // an emptied field gives the distance back to the pointer
        HasTyped = !string.IsNullOrWhiteSpace(_field.Box.Text);

        ShowValidity(!HasTyped || TypedValue is not null);

        Changed?.Invoke();
    }

    private double Parse(string? text) => MapNumberField.Parse(text, _allowsNegative);

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;

        if (!_field.Frame.IsMouseOver)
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
