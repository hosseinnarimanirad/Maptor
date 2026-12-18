using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Versioning;

/// <summary>
/// One proposed create/update/delete of one feature, carrying the full proposed state
/// (not a delta) plus the live RowVersion it was based on, so staleness is detectable.
/// Every submitted proposal belongs to exactly one competition (possibly of size 1).
/// </summary>
public class Proposal
{
    public long Id { get; set; }

    public long SessionId { get; set; }
    public VersionSession? Session { get; set; }

    /// <summary>Denormalized from the session for the one-active-proposal-per-editor+target index.</summary>
    public int EditorUserId { get; set; }

    public string EditorDisplayName { get; set; } = string.Empty;

    public int VersionedLayerId { get; set; }
    public VersionedLayer? Layer { get; set; }

    /// <summary>Null for creates — a create has no live target until commit.</summary>
    public long? TargetFeatureId { get; set; }

    /// <summary>Client-assigned identity (Feature.Key); a create's identity before commit.</summary>
    public Guid ClientKey { get; set; }

    public ProposalChangeType ChangeType { get; set; }

    /// <summary>Null for deletes.</summary>
    public Geometry<Point>? ProposedGeometry { get; set; }

    /// <summary>Canonical JSON (sorted keys, invariant culture); null for deletes.</summary>
    public string? ProposedAttributesJson { get; set; }

    /// <summary>
    /// For an update: whether the proposed geometry differed from the live one when it was submitted.
    /// Null for a create or delete, and for proposals submitted before this was recorded.
    /// </summary>
    public bool? GeometryChanged { get; set; }

    /// <summary>For an update: how many attribute values differed from the live feature at submit. Null as above.</summary>
    public int? ChangedAttributeCount { get; set; }

    /// <summary>
    /// For an update: the names of those attributes, as a JSON array. A commit writes only these (and the
    /// geometry when <see cref="GeometryChanged"/>), so a field the editor did not touch keeps what went
    /// live meanwhile. Null as above: such a proposal is written whole.
    /// </summary>
    public string? ChangedAttributeNamesJson { get; set; }

    /// <summary>Live RowVersion at authoring time; null for creates.</summary>
    public byte[]? BaseRowVersion { get; set; }

    public string SchemaSignatureAtSubmit { get; set; } = string.Empty;

    public long CompetitionId { get; set; }
    public Competition? Competition { get; set; }

    public ProposalState State { get; set; }

    public WithdrawCause? WithdrawCause { get; set; }

    public DateTime SubmittedAt { get; set; }

    public DateTime? DecidedAt { get; set; }

    public DateTime? FinalizedAt { get; set; }

    public byte[] RowVersion { get; set; }
}
