using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>New features have no id to collide on: the reviewer decides which drawings are the same thing.</summary>
public class Versioning_CreateGroupingScenarioTest : VersioningScenarioTestBase
{
    private static async Task DrawSamePipeAsync(VersioningSampleHost host, SampleUser editor, string name)
    {
        var layer = await host.OpenLayerAsync(editor, Pipes);

        layer.Draw(SampleDatabase.Line(4.95, 45.75, 4.955, 45.755), EditorLayer.PipeAttributes(name));

        await layer.SubmitAsync(name);
    }

    [SqlServerFact]
    public void TwoDrawingsOfOnePipe_Grouped_GiveOneFeature() => Scenario(async host =>
    {
        await DrawSamePipeAsync(host, Erik, "New main / Erik");
        await DrawSamePipeAsync(host, Mila, "New main / Mila");

        var review = await OpenReviewAsync(host, Rosa);

        Assert.Equal(2, review.Queue.Singles.Count);
        Assert.Empty(review.Queue.Competitions);

        // the second drawing overlaps the first; the hint is shown on one of the two rows only
        Assert.Equal(new[] { 0, 1 }, review.Queue.Singles.Select(r => r.Item.UndismissedSuggestionCount).OrderBy(c => c));

        foreach (var row in review.Queue.Singles)
            await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));

        await VersioningUi.PressAsync(review.Window, review.Queue.GroupSelectedCommand, null, review.Busy);

        Assert.Empty(host.Messages);
        Assert.Empty(review.Queue.Singles);

        var grouped = Assert.Single(review.Queue.Competitions);

        Assert.Equal(CompetitionKind.ManualGroup, grouped.Item.Kind);
        Assert.Equal(2, grouped.Item.ProposalCount);

        var compare = await OpenCompareAsync(review, grouped);

        await SelectWinnerAsync(review, compare, Mila, reason: "Same pipe; Mila's has the right material");
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);

        await using var db = host.Db();

        Assert.Equal(SampleDatabase.SeededPipeCount + 1, await db.WaterPipes.CountAsync());
        Assert.Equal(1, await db.WaterPipes.CountAsync(p => p.Name == "New main / Mila"));

        var states = (await ProposalsAsync(host)).ToDictionary(p => p.EditorUserId, p => p.State);

        Assert.Equal(ProposalState.Committed, states[Mila.Id]);
        Assert.Equal(ProposalState.Rejected, states[Erik.Id]);
    });

    /// <summary>Nothing forces the grouping: accepted one by one, the same pipe goes live twice.</summary>
    [SqlServerFact]
    public void TwoDrawingsOfOnePipe_NotGrouped_BothGoLive() => Scenario(async host =>
    {
        await DrawSamePipeAsync(host, Erik, "New main / Erik");
        await DrawSamePipeAsync(host, Mila, "New main / Mila");

        var review = await OpenReviewAsync(host, Rosa);

        foreach (var row in review.Queue.Singles)
            await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));

        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);
        await ApproveAllAsync(host, Anton);

        Assert.Empty(host.Messages);

        await using var db = host.Db();

        Assert.Equal(SampleDatabase.SeededPipeCount + 2, await db.WaterPipes.CountAsync());

        // the hint is still there after both are live
        Assert.Equal(1, await db.Set<OverlapSuggestion>().CountAsync());
    });

    [SqlServerFact]
    public void DrawingOverALivePipe_TellsTheEditorWhichOnes() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        // crosses seeded pipe 1 at its middle
        var pipe = SampleDatabase.PipeLine(1, 0);
        var (a, b) = (pipe.Points[0], pipe.Points[^1]);
        var (mx, my) = ((a.X + b.X) / 2, (a.Y + b.Y) / 2);

        layer.Draw(SampleDatabase.Line(mx - 0.001, my + 0.001, mx + 0.001, my - 0.001), EditorLayer.PipeAttributes("Crossing"));

        var submitted = (await layer.SubmitAsync("crossing")).Proposals.Single();

        Assert.Contains(1L, submitted.OverlappingLiveFeatureIds);
    });

    /// <summary>
    /// Through the API a proposal can be taken out of a group of two into an older competition.
    /// The group it leaves keeps its other proposal and stays in the reviewer's queue.
    /// (The window cannot do this: it groups single new features only.)
    /// </summary>
    [SqlServerFact]
    public void Regrouping_LeavesTheOtherProposalInItsOpenCompetition() => Scenario(async host =>
    {
        await DrawSamePipeAsync(host, Jonas, "New main / Jonas");
        await DrawSamePipeAsync(host, Erik, "New main / Erik");
        await DrawSamePipeAsync(host, Mila, "New main / Mila");

        var ids = (await ProposalsAsync(host)).ToDictionary(p => p.EditorUserId, p => p.Id);
        var rosa = host.Http(Rosa);

        // first Erik + Mila, then Mila + Jonas (whose competition is the oldest, so it is the one that is kept)
        VersioningSampleHost.Unwrap(await VersioningWebApi.GroupProposalsAsync(
            host.Api.BaseUrl, new GroupProposalsRequestDto { ProposalIds = new List<long> { ids[Erik.Id], ids[Mila.Id] } }, httpClient: rosa));

        VersioningSampleHost.Unwrap(await VersioningWebApi.GroupProposalsAsync(
            host.Api.BaseUrl, new GroupProposalsRequestDto { ProposalIds = new List<long> { ids[Mila.Id], ids[Jonas.Id] } }, httpClient: rosa));

        var proposals = await ProposalsAsync(host);
        var eriks = proposals.Single(p => p.EditorUserId == Erik.Id);

        Assert.Equal(ProposalState.Submitted, eriks.State);
        Assert.Equal(CompetitionState.Open, eriks.Competition!.State);

        // Mila's own first competition is empty and gone; Mila and Jonas share the oldest one
        Assert.Equal(1, (await CompetitionsAsync(host)).Count(c => c.State == CompetitionState.Dissolved));
        Assert.Equal(
            proposals.Single(p => p.EditorUserId == Jonas.Id).CompetitionId,
            proposals.Single(p => p.EditorUserId == Mila.Id).CompetitionId);

        // the reviewer sees both: Erik's drawing alone, and the group of two
        var review = await OpenReviewAsync(host, Rosa);

        Assert.Equal(Erik.Name, Assert.Single(Assert.Single(review.Queue.Singles).Item.AuthorDisplayNames));
        Assert.Equal(2, Assert.Single(review.Queue.Competitions).Item.ProposalCount);
    });

    [SqlServerFact]
    public void DismissingAHint_WorksThroughTheApi_ButNoWindowOffersIt() => Scenario(async host =>
    {
        await DrawSamePipeAsync(host, Erik, "New main / Erik");
        await DrawSamePipeAsync(host, Mila, "New main / Mila");

        long suggestionId;

        await using (var db = host.Db())
            suggestionId = (await db.Set<OverlapSuggestion>().AsNoTracking().SingleAsync()).Id;

        VersioningSampleHost.EnsureSuccess(await VersioningWebApi.DismissSuggestionAsync(host.Api.BaseUrl, suggestionId, httpClient: host.Http(Rosa)));

        var review = await OpenReviewAsync(host, Rosa);

        Assert.All(review.Queue.Singles, r => Assert.Equal(0, r.Item.UndismissedSuggestionCount));
    });
}
