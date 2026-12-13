using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using MahApps.Metro.IconPacks;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Layers;

using IRI.Maptor.Presentation.Wpf.Models;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>Where a vertex is asked to be on its line: a ground distance from one end of the edge it is on, or of the whole line.</summary>
/// <param name="WholeLine">True to measure along the whole line, false along the edge between the vertex's two neighbours.</param>
/// <param name="FromEnd">True to measure from the end (the next vertex, or the line's last point), false from the start.</param>
/// <param name="Metres">The ground distance from there.</param>
public readonly record struct PositionRequest(bool WholeLine, bool FromEnd, double Metres);

/// <summary>
/// The small box beside a vertex that lies on its line: its distance from the neighbouring vertex and the same as a
/// percentage, either of which can be typed; a button to measure from the other end; a switch between the edge and
/// the whole line; and, when the line may be split, a button that splits it there.
/// <para>
/// It only holds what is typed and turns one value into the other from the length it is told. It does not know the
/// line, move the vertex or split: it asks through <see cref="Changed"/>, <see cref="Commit"/>, <see cref="Split"/>
/// and <see cref="Closed"/>. It is put on the map by the map, like the right-click options.
/// </para>
/// </summary>
public sealed class PositionBox : Border
{
    private const string InvalidBrush = "IRI.Maptor.Brushes.Invalid";
    private const string TextBrush = "IRI.Maptor.Brushes.OnMap.Text";

    private const string MutedBrush = "IRI.Maptor.Brushes.Muted";

    // the opaque white of things on the map
    private const string SolidSurfaceBrush = "IRI.Maptor.Brushes.OnMap.HandleFill";
    private const string FieldBorderBrush = "IRI.Maptor.Brushes.Surface.Border";
    private const string AccentBrush = "MahApps.Brushes.Highlight";
    // the fill of the choice that is on, and the ink the design system gives for text on that fill
    private const string ChoiceFillBrush = "MahApps.Brushes.Accent";
    private const string OnAccentBrush = "IRI.Maptor.Brushes.OnAccent.Text";

    private readonly Func<bool, double> _totalLength;
    private readonly Func<bool, bool, double> _currentDistance;

    private readonly Field _distance;
    private readonly Field _percent;
    private readonly TextBlock _otherEndText;
    private readonly Border _edgeChoice;
    private readonly Border _lineChoice;
    private readonly StackPanel? _split;

    private readonly string _fromStartText;
    private readonly string _fromEndText;

    // the distance in force: what is typed when it is valid, else where the vertex is
    private double _metres;

    private bool _isValid = true;

    // the field whose typed value is not a place on the line, if any
    private Field? _invalidField;

    // true while a field is filled in by the box itself, not typed
    private bool _isWriting;

    // which field typing starts in, kept from one box to the next
    private static bool _typePercent;

    /// <param name="canSplit">True when the line can be split at the vertex: the Split button is shown.</param>
    /// <param name="canUseWholeLine">True when the distance can be measured along the whole line too (a line, not a ring).</param>
    /// <param name="totalLength">The ground length of the edge between the vertex's neighbours (false) or of the whole line (true).</param>
    /// <param name="currentDistance">Where the vertex is now: its ground distance along the edge or the whole line (first argument), from the start or the end (second).</param>
    public PositionBox(bool canSplit, bool canUseWholeLine, Func<bool, double> totalLength, Func<bool, bool, double> currentDistance)
    {
        _totalLength = totalLength ?? throw new ArgumentNullException(nameof(totalLength));
        _currentDistance = currentDistance ?? throw new ArgumentNullException(nameof(currentDistance));

        var localization = LocalizationManager.Instance;

        FlowDirection = localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        _fromStartText = localization["mapPanel_position_fromStart"];
        _fromEndText = localization["mapPanel_position_fromEnd"];

        _distance = new Field("m");
        _percent = new Field("%");

        // which end the distance is taken from, and the way to the other one
        _otherEndText = new TextBlock { Text = _fromStartText, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

        var otherEndContent = new StackPanel { Orientation = Orientation.Horizontal };

        otherEndContent.Children.Add(new PackIconMaterial { Kind = PackIconMaterialKind.SwapHorizontal, Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center });
        otherEndContent.Children.Add(_otherEndText);

        // the buttons of Maptor (a grey outline, flat), at the height of the rows
        Resources.MergedDictionaries.Add(new IRI.Maptor.Presentation.Wpf.Helpers.SharedResourceDictionary { Source = ButtonStyles });

        var otherEnd = new Button
        {
            Content = otherEndContent,
            ToolTip = localization["mapPanel_position_otherEnd"],
            Padding = new Thickness(7, 0, 7, 0),
            Margin = new Thickness(6, 0, 0, 0),
        };

        Styled(otherEnd);

        // the edge between the two neighbours, or the whole line: one of the two is on
        _edgeChoice = Choice(localization["mapPanel_position_segment"], isFirst: true);
        _lineChoice = Choice(localization["mapPanel_position_wholeLine"], isFirst: false);

        var scope = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(6, 0, 0, 0),
            Visibility = canUseWholeLine ? Visibility.Visible : Visibility.Collapsed,
        };

        scope.Children.Add(_edgeChoice);
        scope.Children.Add(_lineChoice);

        _edgeChoice.MouseLeftButtonDown += (s, e) => { e.Handled = true; WholeLine = false; };
        _lineChoice.MouseLeftButtonDown += (s, e) => { e.Handled = true; WholeLine = true; };

        var rows = new StackPanel();

        rows.Children.Add(Row(localization["mapPanel_position_distance"], _distance, otherEnd));
        rows.Children.Add(Row(localization["mapPanel_position_percent"], _percent, scope));

        if (canSplit)
        {
            // the two ways to cut: the line stays one feature and gains a part, or its two sides become two features
            Button SplitButton(string icon, string text, bool intoFeatures)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };

                var symbol = new System.Windows.Shapes.Path
                {
                    Data = System.Windows.Media.Geometry.Parse(icon),
                    Width = 14,
                    Height = 14,
                    Stretch = System.Windows.Media.Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center,
                    FlowDirection = FlowDirection.LeftToRight,
                };

                symbol.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, TextBrush);

                content.Children.Add(symbol);
                content.Children.Add(new TextBlock { Text = text, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

                var button = new Button
                {
                    Content = content,
                    Padding = new Thickness(8, 0, 8, 0),
                    Margin = new Thickness(6, 4, 0, 0),
                };

                Styled(button);

                button.Click += (s, e) => SplitNow(intoFeatures);

                return button;
            }

            _split = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            _split.Children.Add(SplitButton(EditIcons.SplitIntoParts, localization["mapPanel_edit_splitIntoParts"], intoFeatures: false));
            _split.Children.Add(SplitButton(EditIcons.SplitIntoFeatures, localization["mapPanel_edit_splitIntoFeatures"], intoFeatures: true));

            rows.Children.Add(_split);
        }

        var hint = new TextBlock { Text = localization["mapPanel_position_hint"], FontSize = 11, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
        hint.SetResourceReference(TextBlock.ForegroundProperty, MutedBrush);

        rows.Children.Add(hint);

        Child = rows;
        Padding = new Thickness(8, 6, 8, 7);
        CornerRadius = new CornerRadius(5);
        BorderThickness = new Thickness(1);

        // a panel that is typed in: fully opaque, so the map does not show through and dim it
        SetResourceReference(BackgroundProperty, SolidSurfaceBrush);
        SetResourceReference(BorderBrushProperty, FieldBorderBrush);

        // flat, with no shadow: an effect draws the box through a bitmap, which blurs its text; whole pixels keep it sharp
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        // Enter, Delete and the like belong to the box while the focus is in it, not to the edit on the map
        MapKeyScope.SetIsOwnScope(this, true);

        _distance.Box.TextChanged += (s, e) => Typed(isPercent: false);
        _percent.Box.TextChanged += (s, e) => Typed(isPercent: true);

        _distance.Box.GotKeyboardFocus += (s, e) => _typePercent = false;
        _percent.Box.GotKeyboardFocus += (s, e) => _typePercent = true;

        otherEnd.Click += (s, e) => FromEnd = !FromEnd;

        PreviewKeyDown += OnPreviewKeyDown;

        // the wheel over a field changes its number; anywhere on the box it is the box's, so the map does not zoom
        PreviewMouseWheel += OnPreviewMouseWheel;

        // a press in the box is the box's: it must not pan the map or take the box away. On its background (not
        // on a field or a button, which take their own presses) it drags the box.
        Cursor = Cursors.SizeAll;

        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        LostMouseCapture += (s, e) => _dragFrom = null;

        ShowScope();

        Refresh();
    }

    /// <summary>A valid value was typed, or the end or the scope changed: where the vertex would go; null when what is typed is not a place on the line.</summary>
    public Action<PositionRequest?>? Changed;

    /// <summary>Enter: put the vertex where the box says. Returns false when it could not be put there.</summary>
    public Func<PositionRequest, bool>? Commit;

    /// <summary>
    /// A Split button: put the vertex where the box says and split the line there, into parts (false) or into
    /// features (true). Returns false when it could not.
    /// </summary>
    public Func<PositionRequest, bool, bool>? Split;

    /// <summary>The box is done with: Esc, or after a commit or a split.</summary>
    public Action? Closed;

    /// <summary>True once a value was typed: the vertex is asked to move only then (measuring from the other end keeps the place).</summary>
    public bool HasTyped { get; private set; }

    private bool _fromEnd;

    /// <summary>True when the distance is measured from the end of the edge or line. Changing it keeps the place.</summary>
    public bool FromEnd
    {
        get => _fromEnd;
        set
        {
            if (_fromEnd == value)
                return;

            _fromEnd = value;

            _otherEndText.Text = value ? _fromEndText : _fromStartText;

            // the same place, measured from the other side
            if (_isValid)
                _metres = _totalLength(WholeLine) - _metres;

            WriteFields();

            RaiseChanged();
        }
    }

    private bool _wholeLine;

    /// <summary>True when the distance is measured along the whole line. Changing it starts again from where the vertex is.</summary>
    public bool WholeLine
    {
        get => _wholeLine;
        set
        {
            if (_wholeLine == value || _lineChoice.Visibility != Visibility.Visible && value)
                return;

            _wholeLine = value;

            ShowScope();

            Refresh();

            RaiseChanged();
        }
    }

    /// <summary>The text of the button that changes the end the distance is taken from: which end it is now.</summary>
    public string FromText => _otherEndText.Text;

    public string DistanceText
    {
        get => _distance.Box.Text;
        set => _distance.Box.Text = value;
    }

    /// <summary>The frame of the percent field, to point the mouse at; for tests.</summary>
    public FrameworkElement PercentField => _percent.Frame;

    public string PercentText
    {
        get => _percent.Box.Text;
        set => _percent.Box.Text = value;
    }

    /// <summary>True when what the box shows is a place on the line.</summary>
    public bool IsValid => _isValid;

    /// <summary>What the box asks for now; null while what is typed is not a place on the line.</summary>
    public PositionRequest? Request => _isValid ? new PositionRequest(WholeLine, FromEnd, _metres) : null;

    /// <summary>Fills the fields in again from where the vertex is now and forgets what was typed.</summary>
    public void Refresh()
    {
        _metres = _currentDistance(WholeLine, FromEnd);

        HasTyped = false;

        WriteFields();
    }

    /// <summary>
    /// Starts typing in the field used last (the distance at first) with <paramref name="character"/> as its first
    /// character, and takes the keyboard focus: for a digit pressed while the focus is still on the map.
    /// </summary>
    public void BeginTyping(char character)
    {
        var field = (_typePercent ? _percent : _distance).Box;

        field.Focus();

        field.Text = character.ToString();

        field.CaretIndex = field.Text.Length;
    }

    /// <summary>What Enter does: asks for the vertex to be put where the box says, then closes. False when the value is not valid or it could not be done.</summary>
    public bool CommitNow()
    {
        if (Request is not { } request)
            return false;

        if (HasTyped && Commit?.Invoke(request) != true)
            return false;

        Closed?.Invoke();

        return true;
    }

    /// <summary>What a Split button does: into parts, or into features. False when the value is not valid or it could not be done.</summary>
    public bool SplitNow(bool intoFeatures = false)
    {
        if (_split is null || Request is not { } request || Split?.Invoke(request, intoFeatures) != true)
            return false;

        Closed?.Invoke();

        return true;
    }

    /// <summary>
    /// How far the box was dragged from where it was put. Whoever puts the box on the map adds this to the box's
    /// transform; the box only changes it.
    /// </summary>
    public TranslateTransform DragOffset { get; } = new();

    // where the pointer was, in the parent's coordinates, at the last step of a drag; null while none is on
    private Point? _dragFrom;

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        if (e.ChangedButton != MouseButton.Left || VisualParent is not IInputElement parent || !CaptureMouse())
            return;

        _dragFrom = e.GetPosition(parent);
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragFrom is not { } from || VisualParent is not IInputElement parent)
            return;

        e.Handled = true;

        var now = e.GetPosition(parent);

        MoveBy(now - from);

        _dragFrom = now;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        if (_dragFrom is null)
            return;

        _dragFrom = null;

        ReleaseMouseCapture();
    }

    /// <summary>Moves the box by <paramref name="offset"/> pixels, as a drag does.</summary>
    public void MoveBy(Vector offset)
    {
        DragOffset.X += offset.X;
        DragOffset.Y += offset.Y;
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;

        var isPercent = _percent.Frame.IsMouseOver;

        if (!isPercent && !_distance.Frame.IsMouseOver)
            return;

        var modifiers = Keyboard.Modifiers;

        var step = modifiers.HasFlag(ModifierKeys.Control) ? 10.0 : modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1.0;

        StepBy(isPercent, e.Delta > 0 ? 1 : -1, step);
    }

    /// <summary>
    /// Changes the distance (metres) or the percent by <paramref name="steps"/> times <paramref name="step"/>, as
    /// the mouse wheel over that field does: one notch is 1, with Ctrl 10, with Shift 0.1. The number goes to the
    /// next multiple of the step (60.37 goes to 61, then 62), and stays as it is where the next one would be at
    /// or beyond an end of the line. Like a typed value, it is shown on the map and kept by Enter or Split.
    /// </summary>
    public void StepBy(bool isPercent, int steps, double step = 1.0)
    {
        if (steps == 0 || !(step > 0))
            return;

        var total = _totalLength(WholeLine);

        if (!(total > 0))
            return;

        var field = (isPercent ? _percent : _distance).Box;

        var current = Parse(field.Text);

        // nothing usable in the field: start from where the vertex is
        if (double.IsNaN(current))
            current = isPercent ? _metres / total * 100.0 : _metres;

        // a tolerance, so that a number already on a multiple moves a whole step
        var position = current / step;

        var next = (steps > 0 ? Math.Floor(position + 1e-6) + steps : Math.Ceiling(position - 1e-6) + steps) * step;

        var metres = isPercent ? next / 100.0 * total : next;

        if (!(metres > 0 && metres < total))
            return;

        field.Text = isPercent ? FormatPercent(next) : FormatMetres(next);

        field.CaretIndex = field.Text.Length;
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

            CommitNow();
        }
    }

    // the choice that is on is filled with the accent colour
    private void ShowScope()
    {
        foreach (var (choice, isOn) in new[] { (_edgeChoice, !_wholeLine), (_lineChoice, _wholeLine) })
        {
            var text = (TextBlock)choice.Child;

            if (isOn)
            {
                choice.SetResourceReference(BackgroundProperty, ChoiceFillBrush);
                text.SetResourceReference(TextBlock.ForegroundProperty, OnAccentBrush);
            }
            else
            {
                choice.Background = Brushes.Transparent;
                text.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);
            }
        }
    }

    private void Typed(bool isPercent)
    {
        if (_isWriting)
            return;

        HasTyped = true;

        var total = _totalLength(WholeLine);

        var value = Parse((isPercent ? _percent : _distance).Box.Text);

        var metres = isPercent ? value / 100.0 * total : value;

        _isValid = metres > 0 && metres < total;

        if (_isValid)
            _metres = metres;

        // the other field follows; the typed one is left as it was typed
        _isWriting = true;

        if (isPercent)
            _distance.Box.Text = _isValid ? FormatMetres(_metres) : string.Empty;
        else
            _percent.Box.Text = _isValid ? FormatPercent(_metres / total * 100.0) : string.Empty;

        _isWriting = false;

        ShowValidity(isPercent ? _percent : _distance);

        RaiseChanged();
    }

    private void WriteFields()
    {
        var total = _totalLength(WholeLine);

        _isValid = total > 0 && _metres > 0 && _metres < total;

        _isWriting = true;

        _distance.Box.Text = _isValid ? FormatMetres(_metres) : string.Empty;
        _percent.Box.Text = _isValid ? FormatPercent(_metres / total * 100.0) : string.Empty;

        _isWriting = false;

        ShowValidity(null);
    }

    private void ShowValidity(Field? typed)
    {
        _invalidField = _isValid ? null : typed;

        foreach (var field in new[] { _distance, _percent })
            field.ShowFrame(isInvalid: ReferenceEquals(field, _invalidField));

        if (_split is not null)
            _split.IsEnabled = _isValid;
    }

    private void RaiseChanged() => Changed?.Invoke(Request);

    private const double RowHeight = 26;

    private static readonly Uri ButtonStyles = new("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.Button.xaml");

    private const string ButtonStyleKey = "IRI.Maptor.Styles.Button.Secondary";

    // a Maptor button at the height of the rows
    private static void Styled(Button button)
    {
        button.SetResourceReference(StyleProperty, ButtonStyleKey);

        button.Height = RowHeight;
        button.MinHeight = RowHeight;
        button.MinWidth = 0;
        button.Focusable = false;
    }

    private static FrameworkElement Row(string label, Field field, FrameworkElement last)
    {
        var name = new TextBlock { Text = label, MinWidth = 58, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };

        row.Children.Add(name);
        row.Children.Add(field.Frame);
        row.Children.Add(last);

        return row;
    }

    private static Border Choice(string text, bool isFirst)
    {
        var choice = new Border
        {
            Child = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center },
            Height = RowHeight,
            Padding = new Thickness(8, 0, 8, 0),
            BorderThickness = isFirst ? new Thickness(1) : new Thickness(0, 1, 1, 1),
            CornerRadius = isFirst ? new CornerRadius(3, 0, 0, 3) : new CornerRadius(0, 3, 3, 0),
            Cursor = Cursors.Hand,
        };

        choice.SetResourceReference(BorderBrushProperty, FieldBorderBrush);

        return choice;
    }

    /// <summary>
    /// A number field with its unit inside its frame. The frame is drawn here, and the text box inside has none of
    /// its own, so the field looks the same under any theme; the frame turns to the accent colour with the focus
    /// and to the invalid colour for a value that cannot be used.
    /// </summary>
    private sealed class Field
    {
        public Field(string unit)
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
                Height = RowHeight,
                Padding = new Thickness(7, 0, 7, 0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                // numbers read left to right in every language
                FlowDirection = FlowDirection.LeftToRight,
                Cursor = Cursors.IBeam,
            };

            Frame.SetResourceReference(BackgroundProperty, SolidSurfaceBrush);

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

            Frame.SetResourceReference(BorderBrushProperty, isInvalid ? InvalidBrush : Box.IsKeyboardFocused ? AccentBrush : FieldBorderBrush);
        }

        // only the text: no frame, underline or watermark of a theme
        private static ControlTemplate PlainTemplate()
        {
            var host = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };

            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(FocusableProperty, false);

            return new ControlTemplate(typeof(TextBox)) { VisualTree = host };
        }
    }

    private static string FormatMetres(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string FormatPercent(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The number in <paramref name="text"/>, with Latin, Persian or Arabic digits and a point or a comma for the decimals; NaN when it is none.</summary>
    private static double Parse(string? text)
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
                _ => c,
            });
        }

        return double.TryParse(latin.ToString(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;
    }
}
