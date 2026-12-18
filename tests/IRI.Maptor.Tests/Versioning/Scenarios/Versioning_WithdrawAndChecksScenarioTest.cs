using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>
/// An editor takes work back before it is reviewed, and the two places a bad value is stopped: at
/// submit (what the table's definition tells) and at commit (what only the database knows).
/// </summary>
public class Versioning_WithdrawAndChecksScenarioTest : VersioningScenarioTestBase
{
    private static async Task<(System.Windows.Window Window, IRI.Maptor.Presentation.Wpf.ViewModels.Versioning.MySessionsViewModel Mine)> OpenAllEditsAsync(
        VersioningSampleHost host, SampleUser editor)
    {
        var (window, mine) = await OpenMySessionsAsync(host, editor);

        mine.SelectedTabIndex = 1;

        await VersioningUi.SettleAsync(() => mine.IsBusy);

        return (window, mine);
    }

    /// <summary>
    /// A change that still waits for the reviewer can be taken back from "my sessions". Alone in its
    /// competition, the competition goes with it and leaves the review queue; with a competitor, the
    /// other editor's proposal stays to be reviewed.
    /// </summary>
    [SqlServerFact]
    public void Editor_WithdrawsAChange_BeforeTheReviewerDecides() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Erik, 3, "Main 03 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        var (window, mine) = await OpenAllEditsAsync(host, Erik);

        Func<bool>[] busy = { () => mine.Actions.IsBusy, () => mine.IsBusy };

        var RowFor = (long featureId) => mine.Edits.Edits.Single(e => e.Item.TargetFeatureId == featureId);

        // asked first; "no" changes nothing
        host.AnswerYes = false;

        await VersioningUi.PressAsync(window, mine.Actions.WithdrawCommand, RowFor(3), busy);

        Assert.Single(host.Questions);
        Assert.All(await ProposalsAsync(host), p => Assert.Equal(ProposalState.Submitted, p.State));

        host.AnswerYes = true;

        await VersioningUi.PressAsync(window, mine.Actions.WithdrawCommand, RowFor(3), busy);

        Assert.Empty(host.Messages);
        Assert.Equal(EditorFacingStatus.Withdrawn, RowFor(3).Item.Status);
        Assert.False(mine.Actions.WithdrawCommand.CanExecute(RowFor(3)));

        var alone = (await ProposalsAsync(host)).Single(p => p.TargetFeatureId == 3);

        Assert.Equal((ProposalState.Withdrawn, WithdrawCause.User), (alone.State, alone.WithdrawCause));
        Assert.NotNull(alone.FinalizedAt);
        Assert.Equal(CompetitionState.Dissolved, alone.Competition!.State);

        // in competition with Mila: his goes, hers stays
        Assert.Equal(EditorFacingStatus.InCompetition, RowFor(2).Item.Status);

        await VersioningUi.PressAsync(window, mine.Actions.WithdrawCommand, RowFor(2), busy);

        Assert.Empty(host.Messages);

        var onTwo = (await ProposalsAsync(host)).Where(p => p.TargetFeatureId == 2).ToDictionary(p => p.EditorUserId);

        Assert.Equal(ProposalState.Withdrawn, onTwo[Erik.Id].State);
        Assert.Equal(ProposalState.Submitted, onTwo[Mila.Id].State);
        Assert.Equal(CompetitionState.Open, onTwo[Mila.Id].Competition!.State);

        var review = await OpenReviewAsync(host, Rosa);

        Assert.Empty(review.Queue.Competitions);
        Assert.Equal(Mila.Name, Assert.Single(Assert.Single(review.Queue.Singles).Item.AuthorDisplayNames));

        // a session with nothing left in play is a withdrawn session
        await using var db = host.Db();

        Assert.All(
            await db.Set<VersionSession>().AsNoTracking().Where(s => s.EditorUserId == Erik.Id).ToListAsync(),
            s => Assert.Equal(SessionState.Withdrawn, s.State));
    });

    /// <summary>
    /// Once the reviewer has decided, neither the chosen nor the passed-over editor can withdraw, and
    /// both get the same answer: the refusal does not tell who was chosen.
    /// </summary>
    [SqlServerFact]
    public void Withdraw_IsRefusedTheSameWay_ForWinnerAndLoser_OnceDecided() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");
        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "Mila's survey is newer");

        var (_, mine) = await OpenAllEditsAsync(host, Erik);

        var row = Assert.Single(mine.Edits.Edits);

        Assert.Equal(EditorFacingStatus.UnderReview, row.Item.Status);
        Assert.False(mine.Actions.WithdrawCommand.CanExecute(row));

        var ids = (await ProposalsAsync(host)).ToDictionary(p => p.EditorUserId, p => p.Id);

        foreach (var editor in new[] { Erik, Mila })
        {
            var answer = await VersioningWebApi.WithdrawProposalAsync(host.Api.BaseUrl, ids[editor.Id], httpClient: host.Http(editor));

            Assert.Equal(Error("CannotWithdraw"), answer.Error?.Detail);
        }

        // nobody withdraws somebody else's
        var foreign = await VersioningWebApi.WithdrawProposalAsync(host.Api.BaseUrl, ids[Erik.Id], httpClient: host.Http(Jonas));

        Assert.Equal(Error("UnknownProposal"), foreign.Error?.Detail);

        var states = (await ProposalsAsync(host)).ToDictionary(p => p.EditorUserId, p => p.State);

        Assert.Equal(ProposalState.ProvisionallyRejected, states[Erik.Id]);
        Assert.Equal(ProposalState.SelectedForApproval, states[Mila.Id]);
    });

    /// <summary>A whole session is taken back in one step, or not at all when one of its changes is already decided.</summary>
    [SqlServerFact]
    public void Editor_WithdrawsAWholeSession_UnlessPartOfItIsDecided() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        foreach (var id in new[] { 3, 4, 5 })
            layer.SetAttribute(layer.Feature(id), "Name", $"Main {id:00} (relined)");

        await layer.SubmitAsync("three renames");

        layer = await host.OpenLayerAsync(Erik, Pipes);

        foreach (var id in new[] { 6, 7 })
            layer.SetAttribute(layer.Feature(id), "Name", $"Main {id:00} (relined)");

        await layer.SubmitAsync("two renames");

        await ReviewAndSelectAsync(host, Rosa, 6, Erik);

        var (window, mine) = await OpenMySessionsAsync(host, Erik);

        var Session = (string title) => mine.Sessions.Single(s => s.Item.Title == title);

        await VersioningUi.PressAsync(window, mine.WithdrawSessionCommand, Session("two renames"), () => mine.IsBusy);

        Assert.Equal(Error("CannotWithdraw"), Assert.Single(host.Messages));
        Assert.DoesNotContain(await ProposalsAsync(host), p => p.State == ProposalState.Withdrawn);

        host.Messages.Clear();

        await VersioningUi.PressAsync(window, mine.WithdrawSessionCommand, Session("three renames"), () => mine.IsBusy);

        Assert.Empty(host.Messages);
        Assert.Equal(2, host.Questions.Count);
        Assert.Equal((3, 0), (Session("three renames").Item.WithdrawnCount, Session("three renames").Item.WaitingCount));
        Assert.False(mine.WithdrawSessionCommand.CanExecute(Session("three renames")));

        var withdrawn = (await ProposalsAsync(host)).Where(p => p.State == ProposalState.Withdrawn).ToList();

        Assert.Equal(new long?[] { 3, 4, 5 }, withdrawn.Select(p => p.TargetFeatureId).OrderBy(id => id));
        Assert.All(withdrawn, p => Assert.Equal(WithdrawCause.SessionWithdrawn, p.WithdrawCause));

        // what is left for the reviewer: pipe 7 of the other session
        var review = await OpenReviewAsync(host, Rosa);

        Assert.Equal(7, Assert.Single(review.AllRows).Item.TargetFeatureId);
    });

    /// <summary>
    /// A value the table cannot take is refused when it is submitted, with the name of the field, so the
    /// editor corrects it; before, it stopped the approver's commit. A name the table does not have is
    /// still accepted (it is left out at commit).
    /// </summary>
    [SqlServerFact]
    public void Submit_RefusesAValueTheTableCannotTake_AndNamesTheField() => Scenario(async host =>
    {
        var live = (await LivePipeAsync(host, 2))!;

        async Task<(string? Error, string? Field)> SubmitAsync(string attribute, object? value)
        {
            var attributes = EditorLayer.PipeAttributes(live.Name).ToDictionary(p => p.Key, p => (object?)p.Value);

            attributes[attribute] = value;

            var response = await VersioningWebApi.SubmitSessionAsync(host.Api.BaseUrl, new SessionSubmitDto
            {
                Proposals =
                {
                    new ProposalSubmitDto
                    {
                        LayerKey = SampleDatabase.WaterPipeLayerKey, TargetFeatureId = 2, ClientKey = Guid.NewGuid(),
                        ChangeType = ProposalChangeType.Update, GeometryBytes = live.SHAPE!.AsWkb(), Srid = 4326,
                        Attributes = attributes, BaseRowVersion = live.RowVersion,
                    },
                },
            }, httpClient: host.Http(Erik));

            return response.IsSuccess ? (null, null) : (response.Error?.Detail, response.Error?.Parameters?.FirstOrDefault()?.ToString());
        }

        var refused = Error("InvalidAttributeValue");

        Assert.Equal((refused, "DiameterMm"), await SubmitAsync("DiameterMm", "wide"));
        Assert.Equal((refused, "DiameterMm"), await SubmitAsync("DiameterMm", null));
        Assert.Equal((refused, "Name"), await SubmitAsync("Name", new string('x', 101)));
        Assert.Equal((refused, "Name"), await SubmitAsync("Name", null));
        Assert.Equal((refused, "InstalledAt"), await SubmitAsync("InstalledAt", "last spring"));

        Assert.Empty(await ProposalsAsync(host));

        // an empty optional value, a number written as text, and a name the table does not have
        Assert.Equal((null, null), await SubmitAsync("Material", null));
        Assert.Equal((null, null), await SubmitAsync("DiameterMm", "250"));
        Assert.Equal((null, null), await SubmitAsync("Colour", "blue"));
    });

    /// <summary>
    /// What only the database knows (here a unique index) is found at commit. The approver is told it
    /// was a refused change, nothing of the batch is written, and the rest can be committed without it.
    /// </summary>
    [SqlServerFact]
    public void Commit_RefusedByTheDatabase_SaysSo_AndWritesNothing() => Scenario(async host =>
    {
        await AdminSqlAsync(host, "CREATE UNIQUE INDEX [UX_WaterPipe_Name] ON [net].[WaterPipe]([Name])");

        await SubmitRenameAsync(host, Erik, 2, "Main 03");
        await SubmitRenameAsync(host, Mila, 5, "Main 05 (relined)");

        await ReviewAndSelectAsync(host, Rosa, 2, Erik);
        await ReviewAndSelectAsync(host, Rosa, 5, Mila);

        var approval = await OpenApprovalAsync(host, Anton);

        await CommitAsync(approval, approval.Queue.Rows.ToList());

        Assert.Equal(Error("LiveWriteRefused"), Assert.Single(host.Messages));
        Assert.Equal("Main 05", (await LivePipeAsync(host, 5))!.Name);
        Assert.All(await CompetitionsAsync(host), c => Assert.Equal(CompetitionState.Resolved, c.State));

        host.Messages.Clear();

        await VersioningUi.CheckAsync(approval.Window, approval.RowFor(2), "IsSelected", false);
        await VersioningUi.PressAsync(approval.Window, approval.Queue.CommitSelectedCommand, null, approval.Busy);

        Assert.Empty(host.Messages);
        Assert.Equal("Main 05 (relined)", (await LivePipeAsync(host, 5))!.Name);
        Assert.Equal("Main 02", (await LivePipeAsync(host, 2))!.Name);
    });
}
