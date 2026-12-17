using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: the counted summary of proposals (in total, by editor and by layer) for a period, within
/// what the caller may see. It only reads. The proposals of the period are read as small rows and
/// grouped here, so the three groupings are counted by one rule.
/// </summary>
public static class VersioningReportService
{
    /// <summary>
    /// The editors a reviewer's report covers: those with a proposal in a competition this reviewer has
    /// decided. Nothing assigns editors to reviewers; the review queue is open to every reviewer.
    /// </summary>
    public static async Task<List<int>> GetReviewedEditorIdsAsync(
        DbContext context, int reviewerUserId, CancellationToken cancellationToken = default)
    {
        return await context.Set<Proposal>().AsNoTracking()
            .Where(p => context.Set<DecisionRecord>().Any(d =>
                d.CompetitionId == p.CompetitionId
                && d.ActorUserId == reviewerUserId
                && (d.Action == DecisionAction.SelectWinner || d.Action == DecisionAction.RejectProposal || d.Action == DecisionAction.CloseNoWinner)))
            .Select(p => p.EditorUserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public static async Task<VersioningReportDto> GetReportAsync(
        DbContext context, VersioningReportFilterDto filter, int callerUserId, VersioningReportAccess access,
        CancellationToken cancellationToken = default)
    {
        var query = context.Set<Proposal>().AsNoTracking().AsQueryable();

        if (access == VersioningReportAccess.Own)
        {
            query = query.Where(p => p.EditorUserId == callerUserId);
        }
        else if (access == VersioningReportAccess.ReviewedEditors)
        {
            var editorIds = await GetReviewedEditorIdsAsync(context, callerUserId, cancellationToken);

            editorIds.Add(callerUserId);

            query = query.Where(p => editorIds.Contains(p.EditorUserId));
        }

        if (filter.FromUtc is not null)
            query = query.Where(p => p.SubmittedAt >= filter.FromUtc);

        if (filter.LayerKey is not null)
            query = query.Where(p => p.Layer!.LayerKey == filter.LayerKey);

        var rows = await query
            .Select(p => new Row
            {
                ProposalId = p.Id,
                EditorUserId = p.EditorUserId,
                EditorDisplayName = p.EditorDisplayName,
                SessionId = p.SessionId,
                LayerKey = p.Layer!.LayerKey,
                LayerName = p.Layer.DisplayName,
                EntityName = p.Layer.EntityName,
                TargetFeatureId = p.TargetFeatureId,
                ChangeType = p.ChangeType,
                State = p.State,
                SubmittedAt = p.SubmittedAt,
                FinalizedAt = p.FinalizedAt,
                GeometryChanged = p.GeometryChanged,
                ChangedAttributeCount = p.ChangedAttributeCount,
                CompetitionId = p.CompetitionId,
            })
            .ToListAsync(cancellationToken);

        var returned = (await context.Set<DecisionRecord>().AsNoTracking()
                .Where(d => d.Action == DecisionAction.Return && query.Any(p => p.CompetitionId == d.CompetitionId))
                .Select(d => d.CompetitionId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var report = new VersioningReportDto
        {
            // the choice of editors does not shrink when one of them is chosen
            Editors = rows
                .GroupBy(r => r.EditorUserId)
                .Select(g => new VersioningReportEditorDto { UserId = g.Key, DisplayName = g.OrderByDescending(r => r.ProposalId).First().EditorDisplayName })
                .OrderBy(e => e.DisplayName, StringComparer.CurrentCulture)
                .ToList(),
        };

        if (filter.EditorUserId is not null)
            rows = rows.Where(r => r.EditorUserId == filter.EditorUserId).ToList();

        report.Total = Summarize(string.Empty, rows, returned);

        report.ByEditor = rows
            .GroupBy(r => r.EditorUserId)
            .Select(g =>
            {
                var row = Summarize(g.OrderByDescending(r => r.ProposalId).First().EditorDisplayName, g.ToList(), returned);
                row.EditorUserId = g.Key;
                return row;
            })
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();

        report.ByLayer = rows
            .GroupBy(r => r.LayerKey)
            .Select(g =>
            {
                var first = g.First();
                var row = Summarize(string.IsNullOrWhiteSpace(first.LayerName) ? first.EntityName : first.LayerName, g.ToList(), returned);
                row.LayerKey = g.Key;
                return row;
            })
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();

        return report;
    }

    private static VersioningReportRowDto Summarize(string name, IReadOnlyCollection<Row> rows, HashSet<long> returnedCompetitions)
    {
        var updates = rows.Where(r => r.ChangeType == ProposalChangeType.Update).ToList();

        var decided = rows
            .Where(r => r.FinalizedAt is not null && (r.State == ProposalState.Committed || r.State == ProposalState.Rejected))
            .Select(r => (r.FinalizedAt!.Value - r.SubmittedAt).TotalHours)
            .ToList();

        return new VersioningReportRowDto
        {
            Name = name,
            Sessions = rows.Select(r => r.SessionId).Distinct().Count(),
            Proposals = rows.Count,
            // a create has no feature yet (or its own new one): each is a feature of its own
            Features = rows.Select(r => (r.LayerKey, r.ChangeType == ProposalChangeType.Create ? -r.ProposalId : r.TargetFeatureId ?? -r.ProposalId)).Distinct().Count(),
            Creates = rows.Count(r => r.ChangeType == ProposalChangeType.Create),
            Updates = updates.Count,
            Deletes = rows.Count(r => r.ChangeType == ProposalChangeType.Delete),
            AttributeOnly = updates.Count(r => r.GeometryChanged == false && r.ChangedAttributeCount > 0),
            GeometryOnly = updates.Count(r => r.GeometryChanged == true && r.ChangedAttributeCount == 0),
            AttributeAndGeometry = updates.Count(r => r.GeometryChanged == true && r.ChangedAttributeCount > 0),
            Waiting = rows.Count(r => r.State <= ProposalState.ProvisionallyRejected),
            Committed = rows.Count(r => r.State == ProposalState.Committed),
            Rejected = rows.Count(r => r.State == ProposalState.Rejected),
            Withdrawn = rows.Count(r => r.State == ProposalState.Withdrawn),
            Returned = rows.Count(r => returnedCompetitions.Contains(r.CompetitionId)),
            AverageWaitHours = decided.Count == 0 ? null : Math.Round(decided.Average(), 1),
        };
    }

    private sealed class Row
    {
        public long ProposalId { get; set; }
        public int EditorUserId { get; set; }
        public string EditorDisplayName { get; set; } = string.Empty;
        public long SessionId { get; set; }
        public Guid LayerKey { get; set; }
        public string? LayerName { get; set; }
        public string EntityName { get; set; } = string.Empty;
        public long? TargetFeatureId { get; set; }
        public ProposalChangeType ChangeType { get; set; }
        public ProposalState State { get; set; }
        public DateTime SubmittedAt { get; set; }
        public DateTime? FinalizedAt { get; set; }
        public bool? GeometryChanged { get; set; }
        public int? ChangedAttributeCount { get; set; }
        public long CompetitionId { get; set; }
    }
}
