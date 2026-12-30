using System;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>One button of <see cref="MaptorCalendar"/>'s grid: a day, a month or a year, as it is shown.</summary>
/// <param name="Date">The day, or the first day of the month or year.</param>
/// <param name="Text">What the button says.</param>
/// <param name="Name">The same in full, for a screen reader.</param>
public sealed record CalendarCell(DateTime Date, string Text, string Name)
{
    public bool IsSelected { get; init; }

    /// <summary>Today, or the month or year it is in.</summary>
    public bool IsToday { get; init; }

    /// <summary>Where the keyboard is.</summary>
    public bool IsCursor { get; init; }

    /// <summary>A day of the month before or after.</summary>
    public bool IsOutside { get; init; }

    public bool IsDayOff { get; init; }

    /// <summary>False outside the earliest and latest dates.</summary>
    public bool IsAllowed { get; init; } = true;
}

/// <summary>The heading of one column of days.</summary>
public sealed record CalendarWeekDay(string Text, string Name, bool IsDayOff);
