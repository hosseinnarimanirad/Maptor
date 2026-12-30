using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Localization;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// Maptor's date box: the date can be typed, or chosen from a <see cref="MaptorCalendar"/> in a pop-up. It writes and
/// reads dates in the calendar of the application's language (Jalali in Persian) and follows a change of language.
/// <para>
/// Drop-in for WPF's <c>DatePicker</c> where only <see cref="SelectedDate"/> is used: the same property name and type
/// (<c>DateTime?</c>, two-way by default), so a view model never sees which calendar the user works in. A chosen
/// date has no time of day.
/// </para>
/// The look lives in <c>Assets/Styles/Controls.DatePicker.xaml</c> (implicit style, merged by <c>Controls.All.xaml</c>).
/// </summary>
public class MaptorDatePicker : Control
{
    private LocalizedCalendar _calendar = LocalizedCalendar.Current;

    static MaptorDatePicker()
    {
        // the text box inside is the tab stop
        IsTabStopProperty.OverrideMetadata(typeof(MaptorDatePicker), new FrameworkPropertyMetadata(false));
    }

    public MaptorDatePicker()
    {
        LanguageFollower.Follow(this, OnLanguageChanged);
    }

    #region Properties

    /// <summary><see cref="SelectedDate"/> changed, by the user or from code.</summary>
    public event EventHandler? SelectedDateChanged;

    public static readonly DependencyProperty SelectedDateProperty = DependencyProperty.Register(
        nameof(SelectedDate), typeof(DateTime?), typeof(MaptorDatePicker),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((MaptorDatePicker)d).OnSelectedDateChanged()));

    public DateTime? SelectedDate
    {
        get => (DateTime?)GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    private void OnSelectedDateChanged()
    {
        ShowDate();

        if (IsDropDownOpen && _calendarPart is not null)
            _calendarPart.SelectedDate = SelectedDate;

        SelectedDateChanged?.Invoke(this, EventArgs.Empty);
    }

    public static readonly DependencyProperty EarliestDateProperty = DependencyProperty.Register(
        nameof(EarliestDate), typeof(DateTime?), typeof(MaptorDatePicker), new PropertyMetadata(null));

    /// <summary>The first day that can be typed or chosen; null for no limit.</summary>
    public DateTime? EarliestDate
    {
        get => (DateTime?)GetValue(EarliestDateProperty);
        set => SetValue(EarliestDateProperty, value);
    }

    public static readonly DependencyProperty LatestDateProperty = DependencyProperty.Register(
        nameof(LatestDate), typeof(DateTime?), typeof(MaptorDatePicker), new PropertyMetadata(null));

    /// <summary>The last day that can be typed or chosen; null for no limit.</summary>
    public DateTime? LatestDate
    {
        get => (DateTime?)GetValue(LatestDateProperty);
        set => SetValue(LatestDateProperty, value);
    }

    public static readonly DependencyProperty AllowsNoDateProperty = DependencyProperty.Register(
        nameof(AllowsNoDate), typeof(bool), typeof(MaptorDatePicker), new PropertyMetadata(true));

    /// <summary>Whether the date can be cleared (the × in the box, or emptying its text). True by default.</summary>
    public bool AllowsNoDate
    {
        get => (bool)GetValue(AllowsNoDateProperty);
        set => SetValue(AllowsNoDateProperty, value);
    }

    public static readonly DependencyProperty IsDropDownOpenProperty = DependencyProperty.Register(
        nameof(IsDropDownOpen), typeof(bool), typeof(MaptorDatePicker),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, e) => ((MaptorDatePicker)d).OnIsDropDownOpenChanged((bool)e.NewValue)));

    public bool IsDropDownOpen
    {
        get => (bool)GetValue(IsDropDownOpenProperty);
        set => SetValue(IsDropDownOpenProperty, value);
    }

    #endregion

    #region Display (read-only, for the template)

    private static readonly DependencyPropertyKey HasDatePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(HasDate), typeof(bool), typeof(MaptorDatePicker), new PropertyMetadata(false));

    public static readonly DependencyProperty HasDateProperty = HasDatePropertyKey.DependencyProperty;

    public bool HasDate => (bool)GetValue(HasDateProperty);


    private static readonly DependencyPropertyKey IsTextInvalidPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsTextInvalid), typeof(bool), typeof(MaptorDatePicker), new PropertyMetadata(false));

    public static readonly DependencyProperty IsTextInvalidProperty = IsTextInvalidPropertyKey.DependencyProperty;

    /// <summary>Enter was pressed on a text that is no date, or one outside the limits.</summary>
    public bool IsTextInvalid => (bool)GetValue(IsTextInvalidProperty);


    private static readonly DependencyPropertyKey HintPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(Hint), typeof(string), typeof(MaptorDatePicker), new PropertyMetadata(null));

    public static readonly DependencyProperty HintProperty = HintPropertyKey.DependencyProperty;

    /// <summary>The box's tooltip: the Gregorian date beside a Jalali one, or how a date is written after a wrong text.</summary>
    public string? Hint => (string?)GetValue(HintProperty);


    private void ShowDate()
    {
        SetValue(HasDatePropertyKey, SelectedDate.HasValue);

        if (_textBox is not null)
            _textBox.Text = ShownText;

        ShowIsInvalid(false);
    }

    private string ShownText => SelectedDate is { } date ? _calendar.Format(date) : string.Empty;

    private void ShowIsInvalid(bool isInvalid)
    {
        SetValue(IsTextInvalidPropertyKey, isInvalid);

        SetValue(HintPropertyKey, isInvalid
            ? string.Format(LocalizationManager.Instance["control_datePicker_invalid"], ExampleDates())
            : _calendar.IsPersian && SelectedDate is { } date ? LocalizedCalendar.GregorianText(date) : null);
    }

    // one date shows how it is written; with limits, the limits show both that and what is allowed
    private string ExampleDates() => (EarliestDate, LatestDate) switch
    {
        ({ } earliest, { } latest) => $"{_calendar.Format(earliest)} – {_calendar.Format(latest)}",
        ({ } earliest, null) => $"≥ {_calendar.Format(earliest)}",
        (null, { } latest) => $"≤ {_calendar.Format(latest)}",
        _ => _calendar.Format(DateTime.Today),
    };

    private void OnLanguageChanged()
    {
        _calendar = LocalizedCalendar.Current;

        SetCurrentValue(FlowDirectionProperty,
            LocalizationManager.Instance.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        ShowDate();
    }

    #endregion

    #region Typing

    /// <summary>
    /// Takes the typed text as the date. False, with the text left as it is, when it is no date or not an allowed one.
    /// </summary>
    public bool CommitText()
    {
        if (_textBox is null)
            return true;

        var text = _textBox.Text.Trim();

        if (text == ShownText)
        {
            ShowDate();
            return true;
        }

        if (text.Length == 0 && AllowsNoDate)
        {
            SelectedDate = null;
            return true;
        }

        if (!_calendar.TryParse(text, out var date) || date < EarliestDate?.Date || date > LatestDate?.Date)
        {
            ShowIsInvalid(true);
            return false;
        }

        // the same day may keep its time of day: only the text was written differently
        if (SelectedDate?.Date != date)
            SelectedDate = date;

        ShowDate();
        return true;
    }

    private void TextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // left with a wrong text: back to the date there was
        if (!CommitText())
            ShowDate();
    }

    private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (IsTextInvalid)
            ShowIsInvalid(false);
    }

    protected override void OnGotFocus(RoutedEventArgs e)
    {
        base.OnGotFocus(e);

        if (e.OriginalSource == this)
            _textBox?.Focus();
    }

    #endregion

    #region Template parts

    private Popup? _popup;
    private MaptorCalendar? _calendarPart;
    private TextBox? _textBox;
    private ButtonBase? _openButton, _clearButton;

    public override void OnApplyTemplate()
    {
        if (_popup is not null)
        {
            _popup.Opened -= Popup_Opened;
            _popup.Closed -= Popup_Closed;
        }

        if (_calendarPart is not null)
            _calendarPart.DateChosen -= Calendar_DateChosen;

        if (_textBox is not null)
        {
            _textBox.LostFocus -= TextBox_LostFocus;
            _textBox.TextChanged -= TextBox_TextChanged;
        }

        if (_openButton is not null)
            _openButton.Click -= OpenButton_Click;

        if (_clearButton is not null)
            _clearButton.Click -= ClearButton_Click;

        base.OnApplyTemplate();

        _popup = GetTemplateChild("PART_Popup") as Popup;
        _calendarPart = GetTemplateChild("PART_Calendar") as MaptorCalendar;
        _textBox = GetTemplateChild("PART_TextBox") as TextBox;
        _openButton = GetTemplateChild("PART_OpenButton") as ButtonBase;
        _clearButton = GetTemplateChild("PART_ClearButton") as ButtonBase;

        if (_popup is not null)
        {
            _popup.Opened += Popup_Opened;
            _popup.Closed += Popup_Closed;
        }

        if (_calendarPart is not null)
            _calendarPart.DateChosen += Calendar_DateChosen;

        if (_textBox is not null)
        {
            _textBox.LostFocus += TextBox_LostFocus;
            _textBox.TextChanged += TextBox_TextChanged;
        }

        if (_openButton is not null)
            _openButton.Click += OpenButton_Click;

        if (_clearButton is not null)
            _clearButton.Click += ClearButton_Click;

        ShowDate();
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        SelectedDate = null;
        ShowDate();   // also when only a typed text was there
        _textBox?.Focus();
        e.Handled = true;
    }

    #endregion

    #region Pop-up

    // When the pop-up last closed: the click that closes it by landing on the button must not reopen it
    // (as in MaptorColorPicker).
    private long _closedAtTicks;

    private void OnIsDropDownOpenChanged(bool isOpen)
    {
        if (!isOpen)
        {
            _closedAtTicks = Environment.TickCount64;
            return;
        }

        if (!CommitText())
            ShowDate();

        if (_calendarPart is not null)
        {
            _calendarPart.SelectedDate = SelectedDate;
            _calendarPart.ShowSelectedDate();
        }
    }

    private void Popup_Opened(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => _calendarPart?.Focus(), DispatcherPriority.Input);

    private void Popup_Closed(object? sender, EventArgs e) => _closedAtTicks = Environment.TickCount64;

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        if (IsDropDownOpen || Environment.TickCount64 - _closedAtTicks >= 250)
            IsDropDownOpen = !IsDropDownOpen;

        e.Handled = true;
    }

    private void Calendar_DateChosen(object? sender, EventArgs e)
    {
        // the same day chosen again keeps its time of day
        if (_calendarPart?.SelectedDate is { } date && SelectedDate?.Date != date)
            SelectedDate = date;

        Close();
    }

    private void Close()
    {
        IsDropDownOpen = false;
        _textBox?.Focus();
    }

    /// <summary>
    /// F4 and Alt+Down/Up open and close the calendar, Esc closes it. In the box, Enter takes the typed date and Esc
    /// brings back the date there was. An Enter or Esc with nothing to do is left to the dialog.
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        if (e.Handled)
            return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var isAlt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

        if ((key == Key.F4 && !isAlt) || (isAlt && (key is Key.Down or Key.Up)))
        {
            if (IsDropDownOpen)
                Close();
            else
                IsDropDownOpen = true;

            e.Handled = true;
        }
        else if (!IsDropDownOpen && _textBox is { IsKeyboardFocused: true } && _textBox.Text != ShownText)
        {
            if (key == Key.Enter)
            {
                CommitText();
                e.Handled = true;
            }
            else if (key == Key.Escape)
            {
                ShowDate();
                e.Handled = true;
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // after the calendar, which uses Esc to go back from the months or years
        if (!e.Handled && e.Key == Key.Escape && IsDropDownOpen)
        {
            Close();
            e.Handled = true;
        }
    }

    #endregion
}
