using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>Two editors on one feature: joining, comparing, selecting, rejecting all, returning, and two reviewers at once.</summary>
public class Versioning_CompetitionScenarioTest : VersioningScenarioTestBase
{
    [SqlServerFact]
    public void TwoEditors_OneFeature_WinnerCommits_LoserLearnsOnlyAtCommit() => Scenario(async host =>
    {
        var first = await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        var second = await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        Assert.Equal(EditorFacingStatus.PendingReview, first.Status);
        Assert.Equal(EditorFacingStatus.InCompetition, second.Status);
        Assert.Equal(2, second.CompetitorCount);

        // the first editor is told the count, and sees it in "my pending"
        var (_, eriksInbox) = await OpenInboxAsync(host, Erik);

        Assert.Equal(NotificationType.CompetitionJoined, Assert.Single(eriksInbox.Rows).Item.Type);

        var eriks = Assert.Single((await OpenMyPendingAsync(host, Erik)).Rows);

        Assert.Equal(EditorFacingStatus.InCompetition, eriks.Item.Status);
        Assert.Equal(2, eriks.Item.CompetitorCount);

        // any editor can ask who has something pending on a feature: count and names, no content
        var status = VersioningSampleHost.Unwrap(await VersioningWebApi.GetPendingStatusAsync(
            host.Api.BaseUrl, SampleDatabase.WaterPipeLayerKey, 2, httpClient: host.Http(Jonas)));

        Assert.Equal(2, status.Count);
        Assert.Equal(new[] { Erik.Name, Mila.Name }, status.Authors.OrderBy(a => a));
        Assert.False(status.HasOwn);

        // reviewer: one competition of two, no single rows
        var review = await OpenReviewAsync(host, Rosa);

        Assert.Empty(review.Queue.Singles);

        var row = Assert.Single(review.Queue.Competitions);

        Assert.Equal(2, row.Item.ProposalCount);
        Assert.Equal(CompetitionKind.IdCollision, row.Item.Kind);

        var compare = await OpenCompareAsync(review, row);

        Assert.Equal(2, compare.Proposals.Count);

        var nameRow = compare.AttributeRows.Single(r => r.FieldName == "Name");

        Assert.Equal("Main 02", nameRow.LiveValue);
        Assert.Equal(new[] { "Main 02 / Erik", "Main 02 / Mila" }, nameRow.Cells.Select(c => c.Value));
        Assert.All(nameRow.Cells, c => Assert.True(c.IsChanged));

        // a winner cannot be selected without a reason for the loser
        await SelectWinnerAsync(review, compare, Mila);

        Assert.Equal(CompetitionCompareViewModel.Localization.RejectionReasonRequiredMessage, Assert.Single(host.Messages));
        Assert.Equal(CompetitionState.Open, (await CompetitionsAsync(host)).Single().State);

        host.Messages.Clear();

        await SelectWinnerAsync(review, compare, Mila, reason: "Mila's survey is newer");

        Assert.Empty(host.Messages);
        Assert.Null(review.Queue.CurrentCompare);
        Assert.Empty(review.Queue.Competitions);

        // the loser sees "under review", exactly like the winner, and has no rejection in the inbox yet
        Assert.Equal(EditorFacingStatus.UnderReview, Assert.Single((await OpenMyPendingAsync(host, Erik)).Rows).Item.Status);
        Assert.Equal(EditorFacingStatus.UnderReview, Assert.Single((await OpenMyPendingAsync(host, Mila)).Rows).Item.Status);
        Assert.DoesNotContain(await NotificationsAsync(host, Erik), n => n.Type == NotificationType.Rejected);

        // approver
        var approval = await OpenApprovalAsync(host, Anton);
        var waiting = Assert.Single(approval.Queue.Rows);

        Assert.Equal(2, waiting.Item.ProposalCount);
        Assert.Equal(Mila.Name, waiting.Item.WinnerEditorDisplayName);

        await CommitAsync(approval, new[] { waiting });

        Assert.Empty(host.Messages);

        var live = (await LivePipeAsync(host, 2))!;

        Assert.Equal("Main 02 / Mila", live.Name);
        Assert.Equal(Mila.Id, live.LastUpdatedById);

        var proposals = await ProposalsAsync(host);

        Assert.Equal(ProposalState.Rejected, proposals.Single(p => p.EditorUserId == Erik.Id).State);
        Assert.Equal(ProposalState.Committed, proposals.Single(p => p.EditorUserId == Mila.Id).State);

        // now the loser is told, with the reviewer's reason
        (_, eriksInbox) = await OpenInboxAsync(host, Erik);

        var rejection = eriksInbox.Rows.Single(r => r.Item.Type == NotificationType.Rejected);

        Assert.Equal("Mila's survey is newer", Assert.Single(rejection.Item.Reasons));

        var (_, milasInbox) = await OpenInboxAsync(host, Mila);

        Assert.Equal(NotificationType.Committed, Assert.Single(milasInbox.Rows).Item.Type);
    });

    [SqlServerFact]
    public void RejectAll_IsFinalAtOnce_AndNeedsNoApprover() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        var review = await OpenReviewAsync(host, Rosa);
        var compare = await OpenCompareAsync(review, review.RowFor(2));

        // the reason is required here too
        await VersioningUi.PressAsync(review.Window, compare.CloseNoWinnerCommand, null, review.Busy);

        Assert.Equal(CompetitionCompareViewModel.Localization.RejectionReasonRequiredMessage, Assert.Single(host.Messages));

        host.Messages.Clear();

        await VersioningUi.TypeAsync(review.Window, compare, nameof(compare.ReasonForAll), "Neither matches the as-built drawing");
        await VersioningUi.PressAsync(review.Window, compare.CloseNoWinnerCommand, null, review.Busy);

        Assert.Empty(host.Messages);
        Assert.Empty(review.AllRows);

        Assert.All(await ProposalsAsync(host), p => Assert.Equal(ProposalState.Rejected, p.State));
        Assert.Equal(CompetitionState.ClosedNoWinner, (await CompetitionsAsync(host)).Single().State);
        Assert.Equal("Main 02", (await LivePipeAsync(host, 2))!.Name);

        Assert.Empty((await OpenApprovalAsync(host, Anton)).Queue.Rows);

        foreach (var editor in new[] { Erik, Mila })
        {
            var (_, inbox) = await OpenInboxAsync(host, editor);
            var closed = inbox.Rows.Single(r => r.Item.Type == NotificationType.ClosedNoWinner);

            Assert.Equal("Neither matches the as-built drawing", Assert.Single(closed.Item.Reasons));
        }
    });

    [SqlServerFact]
    public void Return_PutsEveryoneBackInPlay_AndTheReviewerCanChooseAgain() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");
        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "first choice");

        var approval = await OpenApprovalAsync(host, Anton);
        var row = approval.RowFor(2);

        // a return needs a reason
        await VersioningUi.PressAsync(approval.Window, approval.Queue.ReturnCommand, row, approval.Busy);

        Assert.Single(host.Messages);
        Assert.Equal(CompetitionState.Resolved, (await CompetitionsAsync(host)).Single().State);

        host.Messages.Clear();

        await ReturnAsync(approval, row, "Check Erik's version against the field notes");

        Assert.Empty(host.Messages);
        Assert.Empty(approval.Queue.Rows);

        var competition = (await CompetitionsAsync(host)).Single();

        Assert.Equal(CompetitionState.Open, competition.State);
        Assert.Null(competition.WinnerProposalId);
        Assert.All(await ProposalsAsync(host), p => Assert.Equal(ProposalState.Submitted, p.State));

        // the reviewer who chose is told why; the editors were never told anything
        var (_, rosasInbox) = await OpenInboxAsync(host, Rosa);
        var returned = Assert.Single(rosasInbox.Rows);

        Assert.Equal(NotificationType.Returned, returned.Item.Type);
        Assert.Equal("Check Erik's version against the field notes", Assert.Single(returned.Item.Reasons));
        Assert.DoesNotContain(await NotificationsAsync(host), n => n.Type == NotificationType.Rejected);

        // second round: the earlier loser wins
        await ReviewAndSelectAsync(host, Rosa, 2, Erik, reason: "second choice");
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);
        Assert.Equal("Main 02 / Erik", (await LivePipeAsync(host, 2))!.Name);

        var proposals = await ProposalsAsync(host);

        Assert.Equal(ProposalState.Committed, proposals.Single(p => p.EditorUserId == Erik.Id).State);
        Assert.Equal(ProposalState.Rejected, proposals.Single(p => p.EditorUserId == Mila.Id).State);

        // the loser's notification carries the reason of the round that counted
        var rejection = (await NotificationsAsync(host, Mila)).Single(n => n.Type == NotificationType.Rejected);

        Assert.Contains("second choice", rejection.PayloadJson);
    });

    [SqlServerFact]
    public void TwoReviewers_OnOneCompetition_TheSecondIsRefused() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        var rosas = await OpenReviewAsync(host, Rosa);
        var claras = await OpenReviewAsync(host, Clara);

        var rosasCompare = await OpenCompareAsync(rosas, rosas.RowFor(2));
        var clarasCompare = await OpenCompareAsync(claras, claras.RowFor(2));

        await SelectWinnerAsync(rosas, rosasCompare, Erik, reason: "Rosa's choice");

        Assert.Empty(host.Messages);

        await SelectWinnerAsync(claras, clarasCompare, Mila, reason: "Clara's choice");

        Assert.Equal(Error("CompetitionAlreadyResolved"), Assert.Single(host.Messages));

        var competition = (await CompetitionsAsync(host)).Single();
        var winner = (await ProposalsAsync(host)).Single(p => p.Id == competition.WinnerProposalId);

        Assert.Equal(Erik.Id, winner.EditorUserId);
    });

    [SqlServerFact]
    public void SubmittingAgain_ReplacesTheEditorsEarlierProposal() => Scenario(async host =>
    {
        var first = await SubmitRenameAsync(host, Erik, 2, "Main 02 / first try");
        var second = await SubmitRenameAsync(host, Erik, 2, "Main 02 / second try");

        Assert.Equal(first.ProposalId, second.SupersededProposalId);
        Assert.Equal(EditorFacingStatus.PendingReview, second.Status);
        Assert.Equal(1, second.CompetitorCount);

        var proposals = await ProposalsAsync(host);
        var old = proposals.Single(p => p.Id == first.ProposalId);

        Assert.Equal(ProposalState.Withdrawn, old.State);
        Assert.Equal(WithdrawCause.Superseded, old.WithdrawCause);
        Assert.Single(await CompetitionsAsync(host));
        Assert.Empty(await NotificationsAsync(host));

        var review = await OpenReviewAsync(host, Rosa);

        Assert.Equal(second.ProposalId, Assert.Single(review.Queue.Singles).Item.SingleProposalId);

        // "my pending" keeps the replaced one, shown as withdrawn
        var mine = await OpenMyPendingAsync(host, Erik);

        Assert.Equal(
            new[] { EditorFacingStatus.PendingReview, EditorFacingStatus.Withdrawn },
            mine.Rows.Select(r => r.Item.Status).OrderBy(s => s));
    });

    /// <summary>
    /// The grid marks what the editor changed and nothing else. The key and the audit columns of the
    /// live row are not listed at all: a proposal never sets them.
    /// </summary>
    [SqlServerFact]
    public void CompareGrid_MarksOnlyTheFieldsTheEditorChanged() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");

        var review = await OpenReviewAsync(host, Rosa);
        var compare = await OpenCompareAsync(review, review.RowFor(2));

        var marked = compare.AttributeRows.Where(r => r.Cells[0].IsChanged).Select(r => r.FieldName).ToList();

        Assert.Equal(new[] { "Name" }, marked);
        Assert.Equal(
            new[] { "DiameterMm", "InstalledAt", "IsActive", "Material", "Name", "PressureBar" },
            compare.AttributeRows.Select(r => r.FieldName));
    });

    /// <summary>
    /// The approver opens the compare of a waiting competition: both proposals next to the live row,
    /// the reviewer's choice and reason, and nothing to decide on that page. The route answers only
    /// for a competition that waits for approval.
    /// </summary>
    [SqlServerFact]
    public void Approver_ComparesTheWaitingCompetition_BeforeCommitting() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");
        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "Mila's survey is newer");

        var approval = await OpenApprovalAsync(host, Anton);
        var compare = await OpenCompareAsync(approval, approval.RowFor(2));

        Assert.False(approval.Queue.IsQueueVisible);
        Assert.True(compare.IsReadOnly);
        Assert.Equal(Rosa.Name, compare.ReviewerDisplayName);
        Assert.False(await VersioningUi.CanPressAsync(approval.Window, compare.SelectWinnerCommand, compare.Proposals[0]));
        Assert.False(await VersioningUi.CanPressAsync(approval.Window, compare.CloseNoWinnerCommand));

        var winner = compare.Proposals.Single(p => p.IsWinner);
        var loser = compare.Proposals.Single(p => !p.IsWinner);

        Assert.Equal(Mila.Id, winner.Item.EditorUserId);
        Assert.False(winner.HasRejectionReason);
        Assert.Equal("Mila's survey is newer", loser.Item.RejectionReason);

        var nameRow = compare.AttributeRows.Single(r => r.FieldName == "Name");

        Assert.Equal("Main 02", nameRow.LiveValue);
        Assert.Equal(new[] { "Main 02 / Erik", "Main 02 / Mila" }, nameRow.Cells.Select(c => c.Value));

        // back to the list, where the approver decides
        await VersioningUi.PressAsync(approval.Window, compare.BackCommand, null, approval.Busy);

        Assert.Null(approval.Queue.CurrentCompare);

        await CommitAsync(approval, new[] { approval.RowFor(2) });

        Assert.Empty(host.Messages);
        Assert.Equal("Main 02 / Mila", (await LivePipeAsync(host, 2))!.Name);

        // a competition still in the review queue is not the approver's to read
        await SubmitRenameAsync(host, Erik, 3, "Main 03 / Erik");

        var open = (await CompetitionsAsync(host)).Single(c => c.State == CompetitionState.Open);

        var refused = await VersioningWebApi.GetApprovalCompareAsync(host.Api.BaseUrl, open.Id, httpClient: host.Http(Anton));

        Assert.False(refused.IsSuccess);
        Assert.Equal(Error("CompetitionNotResolved"), refused.Error?.Detail);
    });
}
