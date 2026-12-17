using System;
using System.Collections.Generic;

namespace IRI.Maptor.Core.Versioning;

/// <summary>Whose proposals a caller's report may cover; the application decides it from its permissions.</summary>
public enum VersioningReportAccess : byte
{
    /// <summary>An editor: their own proposals.</summary>
    Own = 0,

    /// <summary>A reviewer: their own, and those of the editors whose proposals they have decided.</summary>
    ReviewedEditors = 1,

    /// <summary>An approver: everyone's.</summary>
    All = 2,
}

public class VersioningReportFilterDto
{
    /// <summary>Proposals submitted at or after this time (UTC); null = no limit.</summary>
    public DateTime? FromUtc { get; set; }

    public Guid? LayerKey { get; set; }

    public int? EditorUserId { get; set; }
}

/// <summary>The figures of one group of proposals: one editor, one layer, or everything.</summary>
public class VersioningReportRowDto
{
    public string Name { get; set; } = string.Empty;

    public int? EditorUserId { get; set; }

    public Guid? LayerKey { get; set; }

    public int Sessions { get; set; }

    public int Proposals { get; set; }

    /// <summary>Distinct features the proposals are about (each create counts as one).</summary>
    public int Features { get; set; }

    public int Creates { get; set; }

    public int Updates { get; set; }

    public int Deletes { get; set; }

    /// <summary>Updates that changed attribute values only. Updates submitted before the change was recorded are in none of the three.</summary>
    public int AttributeOnly { get; set; }

    public int GeometryOnly { get; set; }

    public int AttributeAndGeometry { get; set; }

    public int Waiting { get; set; }

    public int Committed { get; set; }

    public int Rejected { get; set; }

    public int Withdrawn { get; set; }

    /// <summary>Proposals whose competition an approver sent back to review at least once.</summary>
    public int Returned { get; set; }

    /// <summary>Hours from submit to the final outcome, over the committed and rejected proposals; null when there are none.</summary>
    public double? AverageWaitHours { get; set; }
}

public class VersioningReportEditorDto
{
    public int UserId { get; set; }

    public string DisplayName { get; set; } = string.Empty;
}

public class VersioningReportDto
{
    public VersioningReportRowDto Total { get; set; } = new();

    public List<VersioningReportRowDto> ByEditor { get; set; } = new();

    public List<VersioningReportRowDto> ByLayer { get; set; } = new();

    /// <summary>The editors the caller may filter by (those with proposals in the period and layer).</summary>
    public List<VersioningReportEditorDto> Editors { get; set; } = new();
}
