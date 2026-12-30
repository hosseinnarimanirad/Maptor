namespace IRI.Maptor.Core.Versioning;

/// <summary>
/// Registry row as the client sees it. The client matches its layers by
/// <see cref="TableName"/> (LayerSetting has no Guids); <see cref="LayerKey"/> is the
/// stable key used in subsequent API calls.
/// </summary>
public class VersionedLayerInfoDto
{
    public Guid LayerKey { get; set; }

    public string EntityName { get; set; } = string.Empty;

    /// <summary>SQL table name, resolved from EF metadata server-side.</summary>
    public string TableName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool IsVersioningEnabled { get; set; }
}

/// <summary>The body of "PUT Versioning/Layers/{layerKey}": the layer's switch as it should be.</summary>
public class SetLayerVersioningRequest
{
    public bool IsEnabled { get; set; }
}

/// <summary>
/// Own pending proposal with geometry, for the per-layer map overlay (doc 02 §5:
/// the map shows live truth; own pending work is a separate on-demand overlay).
/// Deletes carry no proposed geometry and are not included.
/// </summary>
public class MyLayerPendingFeatureDto
{
    public long ProposalId { get; set; }

    public long? TargetFeatureId { get; set; }

    public ProposalChangeType ChangeType { get; set; }

    public EditorFacingStatus Status { get; set; }

    public DateTime SubmittedAt { get; set; }

    /// <summary>WKB, same convention as FeatureDto.Shape.</summary>
    public byte[] GeometryWkb { get; set; } = Array.Empty<byte>();

    public int Srid { get; set; }
}

/// <summary>
/// Own-proposal row for the My-Pending panel. Status is the collapsed editor-facing
/// label — provisional review outcomes are indistinguishable by design.
/// </summary>
/// <summary>One submitted session of the editor (a job), with how its proposals stand.</summary>
public class MySessionDto
{
    public long SessionId { get; set; }

    public string? Title { get; set; }

    public string? Comment { get; set; }

    public DateTime SubmittedAt { get; set; }

    public int ProposalCount { get; set; }

    /// <summary>Not final yet. A provisional review outcome counts here too: the editor learns it only at the end.</summary>
    public int WaitingCount { get; set; }

    public int CommittedCount { get; set; }

    public int RejectedCount { get; set; }

    public int WithdrawnCount { get; set; }
}

/// <summary>
/// One proposal of the editor's session. Who decided and why is filled only once the outcome is final,
/// for the same reason the status is collapsed until then.
/// </summary>
public class MySessionProposalDto
{
    public long ProposalId { get; set; }

    public long SessionId { get; set; }

    public string? SessionTitle { get; set; }

    public Guid LayerKey { get; set; }

    public string EntityName { get; set; } = string.Empty;

    public long? TargetFeatureId { get; set; }

    public ProposalChangeType ChangeType { get; set; }

    public EditorFacingStatus Status { get; set; }

    public int CompetitorCount { get; set; }

    public DateTime SubmittedAt { get; set; }

    public DateTime? FinalizedAt { get; set; }

    public string? ReviewerDisplayName { get; set; }

    public string? ApproverDisplayName { get; set; }

    public string? Reason { get; set; }
}

public class MyProposalDto
{
    public long ProposalId { get; set; }

    public long SessionId { get; set; }

    public string? SessionTitle { get; set; }

    public string EntityName { get; set; } = string.Empty;

    public long? TargetFeatureId { get; set; }

    public Guid ClientKey { get; set; }

    public ProposalChangeType ChangeType { get; set; }

    public EditorFacingStatus Status { get; set; }

    public int CompetitorCount { get; set; }

    public DateTime SubmittedAt { get; set; }
}

/// <summary>How one of the editor's own proposals stands, as the editor may know it: a provisional review outcome is still "waiting".</summary>
public enum MyEditOutcome : byte
{
    Waiting = 0,
    Committed = 1,
    Rejected = 2,
    Withdrawn = 3,
}

/// <summary>What the editor's list of their own proposals is narrowed to; a null member does not filter.</summary>
public class MyEditsFilterDto
{
    public DateTime? FromUtc { get; set; }

    public Guid? LayerKey { get; set; }

    public MyEditOutcome? Outcome { get; set; }

    public ProposalChangeType? ChangeType { get; set; }

    /// <summary>The live feature the proposal changes. A new feature has its id only once it is committed.</summary>
    public long? FeatureId { get; set; }
}
