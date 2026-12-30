using System.Globalization;

using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Presentation.Core.Localization;

/// <summary>
/// The calendar a language writes its dates in: Jalali for Persian, Gregorian for every other language, with that
/// language's month names, day names, first day of the week, short date and digits. Its one job is the calendar maths
/// and texts behind the date controls; it holds no state and draws nothing.
/// </summary>
public sealed class LocalizedCalendar
{
    /// <summary>The range every language can show and read (the Jalali years 1201 to 1600).</summary>
    public static readonly DateTime Earliest = new(1823, 1, 1), Latest = new(2221, 12, 31);

    /// <summary>Six weeks: any month fits, so the grid never changes its height.</summary>
    public const int DaysShown = 42;

    // marks some languages (Arabic, Urdu) put in a date to keep its order; nobody types them
    private static readonly string[] DirectionMarks = { "\u200E", "\u200F", "\u061C" };

    private readonly CultureInfo _culture;

    private readonly Calendar _calendar;

    public LocalizedCalendar(CultureInfo culture)
    {
        IsPersian = culture.Name.Equals("fa-IR", StringComparison.OrdinalIgnoreCase);

        _culture = IsPersian ? culture : WithGregorianCalendar(culture);
        _calendar = IsPersian ? new PersianCalendar() : new GregorianCalendar();
    }

    /// <summary>The calendar of the language the application is in now.</summary>
    public static LocalizedCalendar Current => new(LocalizationManager.Instance.CurrentCulture);

    public bool IsPersian { get; }

    public DayOfWeek FirstDayOfWeek => IsPersian ? DayOfWeek.Saturday : _culture.DateTimeFormat.FirstDayOfWeek;

    /// <summary>Friday, in Persian; the other languages mark no day.</summary>
    public bool IsDayOff(DayOfWeek day) => IsPersian && day == DayOfWeek.Friday;

    #region Maths

    public int YearOf(DateTime date) => _calendar.GetYear(date);

    public int MonthOf(DateTime date) => _calendar.GetMonth(date);

    public DateTime FirstOfMonth(int year, int month) => _calendar.ToDateTime(year, month, 1, 0, 0, 0, 0);

    public DateTime LastOfMonth(int year, int month) =>
        _calendar.ToDateTime(year, month, _calendar.GetDaysInMonth(year, month), 0, 0, 0, 0);

    /// <summary>The same day <paramref name="months"/> later (the last day of a shorter month), kept in the range.</summary>
    public DateTime AddMonths(DateTime date, int months)
    {
        // counted first in plain months: the calendar itself throws outside its own limits
        var estimate = date.Year * 12 + date.Month + months;

        if (estimate < Earliest.Year * 12 + 1)
            return Earliest;

        if (estimate > Latest.Year * 12 + 12)
            return Latest;

        return Clamp(_calendar.AddMonths(date.Date, months), Earliest, Latest);
    }

    /// <summary>The days of the six weeks that hold the month, starting on the first day of the week.</summary>
    public IReadOnlyList<DateTime> DaysAround(DateTime date)
    {
        var first = FirstOfMonth(YearOf(date), MonthOf(date));

        var start = first.AddDays(-(((int)first.DayOfWeek - (int)FirstDayOfWeek + 7) % 7));

        return Enumerable.Range(0, DaysShown).Select(i => start.AddDays(i)).ToList();
    }

    public bool IsSameMonth(DateTime a, DateTime b) => YearOf(a) == YearOf(b) && MonthOf(a) == MonthOf(b);

    /// <summary>The nearest date of the range; the earliest when the range is upside down.</summary>
    public static DateTime Clamp(DateTime date, DateTime earliest, DateTime latest) =>
        date < earliest || latest < earliest ? earliest : date > latest ? latest : date;

    #endregion

    #region Texts

    /// <summary>The days of the week in the order of the columns.</summary>
    public IReadOnlyList<DayOfWeek> WeekDays =>
        Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)FirstDayOfWeek + i) % 7)).ToList();

    /// <summary>
    /// The short name over a column: «ش», "Mon". The shortest names of many languages are one letter that several days
    /// share, so they are used only where the abbreviated ones are too long for a column (Arabic).
    /// </summary>
    public string ShortNameOf(DayOfWeek day)
    {
        if (IsPersian)
            return NameOf(day)[..1];

        var names = _culture.DateTimeFormat.AbbreviatedDayNames.Select(name => name.TrimEnd('.')).ToList();

        return names.All(name => name.Length <= 3) ? names[(int)day] : _culture.DateTimeFormat.ShortestDayNames[(int)day];
    }

    public string NameOf(DayOfWeek day) => IsPersian
        ? DateTimeExtensions.GetPersianDayOfWeekName(day)
        : _culture.DateTimeFormat.DayNames[(int)day];

    public string NameOfMonth(int year, int month) => IsPersian
        ? FirstOfMonth(year, month).GetPersianMonthName()
        : _culture.DateTimeFormat.MonthNames[month - 1];

    /// <summary>A day or a year in the digits of the language.</summary>
    public string Number(int number) => IsPersian
        ? number.ToString(CultureInfo.InvariantCulture).LatinNumbersToFarsiNumbers()
        : number.ToString(CultureInfo.InvariantCulture);

    /// <summary>«دی ۱۴۰۵», "December 2026", in the order of the language.</summary>
    public string MonthAndYear(DateTime date) => IsPersian
        ? $"{date.GetPersianMonthName()} {Number(YearOf(date))}"
        : date.ToString("Y", _culture);

    /// <summary>The whole date in words, for a screen reader.</summary>
    public string LongText(DateTime date) => IsPersian
        ? $"{NameOf(date.DayOfWeek)} {Number(_calendar.GetDayOfMonth(date))} {MonthAndYear(date)}"
        : date.ToString("D", _culture);

    /// <summary>The short date: «۱۴۰۵/۱۰/۰۹» in Persian, the language's own in the others.</summary>
    public string Format(DateTime date)
    {
        // a date before the Jalali calendar starts (an unset DateTime) has no Jalali text
        if (IsPersian && date >= _calendar.MinSupportedDateTime)
            return ImportValueFunction.FormatJalali(date, ImportValueFunction.DefaultJalaliFormat).LatinNumbersToFarsiNumbers();

        return date.ToString("d", IsPersian ? CultureInfo.InvariantCulture : _culture);
    }

    /// <summary>The Gregorian date in Latin letters, for showing beside a Jalali one: "30 December 2026".</summary>
    public static string GregorianText(DateTime date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// A typed date, with Latin or Persian digits. In Persian it is read as Jalali (a Gregorian year is refused, not
    /// taken for a year far away); in the other languages as the language writes it, or as yyyy-MM-dd. No time of day.
    /// </summary>
    public bool TryParse(string? text, out DateTime date)
    {
        date = default;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        foreach (var mark in DirectionMarks)
            text = text.Replace(mark, string.Empty);

        text = text.FarsiNumbersToLatinNumbers().Trim();

        var isRead = IsPersian
            ? ImportValueFunction.TryParseJalali(text, out date)
            : DateTime.TryParse(text, _culture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out date);

        date = date.Date;

        return isRead && date >= Earliest && date <= Latest;
    }

    #endregion

    /// <summary>Some cultures (ar-SA) count in another calendar by default; the applications show Gregorian there.</summary>
    private static CultureInfo WithGregorianCalendar(CultureInfo culture)
    {
        var gregorian = culture.OptionalCalendars.OfType<GregorianCalendar>()
            .OrderBy(c => c.CalendarType == GregorianCalendarTypes.Localized ? 0 : 1)
            .FirstOrDefault();

        if (gregorian is null)
            return CultureInfo.InvariantCulture;

        var result = (CultureInfo)culture.Clone();

        if (result.DateTimeFormat.Calendar is not GregorianCalendar)
            result.DateTimeFormat.Calendar = gregorian;

        return result;
    }
}
