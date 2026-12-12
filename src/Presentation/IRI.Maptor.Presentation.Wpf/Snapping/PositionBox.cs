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

    private readonly Func<bool, double> _totalLength;
    private readonly Func<bool, bool, double> _currentDistance;

    private readonly TextBox _distance;
    private readonly TextBox _percent;
    private readonly Button _otherEnd;
    private readonly CheckBox _wholeLine;
    private readonly Button? _split;

    private readonly Brush? _fieldBorder;

    // the distance in force: what is typed when it is valid, else where the vertex is
    private double _metres;

    private bool _isValid = true;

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

        _distance = Field();
        _percent = Field();

        _fieldBorder = _distance.BorderBrush;

        _otherEnd = new Button
        {
            Content = new PackIconMaterial { Kind = PackIconMaterialKind.SwapHorizontal, Width = 14, Height = 14 },
            ToolTip = localization["mapPanel_position_otherEnd"],
            Width = 28,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(6, 0, 0, 0),
        };

        _wholeLine = new CheckBox
        {
            Content = localization["mapPanel_position_wholeLine"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
            Visibility = canUseWholeLine ? Visibility.Visible : Visibility.Collapsed,
        };

        var rows = new StackPanel();

        rows.Children.Add(Row(localization["mapPanel_position_distance"], _distance, "m", _otherEnd));
        rows.Children.Add(Row(localization["mapPanel_position_percent"], _percent, "%", _wholeLine));

        if (canSplit)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };

            content.Children.Add(new PackIconMaterial { Kind = EditableFeatureLayer.SplitIcon, Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock { Text = localization["mapPanel_position_split"], Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

            _split = new Button
            {
                Content = content,
                Height = 26,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            _split.Click += (s, e) => SplitNow();

            rows.Children.Add(_split);
        }

        Child = rows;
        Padding = new Thickness(8, 6, 8, 8);
        CornerRadius = new CornerRadius(4);
        BorderThickness = new Thickness(1);

        SetResourceReference(BackgroundProperty, "IRI.Maptor.Brushes.OnMap.Surface");
        SetResourceReference(BorderBrushProperty, "IRI.Maptor.Brushes.OnMap.Border");

        // Enter, Delete and the like belong to the box while the focus is in it, not to the edit on the map
        MapKeyScope.SetIsOwnScope(this, true);

        _distance.TextChanged += (s, e) => Typed(isPercent: false);
        _percent.TextChanged += (s, e) => Typed(isPercent: true);

        _distance.GotKeyboardFocus += (s, e) => _typePercent = false;
        _percent.GotKeyboardFocus += (s, e) => _typePercent = true;

        _otherEnd.Click += (s, e) => FromEnd = !FromEnd;

        _wholeLine.Checked += (s, e) => ScopeChanged();
        _wholeLine.Unchecked += (s, e) => ScopeChanged();

        PreviewKeyDown += OnPreviewKeyDown;

        // a click in the box is the box's: it must not pan the map or take the box away
        MouseDown += (s, e) => e.Handled = true;
        MouseUp += (s, e) => e.Handled = true;

        Refresh();
    }

    /// <summary>A valid value was typed, or the end or the scope changed: where the vertex would go; null when what is typed is not a place on the line.</summary>
    public Action<PositionRequest?>? Changed;

    /// <summary>Enter: put the vertex where the box says. Returns false when it could not be put there.</summary>
    public Func<PositionRequest, bool>? Commit;

    /// <summary>The Split button: put the vertex where the box says and split the line there. Returns false when it could not.</summary>
    public Func<PositionRequest, bool>? Split;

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

            // the same place, measured from the other side
            if (_isValid)
                _metres = _totalLength(WholeLine) - _metres;

            WriteFields();

            RaiseChanged();
        }
    }

    /// <summary>True when the distance is measured along the whole line. Changing it starts again from where the vertex is.</summary>
    public bool WholeLine
    {
        get => _wholeLine.IsChecked == true;
        set => _wholeLine.IsChecked = value;
    }

    public string DistanceText
    {
        get => _distance.Text;
        set => _distance.Text = value;
    }

    public string PercentText
    {
        get => _percent.Text;
        set => _percent.Text = value;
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
        var field = _typePercent ? _percent : _distance;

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

    /// <summary>What the Split button does. False when the value is not valid or it could not be done.</summary>
    public bool SplitNow()
    {
        if (_split is null || Request is not { } request || Split?.Invoke(request) != true)
            return false;

        Closed?.Invoke();

        return true;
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

    private void ScopeChanged()
    {
        Refresh();

        RaiseChanged();
    }

    private void Typed(bool isPercent)
    {
        if (_isWriting)
            return;

        HasTyped = true;

        var total = _totalLength(WholeLine);

        var value = Parse(isPercent ? _percent.Text : _distance.Text);

        var metres = isPercent ? value / 100.0 * total : value;

        _isValid = metres > 0 && metres < total;

        if (_isValid)
            _metres = metres;

        // the other field follows; the typed one is left as it was typed
        _isWriting = true;

        if (isPercent)
            _distance.Text = _isValid ? FormatMetres(_metres) : string.Empty;
        else
            _percent.Text = _isValid ? FormatPercent(_metres / total * 100.0) : string.Empty;

        _isWriting = false;

        ShowValidity(isPercent ? _percent : _distance);

        RaiseChanged();
    }

    private void WriteFields()
    {
        var total = _totalLength(WholeLine);

        _isValid = total > 0 && _metres > 0 && _metres < total;

        _isWriting = true;

        _distance.Text = _isValid ? FormatMetres(_metres) : string.Empty;
        _percent.Text = _isValid ? FormatPercent(_metres / total * 100.0) : string.Empty;

        _isWriting = false;

        ShowValidity(null);
    }

    private void ShowValidity(TextBox? typed)
    {
        foreach (var field in new[] { _distance, _percent })
        {
            if (!_isValid && ReferenceEquals(field, typed))
                field.SetResourceReference(BorderBrushProperty, InvalidBrush);
            else
                field.BorderBrush = _fieldBorder;
        }

        if (_split is not null)
            _split.IsEnabled = _isValid;
    }

    private void RaiseChanged() => Changed?.Invoke(Request);

    private static TextBox Field() => new()
    {
        Width = 78,
        Height = 26,
        Padding = new Thickness(4, 0, 4, 0),
        VerticalContentAlignment = VerticalAlignment.Center,
        // numbers read left to right in every language
        FlowDirection = FlowDirection.LeftToRight,
    };

    private static FrameworkElement Row(string label, TextBox field, string unit, FrameworkElement last)
    {
        var name = new TextBlock { Text = label, MinWidth = 58, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);

        var unitText = new TextBlock { Text = unit, Width = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), FlowDirection = FlowDirection.LeftToRight };
        unitText.SetResourceReference(TextBlock.ForegroundProperty, TextBrush);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };

        row.Children.Add(name);
        row.Children.Add(field);
        row.Children.Add(unitText);
        row.Children.Add(last);

        return row;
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
