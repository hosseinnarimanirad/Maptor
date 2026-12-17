using System;
using System.Collections.Generic;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>
/// One job: the periods the history and report views offer ("last 30 days", ... "all time"). A count
/// of days rather than two dates, so the choice reads the same in every calendar.
/// </summary>
public sealed class VersioningPeriodOption
{
    private VersioningPeriodOption(int? days)
    {
        Days = days;
    }

    /// <summary>Null = no limit.</summary>
    public int? Days { get; }

    public string Label => Days is null
        ? LocalizationManager.Instance["versioning_sessions_allTime"]
        : string.Format(LocalizationManager.Instance["versioning_sessions_lastDays"], Days);

    /// <summary>The start of the period, counted back from now.</summary>
    public DateTime? FromUtc => Days is null ? null : DateTime.UtcNow.AddDays(-Days.Value);

    public static IReadOnlyList<VersioningPeriodOption> All { get; } = new[]
    {
        new VersioningPeriodOption(7),
        new VersioningPeriodOption(30),
        new VersioningPeriodOption(90),
        new VersioningPeriodOption(365),
        new VersioningPeriodOption(null),
    };

    public static VersioningPeriodOption Default => All[1];
}
