using System.Data.Common;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: the overlap suggestions of a submitted proposal (D30/D45), and their removal once a proposal
/// is finished. A suggestion says "this looks like the same object as that one": a live feature
/// (PendingVsLive, also told to the editor) or another editor's pending proposal (PendingVsPending,
/// reviewers only, blind rule E8).
/// <para>
/// Two shapes are the same object when at least <see cref="MinimumShare"/> of the smaller one lies on the
/// other: for lines the length within <see cref="ToleranceMeters"/> of the other line, for polygons the
/// shared area, for points the distance. Merely touching or crossing is not an overlap: in a network
/// every line touches its neighbours.
/// </para>
/// Table and column names come from EF metadata, for the live table and for the proposal table (which
/// sits in the schema the host chose). SQL Server geography.
/// </summary>
public static class OverlapScan
{
    /// <summary>How far apart two drawings of one object may be.</summary>
    public const double ToleranceMeters = 1;

    /// <summary>The part of the smaller shape that must lie on the other one.</summary>
    public const double MinimumShare = 0.5;

    /// <summary>Scans one saved proposal, adds its suggestions to the context (not saved) and returns the live feature ids.</summary>
    public static async Task<List<long>> RunAsync(
        DbContext context, VersionedLayer layer, Proposal proposal, CancellationToken cancellationToken = default)
    {
        var overlappingLive = new List<long>();

        if (proposal.ProposedGeometry is null)
            return overlappingLive;

        var proposalType = context.Model.FindEntityType(typeof(Proposal))!;
        var proposalTable = $"[{proposalType.GetSchema() ?? "dbo"}].[{proposalType.GetTableName()}]";

        string Column(string propertyName) => $"[{proposalType.FindProperty(propertyName)!.GetColumnName()}]";

        // the proposal's shape, a band around it and its size, once for both scans
        var declare =
            $"DECLARE @g geography = (SELECT {Column(nameof(Proposal.ProposedGeometry))} FROM {proposalTable} WHERE {Column(nameof(Proposal.Id))} = @proposalId); " +
            "DECLARE @near geography = @g.STBuffer(@tolerance); " +
            "DECLARE @dim int = @g.STDimension(); " +
            "DECLARE @size float = CASE @dim WHEN 1 THEN @g.STLength() WHEN 2 THEN @g.STArea() ELSE 0 END; ";

        var now = DateTime.UtcNow;

        var liveType = LiveFeatureReader.FindEntityType(context, layer.EntityName);
        var liveKey = liveType?.FindPrimaryKey()?.Properties.FirstOrDefault()?.GetColumnName();
        var liveShape = liveType?.GetProperties().FirstOrDefault(p => p.ClrType == typeof(Geometry<Point>))?.GetColumnName();

        if (liveType?.GetTableName() is { } liveTable && liveKey is not null && liveShape is not null)
        {
            var sql = declare +
                $"SELECT f.[{liveKey}] FROM [{liveType.GetSchema() ?? "dbo"}].[{liveTable}] f " +
                $"WHERE f.[{liveShape}] IS NOT NULL AND f.[{liveKey}] <> @targetId " +
                $"AND f.[{liveShape}].STIntersects(@near) = 1 AND {SameObject($"f.[{liveShape}]")}";

            overlappingLive = await ReadIdsAsync(context, sql, proposal, cancellationToken);

            foreach (var liveId in overlappingLive)
            {
                context.Set<OverlapSuggestion>().Add(new OverlapSuggestion
                {
                    ProposalId = proposal.Id,
                    Kind = OverlapKind.PendingVsLive,
                    LiveFeatureId = liveId,
                    ComputedAt = now,
                });
            }
        }

        // another editor's pending proposal in the same layer; a competitor on the same feature is
        // already next to this one in its competition
        var shape = "o." + Column(nameof(Proposal.ProposedGeometry));

        var pendingSql = declare +
            $"SELECT o.{Column(nameof(Proposal.Id))} FROM {proposalTable} o " +
            $"WHERE o.{Column(nameof(Proposal.Id))} <> @proposalId " +
            $"AND o.{Column(nameof(Proposal.VersionedLayerId))} = @layerId " +
            $"AND o.{Column(nameof(Proposal.EditorUserId))} <> @editorId " +
            $"AND o.{Column(nameof(Proposal.CompetitionId))} <> @competitionId " +
            $"AND o.{Column(nameof(Proposal.State))} <= {(int)ProposalState.ProvisionallyRejected} " +
            $"AND {shape} IS NOT NULL AND {shape}.STIntersects(@near) = 1 AND {SameObject(shape)}";

        foreach (var otherId in await ReadIdsAsync(context, pendingSql, proposal, cancellationToken))
        {
            context.Set<OverlapSuggestion>().Add(new OverlapSuggestion
            {
                ProposalId = proposal.Id,
                Kind = OverlapKind.PendingVsPending,
                OtherProposalId = otherId,
                ComputedAt = now,
            });
        }

        return overlappingLive;
    }

    /// <summary>
    /// Removes the suggestions of proposals that are finished (committed, rejected, withdrawn), on either
    /// side of the pair: there is nothing left to compare. Runs at once, in the context's transaction.
    /// </summary>
    public static Task RemoveForAsync(DbContext context, IReadOnlyCollection<long> proposalIds, CancellationToken cancellationToken = default)
    {
        if (proposalIds.Count == 0)
            return Task.CompletedTask;

        return context.Set<OverlapSuggestion>()
            .Where(s => proposalIds.Contains(s.ProposalId) || (s.OtherProposalId != null && proposalIds.Contains(s.OtherProposalId.Value)))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The rule of the class summary for one other shape, by the dimension of the proposal's shape.</summary>
    private static string SameObject(string other)
        => "(@dim = 0 " +
           $"OR (@dim = 1 AND {other}.STIntersection(@near).STLength() >= @share * IIF({other}.STLength() < @size, {other}.STLength(), @size)) " +
           $"OR (@dim = 2 AND {other}.STIntersection(@g).STArea() >= @share * IIF({other}.STArea() < @size, {other}.STArea(), @size)))";

    private static async Task<List<long>> ReadIdsAsync(DbContext context, string sql, Proposal proposal, CancellationToken cancellationToken)
    {
        await using var command = LiveFeatureReader.CreateCommand(context, sql);

        Add(command, "@proposalId", proposal.Id);
        Add(command, "@targetId", proposal.TargetFeatureId ?? -1);
        Add(command, "@layerId", proposal.VersionedLayerId);
        Add(command, "@editorId", proposal.EditorUserId);
        Add(command, "@competitionId", proposal.CompetitionId);
        Add(command, "@tolerance", ToleranceMeters);
        Add(command, "@share", MinimumShare);

        var ids = new List<long>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
            ids.Add(Convert.ToInt64(reader.GetValue(0)));

        return ids;
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();

        parameter.ParameterName = name;
        parameter.Value = value;

        command.Parameters.Add(parameter);
    }
}
