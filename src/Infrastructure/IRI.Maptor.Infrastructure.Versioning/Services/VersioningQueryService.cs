using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>Read-side queries for the editor-facing endpoints (layers, pending status, own proposals).</summary>
public static class VersioningQueryService
{
    public static async Task<List<VersionedLayerInfoDto>> GetLayersAsync(DbContext context, CancellationToken cancellationToken = default)
    {
        var layers = await context.Set<VersionedLayer>().AsNoTracking().ToListAsync(cancellationToken);

        var tablesByEntityName = context.Model.GetEntityTypes()
            .GroupBy(t => t.ClrType.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().GetTableName() ?? g.Key, StringComparer.OrdinalIgnoreCase);

        return layers
            .Select(l => new VersionedLayerInfoDto
            {
                LayerKey = l.LayerKey,
                EntityName = l.EntityName,
                TableName = tablesByEntityName.TryGetValue(l.EntityName, out var table) ? table : l.EntityName,
                DisplayName = l.DisplayName,
                IsVersioningEnabled = l.IsVersioningEnabled,
            })
            .ToList();
    }

    /// <summary>
    /// The on-demand per-feature check (D34): count + author names of pending proposals,
    /// including other editors' — content stays hidden.
    /// </summary>
    public static async Task<PendingStatusDto> GetPendingStatusAsync(
        DbContext context, Guid layerKey, long featureId, int currentUserId, CancellationToken cancellationToken = default)
    {
        var layer = await context.Set<VersionedLayer>().AsNoTracking()
                .SingleOrDefaultAsync(l => l.LayerKey == layerKey, cancellationToken)
            ?? throw new VersioningException("UnknownVersionedLayer", $"no versioned layer is registered with key {layerKey}.");

        var active = await context.Set<Proposal>().AsNoTracking()
            .Where(p => p.VersionedLayerId == layer.Id
                     && p.TargetFeatureId == featureId
                     && p.State <= ProposalState.ProvisionallyRejected)
            .Select(p => new { p.EditorUserId, p.EditorDisplayName })
            .ToListAsync(cancellationToken);

        return new PendingStatusDto
        {
            Count = active.Count,
            Authors = active.Select(a => a.EditorDisplayName).Distinct().ToList(),
            HasOwn = active.Any(a => a.EditorUserId == currentUserId),
        };
    }

    /// <summary>
    /// Own ACTIVE proposals for one layer, with geometry — feeds the on-demand
    /// own-pending map overlay. Deletes are skipped (no proposed geometry to draw).
    /// </summary>
    public static async Task<List<MyLayerPendingFeatureDto>> GetMyLayerPendingAsync(
        DbContext context, Guid layerKey, int userId, CancellationToken cancellationToken = default)
    {
        var layer = await context.Set<VersionedLayer>().AsNoTracking()
                .SingleOrDefaultAsync(l => l.LayerKey == layerKey, cancellationToken)
            ?? throw new VersioningException("UnknownVersionedLayer", $"no versioned layer is registered with key {layerKey}.");

        var rows = await context.Set<Proposal>().AsNoTracking()
            .Where(p => p.VersionedLayerId == layer.Id
                     && p.EditorUserId == userId
                     && p.State <= ProposalState.ProvisionallyRejected
                     && p.ProposedGeometry != null)
            .Select(p => new
            {
                p.Id,
                p.TargetFeatureId,
                p.ChangeType,
                p.State,
                p.SubmittedAt,
                p.ProposedGeometry,
                CompetitorCount = context.Set<Proposal>()
                    .Count(o => o.CompetitionId == p.CompetitionId && o.State <= ProposalState.ProvisionallyRejected),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new MyLayerPendingFeatureDto
            {
                ProposalId = r.Id,
                TargetFeatureId = r.TargetFeatureId,
                ChangeType = r.ChangeType,
                Status = VersioningGuards.GetEditorFacingStatus(r.State, r.CompetitorCount),
                SubmittedAt = r.SubmittedAt,
                GeometryWkb = r.ProposedGeometry!.AsWkb(),
                Srid = r.ProposedGeometry!.Srid,
            })
            .ToList();
    }

    public static async Task<List<MyProposalDto>> GetMyProposalsAsync(
        DbContext context, int userId, CancellationToken cancellationToken = default)
    {
        // Newest 500: the panel is a working list, not an archive — history views come later.
        var rows = await context.Set<Proposal>().AsNoTracking()
            .Where(p => p.EditorUserId == userId)
            .OrderByDescending(p => p.SubmittedAt)
            .Take(500)
            .Select(p => new
            {
                p.Id,
                p.SessionId,
                SessionTitle = p.Session!.Title,
                EntityName = p.Layer!.EntityName,
                p.TargetFeatureId,
                p.ClientKey,
                p.ChangeType,
                p.State,
                p.SubmittedAt,
                CompetitorCount = context.Set<Proposal>()
                    .Count(o => o.CompetitionId == p.CompetitionId && o.State <= ProposalState.ProvisionallyRejected),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new MyProposalDto
            {
                ProposalId = r.Id,
                SessionId = r.SessionId,
                SessionTitle = r.SessionTitle,
                EntityName = r.EntityName,
                TargetFeatureId = r.TargetFeatureId,
                ClientKey = r.ClientKey,
                ChangeType = r.ChangeType,
                Status = VersioningGuards.GetEditorFacingStatus(r.State, r.CompetitorCount),
                CompetitorCount = r.CompetitorCount,
                SubmittedAt = r.SubmittedAt,
            })
            .ToList();
    }

    /// <summary>The most sessions one history answer holds; the period filter keeps a real answer far below it.</summary>
    public const int MaxSessions = 1000;

    /// <summary>The editor's submitted sessions, newest first, with how their proposals stand.</summary>
    public static async Task<List<MySessionDto>> GetMySessionsAsync(
        DbContext context, int userId, DateTime? fromUtc = null, CancellationToken cancellationToken = default)
    {
        return await context.Set<VersionSession>().AsNoTracking()
            .Where(s => s.EditorUserId == userId && (fromUtc == null || s.SubmittedAt >= fromUtc))
            .OrderByDescending(s => s.SubmittedAt)
            .Take(MaxSessions)
            .Select(s => new MySessionDto
            {
                SessionId = s.Id,
                Title = s.Title,
                Comment = s.Comment,
                SubmittedAt = s.SubmittedAt,
                ProposalCount = s.Proposals.Count(),
                WaitingCount = s.Proposals.Count(p => p.State <= ProposalState.ProvisionallyRejected),
                CommittedCount = s.Proposals.Count(p => p.State == ProposalState.Committed),
                RejectedCount = s.Proposals.Count(p => p.State == ProposalState.Rejected),
                WithdrawnCount = s.Proposals.Count(p => p.State == ProposalState.Withdrawn),
            })
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The proposals of one of the editor's sessions (none for somebody else's session). The reviewer,
    /// the approver and the reason are given only for a final outcome: until the approver commits, a
    /// review decision is provisional and stays hidden from the editor, as in "my pending".
    /// </summary>
    public static async Task<List<MySessionProposalDto>> GetMySessionProposalsAsync(
        DbContext context, long sessionId, int userId, CancellationToken cancellationToken = default)
    {
        var proposals = context.Set<Proposal>().AsNoTracking()
            .Where(p => p.SessionId == sessionId && p.EditorUserId == userId);

        var rows = await proposals
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                EntityName = p.Layer!.EntityName,
                p.TargetFeatureId,
                p.ChangeType,
                p.State,
                p.SubmittedAt,
                p.FinalizedAt,
                p.CompetitionId,
                CompetitorCount = context.Set<Proposal>()
                    .Count(o => o.CompetitionId == p.CompetitionId && o.State <= ProposalState.ProvisionallyRejected),
            })
            .ToListAsync(cancellationToken);

        var decisions = await context.Set<DecisionRecord>().AsNoTracking()
            .Where(d => (d.Action == DecisionAction.SelectWinner || d.Action == DecisionAction.RejectProposal || d.Action == DecisionAction.Approve)
                     && proposals.Any(p => p.CompetitionId == d.CompetitionId))
            .OrderBy(d => d.Id)
            .Select(d => new { d.CompetitionId, d.ProposalId, d.Action, d.ActorDisplayName, d.Reason })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r =>
            {
                var isFinal = r.State == ProposalState.Committed || r.State == ProposalState.Rejected;

                // a returned competition is decided again: the last record stands
                var review = isFinal
                    ? decisions.LastOrDefault(d => d.ProposalId == r.Id && d.Action != DecisionAction.Approve)
                    : null;

                var approval = isFinal
                    ? decisions.LastOrDefault(d => d.CompetitionId == r.CompetitionId && d.Action == DecisionAction.Approve)
                    : null;

                return new MySessionProposalDto
                {
                    ProposalId = r.Id,
                    EntityName = r.EntityName,
                    TargetFeatureId = r.TargetFeatureId,
                    ChangeType = r.ChangeType,
                    Status = VersioningGuards.GetEditorFacingStatus(r.State, r.CompetitorCount),
                    CompetitorCount = r.CompetitorCount,
                    SubmittedAt = r.SubmittedAt,
                    FinalizedAt = r.FinalizedAt,
                    ReviewerDisplayName = review?.ActorDisplayName,
                    ApproverDisplayName = approval?.ActorDisplayName,
                    Reason = r.State == ProposalState.Rejected ? review?.Reason : null,
                };
            })
            .ToList();
    }
}
