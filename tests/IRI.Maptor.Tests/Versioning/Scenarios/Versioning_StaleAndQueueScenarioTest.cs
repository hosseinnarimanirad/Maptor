using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>What happens when the live row moves under a proposal: late arrivals, stale bases, rows that vanish.</summary>
public class Versioning_StaleAndQueueScenarioTest : VersioningScenarioTestBase
{
    [SqlServerFact]
    public void LateArrival_WaitsBehindTheResolvedCompetition_ThenNeedsTheOverrideTwice() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await ReviewAndSelectAsync(host, Rosa, 2, Erik);

        // the feature is already on the approver's desk when Mila saves
        var late = await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        Assert.Equal(EditorFacingStatus.PendingReview, late.Status);

        var competitions = await CompetitionsAsync(host);

        Assert.Equal(2, competitions.Count);
        Assert.Equal(competitions[0].Id, competitions[1].PredecessorCompetitionId);

        // the reviewer sees it, but cannot decide it yet
        var review = await OpenReviewAsync(host, Rosa);
        var row = Assert.Single(review.AllRows);

        Assert.True(row.Item.IsBlockedByPredecessor);

        var compare = await OpenCompareAsync(review, row);

        Assert.False(await VersioningUi.CanPressAsync(review.Window, compare.SelectWinnerCommand));
        Assert.False(await VersioningUi.CanPressAsync(review.Window, compare.CloseNoWinnerCommand));

        review.Window.Close();

        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);
        Assert.Equal("Main 02 / Erik", (await LivePipeAsync(host, 2))!.Name);

        // now it is free, and stale: it was drawn on the state before Erik's change
        review = await OpenReviewAsync(host, Rosa);
        row = Assert.Single(review.AllRows);

        Assert.False(row.Item.IsBlockedByPredecessor);
        Assert.True(row.Item.IsStale);

        compare = await OpenCompareAsync(review, row);

        await SelectWinnerAsync(review, compare, Mila);

        // the compare page asks for the tick itself, before it calls the server
        Assert.Equal(CompetitionCompareViewModel.Localization.StaleOverrideRequiredMessage, Assert.Single(host.Messages));

        host.Messages.Clear();

        await SelectWinnerAsync(review, compare, Mila, staleOverride: true);

        Assert.Empty(host.Messages);

        // the approver has to confirm it too
        var approval = await OpenApprovalAsync(host, Anton);
        var waiting = Assert.Single(approval.Queue.Rows);

        Assert.True(waiting.Item.IsStale);

        await CommitAsync(approval, new[] { waiting });

        // the window refuses by itself; the server refuses too when asked directly
        Assert.Single(host.Messages);

        var direct = await VersioningWebApi.CommitAsync(host.Api.BaseUrl, new CommitRequestDto
        {
            Items = { new CommitItemDto { CompetitionId = waiting.Item.CompetitionId, CompetitionRowVersion = waiting.Item.CompetitionRowVersion } },
        }, httpClient: host.Http(Anton));

        Assert.False(direct.IsSuccess);
        Assert.Equal(Error("StaleBaseRequiresOverride"), direct.Error?.Detail);
        Assert.Equal("Main 02 / Erik", (await LivePipeAsync(host, 2))!.Name);

        host.Messages.Clear();

        await CommitAsync(approval, new[] { approval.RowFor(2) }, staleOverride: true);

        Assert.Empty(host.Messages);
        Assert.Equal("Main 02 / Mila", (await LivePipeAsync(host, 2))!.Name);

        // two replaced states are kept: the seeded one and Erik's
        var timeline = await OpenTimelineAsync(host, Mila, SampleDatabase.WaterPipeLayerKey, 2);

        Assert.Equal(3, timeline.Rows.Count);
    });

    /// <summary>
    /// The approver returns a competition while a later proposal waits behind it: the late arrival joins
    /// the reopened competition, so the reviewer chooses again among all of them.
    /// </summary>
    [SqlServerFact]
    public void Return_WhileALateArrivalWaits_PutsItIntoTheReopenedCompetition() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await ReviewAndSelectAsync(host, Rosa, 2, Erik);
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        var approval = await OpenApprovalAsync(host, Anton);

        await ReturnAsync(approval, approval.RowFor(2), "Please look again");

        Assert.Empty(host.Messages);
        Assert.Empty(approval.Queue.Rows);

        var competitions = await CompetitionsAsync(host);

        Assert.Equal(CompetitionState.Open, competitions[0].State);
        Assert.Equal(CompetitionState.Dissolved, competitions[1].State);
        Assert.All(await ProposalsAsync(host), p =>
        {
            Assert.Equal(ProposalState.Submitted, p.State);
            Assert.Equal(competitions[0].Id, p.CompetitionId);
        });

        // one competition of two, free to decide; the late one wins and goes live
        var review = await OpenReviewAsync(host, Rosa);
        var row = Assert.Single(review.AllRows);

        Assert.Equal(2, row.Item.ProposalCount);
        Assert.False(row.Item.IsBlockedByPredecessor);

        var compare = await OpenCompareAsync(review, row);

        await SelectWinnerAsync(review, compare, Mila, reason: "Mila's is the newer survey");
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);
        Assert.Equal("Main 02 / Mila", (await LivePipeAsync(host, 2))!.Name);
    });

    /// <summary>
    /// A session is sent whole or not at all: one feature that is already with the approver refuses the
    /// editor's whole session, the other features in it included. The edits stay on the map, unsaved, and
    /// the message names the feature that is in the way, so the editor knows which edit to undo.
    /// </summary>
    [SqlServerFact]
    public void OneFeatureWithTheApprover_RefusesTheWholeSession_AndNamesTheFeature() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await ReviewAndSelectAsync(host, Rosa, 2, Erik);

        var layer = await host.OpenLayerAsync(Erik, Pipes);

        layer.SetAttribute(layer.Feature(2), "Name", "Main 02 / Erik again");
        layer.SetAttribute(layer.Feature(3), "Name", "Main 03 / Erik");

        var refused = await Assert.ThrowsAsync<VersioningException>(() => layer.SubmitAsync("two pipes"));

        Assert.Equal("ProposalUnderApproval", refused.Code);
        Assert.Equal("2", Assert.Single(refused.MessageResourceParameters!).ToString());
        Assert.Contains("feature 2 ", IRI.Maptor.Extensions.DomainExceptionExtensions.GetLocalizedMessage(refused));
        Assert.True(layer.Source.HasPendingChanges);
        Assert.Equal(2, layer.Versioned.CountPendingChanges());
        Assert.Single(await ProposalsAsync(host));
    });

    /// <summary>
    /// A proposal whose live row changed behind it: "accept selected" has no override, so the reviewer is
    /// sent to the compare page. With the override at both desks only what the editor changed is written,
    /// so the other change stays live (B5, fixed 2026-12-18).
    /// </summary>
    [SqlServerFact]
    public void StaleSingle_CannotBeBulkAccepted_AndTheOverrideWritesOnlyWhatTheEditorChanged() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 3, "Main 03 / Erik");

        // someone changes another field of the live row meanwhile
        await using (var db = host.Db())
            await db.WaterPipes.Where(p => p.Id == 3).ExecuteUpdateAsync(s => s.SetProperty(p => p.DiameterMm, 999));

        var review = await OpenReviewAsync(host, Rosa);
        var row = Assert.Single(review.Queue.Singles);

        Assert.True(row.Item.IsStale);

        await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));
        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        Assert.Contains("StaleBaseRequiresOverride", Assert.Single(host.Messages));
        Assert.Single(review.Queue.Singles);

        host.Messages.Clear();

        var compare = await OpenCompareAsync(review, review.RowFor(3));

        await SelectWinnerAsync(review, compare, Erik, staleOverride: true);
        await ApproveAllAsync(host, Anton, staleOverride: true);

        Assert.Empty(host.Messages);

        var live = (await LivePipeAsync(host, 3))!;

        Assert.Equal("Main 03 / Erik", live.Name);
        Assert.Equal(999, live.DiameterMm);

        await using (var db = host.Db())
        {
            Assert.Equal("""["Name"]""", (await db.Set<Proposal>().AsNoTracking().SingleAsync()).ChangedAttributeNamesJson);

            // a proposal from before the names were recorded is still written whole
            await db.Set<Proposal>().ExecuteUpdateAsync(s => s.SetProperty(p => p.ChangedAttributeNamesJson, (string?)null));
        }

        await SubmitRenameAsync(host, Mila, 4, "Main 04 / Mila");

        await using (var db = host.Db())
        {
            await db.Set<Proposal>().ExecuteUpdateAsync(s => s.SetProperty(p => p.ChangedAttributeNamesJson, (string?)null));
            await db.WaterPipes.Where(p => p.Id == 4).ExecuteUpdateAsync(s => s.SetProperty(p => p.DiameterMm, 999));
        }

        await ReviewAndSelectAsync(host, Rosa, 4, Mila, staleOverride: true);
        await ApproveAllAsync(host, Anton, staleOverride: true);

        Assert.Empty(host.Messages);
        Assert.NotEqual(999, (await LivePipeAsync(host, 4))!.DiameterMm);
    });

    /// <summary>
    /// A commit is all or nothing: one row whose live feature is gone stops the whole batch. The approver
    /// can only send that one back; the reviewer can then only reject it.
    /// </summary>
    [SqlServerFact]
    public void OrphanAtApproval_StopsTheWholeBatch_AndCanOnlyBeRejected() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        layer.SetAttribute(layer.Feature(3), "Name", "Main 03 / Erik");
        layer.SetAttribute(layer.Feature(4), "Name", "Main 04 / Erik");

        await layer.SubmitAsync("two pipes");

        var review = await OpenReviewAsync(host, Rosa);

        foreach (var single in review.Queue.Singles)
            await VersioningUi.CheckAsync(review.Window, single, nameof(single.IsSelected));

        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        review.Window.Close();

        await using (var db = host.Db())
            await db.WaterPipes.Where(p => p.Id == 3).ExecuteDeleteAsync();

        var approval = await OpenApprovalAsync(host, Anton);

        Assert.True(approval.RowFor(3).Item.IsOrphaned);

        await CommitAsync(approval, approval.Queue.Rows.ToList(), staleOverride: true);

        Assert.Equal(Error("OrphanedTarget"), Assert.Single(host.Messages));
        Assert.Equal("Main 04", (await LivePipeAsync(host, 4))!.Name);

        host.Messages.Clear();

        // the good one alone goes through
        await VersioningUi.CheckAsync(approval.Window, approval.RowFor(3), "IsSelected", false);
        await VersioningUi.PressAsync(approval.Window, approval.Queue.CommitSelectedCommand, null, approval.Busy);

        Assert.Empty(host.Messages);
        Assert.Equal("Main 04 / Erik", (await LivePipeAsync(host, 4))!.Name);

        await ReturnAsync(approval, approval.RowFor(3), "The pipe no longer exists");

        Assert.Empty(host.Messages);

        review = await OpenReviewAsync(host, Rosa);

        var orphan = Assert.Single(review.AllRows);

        Assert.True(orphan.Item.IsOrphaned);

        var compare = await OpenCompareAsync(review, orphan);

        Assert.False(await VersioningUi.CanPressAsync(review.Window, compare.SelectWinnerCommand));

        await VersioningUi.TypeAsync(review.Window, compare, nameof(compare.ReasonForAll), "The pipe was removed");
        await VersioningUi.PressAsync(review.Window, compare.CloseNoWinnerCommand, null, review.Busy);

        Assert.Empty(host.Messages);
        Assert.Equal(ProposalState.Rejected, (await ProposalsAsync(host)).Single(p => p.TargetFeatureId == 3).State);
    });

    [SqlServerFact]
    public void DeleteWins_OverAnUpdate_AndALaterProposalIsLeftWithoutAFeature() => Scenario(async host =>
    {
        var eriks = await host.OpenLayerAsync(Erik, Pipes);

        eriks.Delete(eriks.Feature(6));

        await eriks.SubmitAsync("remove 6");
        await SubmitRenameAsync(host, Mila, 6, "Main 06 / Mila");

        var review = await OpenReviewAsync(host, Rosa);
        var row = Assert.Single(review.Queue.Competitions);

        Assert.True(row.Item.HasDelete);

        var compare = await OpenCompareAsync(review, row);

        await SelectWinnerAsync(review, compare, Erik, reason: "The pipe was taken out");

        review.Window.Close();

        // a third editor saves while the delete waits for the approver
        await SubmitRenameAsync(host, Jonas, 6, "Main 06 / Jonas");
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);
        Assert.Null(await LivePipeAsync(host, 6));

        review = await OpenReviewAsync(host, Rosa);

        var left = Assert.Single(review.AllRows);

        Assert.True(left.Item.IsOrphaned);

        compare = await OpenCompareAsync(review, left);

        Assert.False(await VersioningUi.CanPressAsync(review.Window, compare.SelectWinnerCommand));

        await VersioningUi.TypeAsync(review.Window, compare, nameof(compare.ReasonForAll), "The pipe was deleted");
        await VersioningUi.PressAsync(review.Window, compare.CloseNoWinnerCommand, null, review.Busy);

        Assert.Empty(host.Messages);

        // known gap (B7): nobody told Jonas his feature had gone until the reviewer got to it
        Assert.DoesNotContain(await NotificationsAsync(host), n => n.Type == NotificationType.Orphaned);
        Assert.Contains(await NotificationsAsync(host, Jonas), n => n.Type == NotificationType.ClosedNoWinner);
    });
}
