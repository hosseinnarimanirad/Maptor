using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>The normal path of one change: editor → reviewer → approver → live table, for each kind of change.</summary>
public class Versioning_MainPathScenarioTest : VersioningScenarioTestBase
{
    [SqlServerFact]
    public void Update_GoesFromEditorThroughReviewAndApprovalToLive() => Scenario(async host =>
    {
        // editor: the layer opens as a versioned one; Save submits and the map goes back to the live state
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        Assert.True(layer.IsVersioned);
        Assert.Equal(SampleDatabase.SeededPipeCount, layer.Features.Count);

        var submitted = await SubmitRenameAsync(host, Erik, 3, "Main 03 (relined)", layer);

        Assert.Equal(EditorFacingStatus.PendingReview, submitted.Status);
        Assert.Equal(1, submitted.CompetitorCount);
        Assert.False(layer.Source.HasPendingChanges);
        Assert.Equal("Main 03", layer.Feature(3).Attributes["Name"]);
        Assert.Equal("Main 03", (await LivePipeAsync(host, 3))!.Name);

        var mine = await OpenMyPendingAsync(host, Erik);

        Assert.Equal(EditorFacingStatus.PendingReview, Assert.Single(mine.Rows).Item.Status);

        // reviewer: one single-proposal row; tick it and accept
        var review = await OpenReviewAsync(host, Rosa);

        Assert.Empty(review.Queue.Competitions);

        var row = Assert.Single(review.Queue.Singles);

        Assert.Equal(3, row.Item.TargetFeatureId);
        Assert.False(row.Item.IsStale);

        await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));
        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        Assert.Empty(review.Queue.Singles);
        Assert.Empty(host.Messages);
        Assert.Equal("Main 03", (await LivePipeAsync(host, 3))!.Name);

        // the editor still sees "under review", nothing more
        mine = await OpenMyPendingAsync(host, Erik);

        Assert.Equal(EditorFacingStatus.UnderReview, Assert.Single(mine.Rows).Item.Status);

        // approver: one row; commit
        var approval = await OpenApprovalAsync(host, Anton);
        var waiting = Assert.Single(approval.Queue.Rows);

        Assert.Equal(Erik.Name, waiting.Item.WinnerEditorDisplayName);
        Assert.Equal(Rosa.Name, waiting.Item.ReviewerDisplayName);

        await CommitAsync(approval, new[] { waiting });

        Assert.Empty(approval.Queue.Rows);
        Assert.Empty(host.Messages);

        // live changed, stamped with the editor (not the approver); the old state is history
        var live = (await LivePipeAsync(host, 3))!;

        Assert.Equal("Main 03 (relined)", live.Name);
        Assert.Equal(Erik.Id, live.LastUpdatedById);
        Assert.Equal(Erik.Name, live.LastUpdatedByFullName);

        var proposal = Assert.Single(await ProposalsAsync(host));

        Assert.Equal(ProposalState.Committed, proposal.State);
        Assert.Equal(CompetitionState.Committed, proposal.Competition!.State);

        await using (var db = host.Db())
        {
            var history = await db.Set<FeatureHistory>().AsNoTracking().SingleAsync();

            Assert.Equal(3, history.FeatureId);
            Assert.Contains("\"Name\":\"Main 03\"", history.AttributesJson);

            var batch = await db.Set<CommitBatch>().AsNoTracking().SingleAsync();

            Assert.Equal(Anton.Id, batch.ApproverUserId);
        }

        // the editor is told, and the timeline shows the live state on top of the replaced one
        var (_, inbox) = await OpenInboxAsync(host, Erik);

        Assert.Equal(NotificationType.Committed, Assert.Single(inbox.Rows).Item.Type);

        var timeline = await OpenTimelineAsync(host, Erik, SampleDatabase.WaterPipeLayerKey, 3);

        Assert.Equal(2, timeline.Rows.Count);
        Assert.False(timeline.IsDeleted);
    });

    [SqlServerFact]
    public void Create_GetsItsIdAtCommit_AndHasNoHistoryRow() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        layer.Draw(SampleDatabase.Line(4.95, 45.75, 4.955, 45.755), EditorLayer.PipeAttributes("New main"));

        var submitted = (await layer.SubmitAsync("new main")).Proposals.Single();

        Assert.Equal(EditorFacingStatus.PendingReview, submitted.Status);
        Assert.Empty(submitted.OverlappingLiveFeatureIds);
        Assert.Equal(SampleDatabase.SeededPipeCount, layer.Features.Count);

        var review = await OpenReviewAsync(host, Rosa);
        var row = Assert.Single(review.Queue.Singles);

        Assert.Null(row.Item.TargetFeatureId);

        await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));
        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);

        await using var db = host.Db();

        var created = await db.WaterPipes.AsNoTracking().SingleAsync(p => p.Name == "New main");

        Assert.Equal(Erik.Id, created.CreatedById);
        Assert.Equal(200, created.DiameterMm);
        Assert.Equal(6.0, created.PressureBar);
        Assert.True(created.IsActive);

        // the proposal and its competition learn the new id
        var proposal = Assert.Single(await ProposalsAsync(host));

        Assert.Equal(created.Id, proposal.TargetFeatureId);
        Assert.Equal(created.Id, proposal.Competition!.TargetFeatureId);

        // nothing was replaced, so there is no history row: the timeline of a new feature is the live row alone
        Assert.Equal(0, await db.Set<FeatureHistory>().CountAsync());

        var timeline = await OpenTimelineAsync(host, Erik, SampleDatabase.WaterPipeLayerKey, created.Id);

        Assert.True(Assert.Single(timeline.Rows).IsLive);
    });

    [SqlServerFact]
    public void Delete_RemovesTheLiveRow_AndKeepsItInHistory() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        layer.Delete(layer.Feature(5));

        var submitted = (await layer.SubmitAsync("remove 5")).Proposals.Single();

        Assert.Equal(EditorFacingStatus.PendingReview, submitted.Status);
        Assert.NotNull(await LivePipeAsync(host, 5));
        Assert.Equal(SampleDatabase.SeededPipeCount, layer.Features.Count);

        var review = await OpenReviewAsync(host, Rosa);
        var row = Assert.Single(review.Queue.Singles);

        Assert.True(row.Item.HasDelete);

        await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));
        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        var approval = await OpenApprovalAsync(host, Anton);

        Assert.True(approval.RowFor(5).IsDelete);

        await CommitAsync(approval, approval.Queue.Rows.ToList());

        Assert.Empty(host.Messages);
        Assert.Null(await LivePipeAsync(host, 5));

        var timeline = await OpenTimelineAsync(host, Erik, SampleDatabase.WaterPipeLayerKey, 5);

        Assert.True(timeline.IsDeleted);
        Assert.False(Assert.Single(timeline.Rows).IsLive);
    });

    [SqlServerFact]
    public void OneSession_WithUpdateCreateAndDelete_IsOneDigestPerEvent() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        layer.Reshape(layer.Feature(4), SampleDatabase.PipeLine(4, shiftDegrees: 0.0005));
        layer.Draw(SampleDatabase.Line(4.95, 45.75, 4.955, 45.755), EditorLayer.PipeAttributes("New main"));
        layer.Delete(layer.Feature(5));

        Assert.Equal(3, layer.Versioned.CountPendingChanges());

        var session = await layer.SubmitAsync("spring works");

        Assert.Equal(3, session.Proposals.Count);
        Assert.False(layer.Source.HasPendingChanges);

        var review = await OpenReviewAsync(host, Rosa);

        Assert.Equal(3, review.Queue.Singles.Count);

        foreach (var row in review.Queue.Singles)
            await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));

        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);

        // one commit batch, one "committed" notification for the editor with the three features in it
        await using var db = host.Db();

        Assert.Equal(3, (await db.Set<CommitBatch>().AsNoTracking().SingleAsync()).CompetitionCount);

        var (_, inbox) = await OpenInboxAsync(host, Erik);
        var digest = Assert.Single(inbox.Rows);

        Assert.Equal(NotificationType.Committed, digest.Item.Type);
        Assert.Equal(3, digest.Item.ItemCount);
        Assert.Equal(session.SessionId, digest.Item.SessionId);

        // the reshaped pipe moved
        var moved = (await LivePipeAsync(host, 4))!.SHAPE!.Points[0];

        Assert.Equal(SampleDatabase.PipeLine(4, 0.0005).Points[0].X, moved.X, 6);
        Assert.Null(await LivePipeAsync(host, 5));
        Assert.Equal(SampleDatabase.SeededPipeCount, await db.WaterPipes.CountAsync());
    });
}
