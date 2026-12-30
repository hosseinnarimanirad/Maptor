using System;
using System.Globalization;
using System.Linq;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Tests.Localization;

/// <summary><see cref="LocalizedCalendar"/>: Jalali in Persian, Gregorian in the other languages, no WPF.</summary>
public class LocalizedCalendarTest
{
    private static LocalizedCalendar Of(string culture) => new(new CultureInfo(culture));

    private static readonly LocalizedCalendar Persian = Of("fa-IR");

    /// <summary>Every language of the applications but Persian.</summary>
    public static TheoryData<string> OtherLanguages => new()
    {
        "en-US", "ar-SA", "hy-AM", "az-Latn-AZ", "fr-FR", "it-IT", "ku-Arab-IQ", "pt-BR", "ru-RU", "es-ES", "tr-TR", "hi-IN", "zh-CN", "ur-PK",
    };

    [Theory]
    [InlineData("2026-12-30", "۱۴۰۵/۱۰/۰۹")]
    [InlineData("2026-03-21", "۱۴۰۵/۰۱/۰۱")]
    [InlineData("2025-03-20", "۱۴۰۳/۱۲/۳۰")]   // 1403 is a leap year
    [InlineData("2026-03-20", "۱۴۰۴/۱۲/۲۹")]   // 1404 is not
    public void Persian_WritesAndReadsJalali(string iso, string jalali)
    {
        var date = DateTime.Parse(iso, CultureInfo.InvariantCulture);

        Assert.Equal(jalali, Persian.Format(date));
        Assert.True(Persian.TryParse(jalali, out var read));
        Assert.Equal(date, read);
    }

    [Theory]
    [InlineData("1405/10/9", true)]
    [InlineData(" 1405-10-09 ", true)]
    [InlineData("14051009", true)]
    [InlineData("1404/12/30", false)]    // not a leap year
    [InlineData("1405/13/01", false)]
    [InlineData("1405/07/31", false)]
    [InlineData("2026/12/30", false)]    // Gregorian: refused, not read as the Jalali year 2026
    [InlineData("tomorrow", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Persian_ReadsWhatIsTyped(string? text, bool isDate)
    {
        Assert.Equal(isDate, Persian.TryParse(text, out var date));

        if (isDate)
            Assert.Equal(new DateTime(2026, 12, 30), date);
    }

    [Fact]
    public void Persian_WeekStartsOnSaturdayAndFridayIsOff()
    {
        Assert.Equal(new[] { "ش", "ی", "د", "س", "چ", "پ", "ج" }, Persian.WeekDays.Select(Persian.ShortNameOf));
        Assert.Equal(DayOfWeek.Friday, Assert.Single(Persian.WeekDays, day => Persian.IsDayOff(day)));
        Assert.Equal("دی ۱۴۰۵", Persian.MonthAndYear(new DateTime(2026, 12, 30)));
        Assert.Equal("چهارشنبه ۹ دی ۱۴۰۵", Persian.LongText(new DateTime(2026, 12, 30)));
    }

    [Fact]
    public void Persian_MonthIsShownInWholeWeeks()
    {
        var days = Persian.DaysAround(new DateTime(2026, 12, 30));

        Assert.Equal(LocalizedCalendar.DaysShown, days.Count);
        Assert.All(days.Where((_, i) => i % 7 == 0), day => Assert.Equal(DayOfWeek.Saturday, day.DayOfWeek));

        // Dey 1405 has 30 days, from 22 December
        var month = days.Where(day => Persian.IsSameMonth(day, new DateTime(2026, 12, 30))).ToList();
        Assert.Equal(new DateTime(2026, 12, 22), month[0]);
        Assert.Equal(30, month.Count);
    }

    [Fact]
    public void AddMonths_KeepsTheDayOrTheLastOfAShorterMonth()
    {
        // 31 Shahrivar 1405 -> 30 Mehr 1405; 30 Esfand 1403 -> 29 Esfand 1404
        Assert.Equal("۱۴۰۵/۰۷/۳۰", Persian.Format(Persian.AddMonths(new DateTime(2026, 9, 22), 1)));
        Assert.Equal("۱۴۰۴/۱۲/۲۹", Persian.Format(Persian.AddMonths(new DateTime(2025, 3, 20), 12)));

        Assert.Equal(new DateTime(2027, 2, 28), Of("en-US").AddMonths(new DateTime(2027, 1, 31), 1));
    }

    [Theory]
    [InlineData("fa-IR")]
    [InlineData("en-US")]
    public void AddMonths_StopsAtTheEndsOfTheRange(string culture)
    {
        var calendar = Of(culture);

        Assert.Equal(LocalizedCalendar.Latest, calendar.AddMonths(new DateTime(2026, 12, 30), 100_000));
        Assert.Equal(LocalizedCalendar.Earliest, calendar.AddMonths(new DateTime(2026, 12, 30), -100_000));

        // and the months at the ends can be shown
        Assert.Contains(LocalizedCalendar.Latest, calendar.DaysAround(LocalizedCalendar.Latest));
        Assert.Contains(LocalizedCalendar.Earliest, calendar.DaysAround(LocalizedCalendar.Earliest));
    }

    [Theory]
    [MemberData(nameof(OtherLanguages))]
    public void OtherLanguages_ReadBackWhatTheyWrite_InGregorian(string culture)
    {
        var calendar = Of(culture);

        // every day of two years, one of them a leap year: 3 February must not come back as 2 March
        for (var date = new DateTime(2027, 1, 1); date < new DateTime(2029, 1, 1); date = date.AddDays(1))
        {
            Assert.True(calendar.TryParse(calendar.Format(date), out var read), calendar.Format(date));
            Assert.Equal(date, read);
        }

        Assert.Contains("2026", calendar.Format(new DateTime(2026, 12, 30)));
        Assert.Contains("2026", calendar.MonthAndYear(new DateTime(2026, 12, 30)));
        Assert.True(calendar.TryParse("2026-12-30", out var iso));
        Assert.Equal(new DateTime(2026, 12, 30), iso);

        Assert.DoesNotContain(calendar.WeekDays, calendar.IsDayOff);
        Assert.All(calendar.WeekDays, day => Assert.NotEmpty(calendar.ShortNameOf(day)));
        Assert.All(Enumerable.Range(1, 12), month => Assert.NotEmpty(calendar.NameOfMonth(2026, month)));
    }

    [Theory]
    [InlineData("12/30/2026", true)]
    [InlineData("۱۲/۳۰/۲۰۲۶", true)]    // a Persian keyboard under an English UI
    [InlineData("30/12/2026", false)]
    [InlineData("02/29/2027", false)]
    [InlineData("14:30", false)]
    [InlineData("1405/10/09", false)]
    public void English_ReadsWhatIsTyped(string text, bool isDate) =>
        Assert.Equal(isDate, Of("en-US").TryParse(text, out _));

    [Fact]
    public void UnsetDate_IsWrittenWithoutThrowing() =>
        Assert.NotEmpty(Persian.Format(default));
}
