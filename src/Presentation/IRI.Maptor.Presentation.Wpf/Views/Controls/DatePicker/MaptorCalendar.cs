using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Localization;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>What the grid of a <see cref="MaptorCalendar"/> shows.</summary>
public enum CalendarView
{
    Days,
    Months,
    Years,
}

/// <summary>
/// Maptor's calendar: a month of days to choose one from, in the calendar of the application's language (Jalali and
/// right to left in Persian, Gregorian in the others), following a change of language at once. A click on the title
/// goes to the months, and from there to the years.
/// <para>
/// WPF's own <c>Calendar</c> knows the Gregorian calendar only. The maths and the texts are in
/// <see cref="LocalizedCalendar"/>; the look is in <c>Assets/Styles/Controls.DatePicker.xaml</c>.
/// </para>
/// Keys: arrows move by a day, PageUp/PageDown by a month, with Ctrl by a year, Home/End to the ends of the month,
/// Enter or Space chooses; Esc goes back from the months or years to the days.
/// </summary>
public class MaptorCalendar : Control
{
    private const int YearsShown = 12;

    private LocalizedCalendar _calendar = LocalizedCalendar.Current;

    // the day the keyboard is on; the grid shows its month
    private DateTime _cursor = DateTime.Today;

    static MaptorCalendar()
    {
        FocusableProperty.OverrideMetadata(typeof(MaptorCalendar), new FrameworkPropertyMetadata(true));
    }

    public MaptorCalendar()
    {
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnButtonClick));

        LanguageFollower.Follow(this, OnLanguageChanged);
    }

    /// <summary>The user chose a day (a click, Enter or Today), also when it is the day already selected.</summary>
    public event EventHandler? DateChosen;

    #region Properties

    public static readonly DependencyProperty SelectedDateProperty = DependencyProperty.Register(
        nameof(SelectedDate), typeof(DateTime?), typeof(MaptorCalendar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((MaptorCalendar)d).ShowSelectedDate()));

    public DateTime? SelectedDate
    {
        get => (DateTime?)GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    public static readonly DependencyProperty EarliestDateProperty = DependencyProperty.Register(
        nameof(EarliestDate), typeof(DateTime?), typeof(MaptorCalendar),
        new PropertyMetadata(null, (d, _) => ((MaptorCalendar)d).MoveTo(((MaptorCalendar)d)._cursor)));

    /// <summary>The first day that can be chosen; null for no limit.</summary>
    public DateTime? EarliestDate
    {
        get => (DateTime?)GetValue(EarliestDateProperty);
        set => SetValue(EarliestDateProperty, value);
    }

    public static readonly DependencyProperty LatestDateProperty = DependencyProperty.Register(
        nameof(LatestDate), typeof(DateTime?), typeof(MaptorCalendar),
        new PropertyMetadata(null, (d, _) => ((MaptorCalendar)d).MoveTo(((MaptorCalendar)d)._cursor)));

    /// <summary>The last day that can be chosen; null for no limit.</summary>
    public DateTime? LatestDate
    {
        get => (DateTime?)GetValue(LatestDateProperty);
        set => SetValue(LatestDateProperty, value);
    }

    private DateTime First => LocalizedCalendar.Clamp(EarliestDate?.Date ?? LocalizedCalendar.Earliest, LocalizedCalendar.Earliest, LocalizedCalendar.Latest);

    private DateTime Last => LocalizedCalendar.Clamp(LatestDate?.Date ?? LocalizedCalendar.Latest, LocalizedCalendar.Earliest, LocalizedCalendar.Latest);

    #endregion

    #region Display (read-only, for the template)

    private static DependencyPropertyKey ReadOnly<T>(string name, T value) =>
        DependencyProperty.RegisterReadOnly(name, typeof(T), typeof(MaptorCalendar), new PropertyMetadata(value));

    private static readonly DependencyPropertyKey ViewPropertyKey = ReadOnly(nameof(View), CalendarView.Days);
    public static readonly DependencyProperty ViewProperty = ViewPropertyKey.DependencyProperty;
    public CalendarView View => (CalendarView)GetValue(ViewProperty);

    private static readonly DependencyPropertyKey TitlePropertyKey = ReadOnly(nameof(Title), string.Empty);
    public static readonly DependencyProperty TitleProperty = TitlePropertyKey.DependencyProperty;
    /// <summary>The month, the year or the years shown.</summary>
    public string Title => (string)GetValue(TitleProperty);

    private static readonly DependencyPropertyKey WeekDaysPropertyKey = ReadOnly<IReadOnlyList<CalendarWeekDay>?>(nameof(WeekDays), null);
    public static readonly DependencyProperty WeekDaysProperty = WeekDaysPropertyKey.DependencyProperty;
    public IReadOnlyList<CalendarWeekDay>? WeekDays => (IReadOnlyList<CalendarWeekDay>?)GetValue(WeekDaysProperty);

    private static readonly DependencyPropertyKey CellsPropertyKey = ReadOnly<IReadOnlyList<CalendarCell>?>(nameof(Cells), null);
    public static readonly DependencyProperty CellsProperty = CellsPropertyKey.DependencyProperty;
    public IReadOnlyList<CalendarCell>? Cells => (IReadOnlyList<CalendarCell>?)GetValue(CellsProperty);

    private static readonly DependencyPropertyKey GregorianTextPropertyKey = ReadOnly<string?>(nameof(GregorianText), null);
    public static readonly DependencyProperty GregorianTextProperty = GregorianTextPropertyKey.DependencyProperty;
    /// <summary>The selected day in the Gregorian calendar, when the grid is not Gregorian.</summary>
    public string? GregorianText => (string?)GetValue(GregorianTextProperty);

    private static readonly DependencyPropertyKey CanGoBackPropertyKey = ReadOnly(nameof(CanGoBack), true);
    public static readonly DependencyProperty CanGoBackProperty = CanGoBackPropertyKey.DependencyProperty;
    public bool CanGoBack => (bool)GetValue(CanGoBackProperty);

    private static readonly DependencyPropertyKey CanGoForwardPropertyKey = ReadOnly(nameof(CanGoForward), true);
    public static readonly DependencyProperty CanGoForwardProperty = CanGoForwardPropertyKey.DependencyProperty;
    public bool CanGoForward => (bool)GetValue(CanGoForwardProperty);

    private static readonly DependencyPropertyKey CanChooseTodayPropertyKey = ReadOnly(nameof(CanChooseToday), true);
    public static readonly DependencyProperty CanChooseTodayProperty = CanChooseTodayPropertyKey.DependencyProperty;
    public bool CanChooseToday => (bool)GetValue(CanChooseTodayProperty);

    #endregion

    #region Moving

    /// <summary>Shows the days of the selected date's month (today's when there is none).</summary>
    public void ShowSelectedDate()
    {
        SetValue(ViewPropertyKey, CalendarView.Days);
        MoveTo(SelectedDate ?? DateTime.Today);
    }

    /// <summary>Shows the days, the months or the years around the day the keyboard is on.</summary>
    public void Show(CalendarView view)
    {
        SetValue(ViewPropertyKey, view);
        Refresh();
    }

    /// <summary>To the page before (-1) or after (+1): a month of days, a year of months, or twelve years.</summary>
    public void Turn(int pages) => MoveTo(_calendar.AddMonths(_cursor, pages * MonthsPerPage));

    private int MonthsPerPage => View switch
    {
        CalendarView.Days => 1,
        CalendarView.Months => 12,
        _ => 12 * YearsShown,
    };

    private void MoveTo(DateTime date)
    {
        _cursor = LocalizedCalendar.Clamp(date.Date, First, Last);
        Refresh();
    }

    private void Choose(DateTime date)
    {
        if (date < First || date > Last)
            return;

        SelectedDate = date;
        ShowSelectedDate();   // the same day again raises no change, but may have been chosen from another month

        DateChosen?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A day is chosen; a month opens its days, a year its months, on the month and day the keyboard was on.</summary>
    private void Open(DateTime date)
    {
        if (View == CalendarView.Days)
        {
            Choose(date);
            return;
        }

        var months = (_calendar.YearOf(date) - _calendar.YearOf(_cursor)) * 12;

        if (View == CalendarView.Months)
            months += _calendar.MonthOf(date) - _calendar.MonthOf(_cursor);

        SetValue(ViewPropertyKey, View == CalendarView.Years ? CalendarView.Months : CalendarView.Days);
        MoveTo(_calendar.AddMonths(_cursor, months));
    }

    #endregion

    #region Showing

    private void OnLanguageChanged()
    {
        _calendar = LocalizedCalendar.Current;

        SetCurrentValue(FlowDirectionProperty,
            LocalizationManager.Instance.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        SetValue(WeekDaysPropertyKey, _calendar.WeekDays
            .Select(day => new CalendarWeekDay(_calendar.ShortNameOf(day), _calendar.NameOf(day), _calendar.IsDayOff(day)))
            .ToList());

        Refresh();
    }

    private void Refresh()
    {
        var year = _calendar.YearOf(_cursor);
        var firstYear = year - year % YearsShown;

        SetValue(TitlePropertyKey, View switch
        {
            CalendarView.Days => _calendar.MonthAndYear(_cursor),
            CalendarView.Months => _calendar.Number(year),
            _ => $"{_calendar.Number(firstYear)} – {_calendar.Number(firstYear + YearsShown - 1)}",
        });

        var cells = View switch
        {
            CalendarView.Days => _calendar.DaysAround(_cursor).Select(DayCell),
            CalendarView.Months => Enumerable.Range(1, 12).Select(month => MonthCell(year, month)),
            _ => Enumerable.Range(firstYear, YearsShown).Select(YearCell),
        };

        SetValue(CellsPropertyKey, cells.ToList());

        var (pageStart, pageEnd) = View switch
        {
            CalendarView.Days => (_calendar.FirstOfMonth(year, _calendar.MonthOf(_cursor)), _calendar.LastOfMonth(year, _calendar.MonthOf(_cursor))),
            CalendarView.Months => (_calendar.FirstOfMonth(year, 1), _calendar.LastOfMonth(year, 12)),
            _ => (_calendar.FirstOfMonth(firstYear, 1), _calendar.LastOfMonth(firstYear + YearsShown - 1, 12)),
        };

        SetValue(CanGoBackPropertyKey, pageStart > First);
        SetValue(CanGoForwardPropertyKey, pageEnd < Last);
        SetValue(CanChooseTodayPropertyKey, IsAllowed(DateTime.Today, DateTime.Today));
        SetValue(GregorianTextPropertyKey,
            _calendar.IsPersian && SelectedDate is { } selected ? LocalizedCalendar.GregorianText(selected) : null);
    }

    private bool IsAllowed(DateTime start, DateTime end) => end >= First && start <= Last;

    private CalendarCell DayCell(DateTime day) => new(day, _calendar.Number(DayNumber(day)), _calendar.LongText(day))
    {
        IsSelected = SelectedDate?.Date == day,
        IsToday = day == DateTime.Today,
        IsCursor = day == _cursor,
        IsOutside = !_calendar.IsSameMonth(day, _cursor),
        IsDayOff = _calendar.IsDayOff(day.DayOfWeek),
        IsAllowed = IsAllowed(day, day),
    };

    private int DayNumber(DateTime day) =>
        (day - _calendar.FirstOfMonth(_calendar.YearOf(day), _calendar.MonthOf(day))).Days + 1;

    private CalendarCell MonthCell(int year, int month)
    {
        var start = _calendar.FirstOfMonth(year, month);

        return new(start, _calendar.NameOfMonth(year, month), _calendar.MonthAndYear(start))
        {
            IsSelected = SelectedDate is { } selected && _calendar.IsSameMonth(selected, start),
            IsToday = _calendar.IsSameMonth(DateTime.Today, start),
            IsCursor = _calendar.IsSameMonth(_cursor, start),
            IsAllowed = IsAllowed(start, _calendar.LastOfMonth(year, month)),
        };
    }

    private CalendarCell YearCell(int year)
    {
        var start = _calendar.FirstOfMonth(year, 1);
        var text = _calendar.Number(year);

        return new(start, text, text)
        {
            IsSelected = SelectedDate is { } selected && _calendar.YearOf(selected) == year,
            IsToday = _calendar.YearOf(DateTime.Today) == year,
            IsCursor = _calendar.YearOf(_cursor) == year,
            IsAllowed = IsAllowed(start, _calendar.LastOfMonth(year, 12)),
        };
    }

    #endregion

    #region Mouse and keyboard

    private ButtonBase? _previousButton, _nextButton, _titleButton, _todayButton;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _previousButton = GetTemplateChild("PART_PreviousButton") as ButtonBase;
        _nextButton = GetTemplateChild("PART_NextButton") as ButtonBase;
        _titleButton = GetTemplateChild("PART_TitleButton") as ButtonBase;
        _todayButton = GetTemplateChild("PART_TodayButton") as ButtonBase;
    }

    private void OnButtonClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not ButtonBase button)
            return;

        e.Handled = true;

        if (button == _previousButton)
            Turn(-1);
        else if (button == _nextButton)
            Turn(1);
        else if (button == _titleButton)
            Show(View == CalendarView.Days ? CalendarView.Months : CalendarView.Years);
        else if (button == _todayButton)
            Choose(DateTime.Today);
        else if (button.DataContext is CalendarCell cell)
            Open(cell.Date);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        Turn(e.Delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!e.Handled)
            e.Handled = HandleKey(e.Key, Keyboard.Modifiers);
    }

    /// <summary>Does what a key does in the calendar; false when it does nothing (the key is then left to the owner).</summary>
    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        // with Alt a key belongs to the drop-down or the menu
        if ((modifiers & ModifierKeys.Alt) != 0)
            return false;

        var forward = FlowDirection == FlowDirection.RightToLeft ? Key.Left : Key.Right;
        var isControl = (modifiers & ModifierKeys.Control) != 0;

        switch (key)
        {
            case Key.Left or Key.Right:
                Step(key == forward ? 1 : -1);
                return true;

            case Key.Up or Key.Down:
                Step((key == Key.Down ? 1 : -1) * (View == CalendarView.Days ? 7 : 3));
                return true;

            case Key.PageUp or Key.PageDown:
                var pages = key == Key.PageDown ? 1 : -1;
                Turn(isControl && View == CalendarView.Days ? pages * 12 : pages);
                return true;

            case Key.Home or Key.End when View == CalendarView.Days:
                var (year, month) = (_calendar.YearOf(_cursor), _calendar.MonthOf(_cursor));
                MoveTo(key == Key.Home ? _calendar.FirstOfMonth(year, month) : _calendar.LastOfMonth(year, month));
                return true;

            case Key.Enter or Key.Space:
                if (Cells?.FirstOrDefault(cell => cell.IsCursor) is { } cursor)
                    Open(cursor.Date);
                return true;

            case Key.Escape when View != CalendarView.Days:
                Show(CalendarView.Days);
                return true;

            default:
                return false;
        }
    }

    /// <summary>By days, months or years, whichever the grid shows.</summary>
    private void Step(int count)
    {
        MoveTo(View switch
        {
            CalendarView.Days => _cursor.AddDays(count),
            CalendarView.Months => _calendar.AddMonths(_cursor, count),
            _ => _calendar.AddMonths(_cursor, count * 12),
        });
    }

    #endregion
}
