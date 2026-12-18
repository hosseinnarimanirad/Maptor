using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>Many single proposals at the reviewer's desk: narrowing the list, ticking all of it, one decision for all; and the "table changed" flag.</summary>
public class Versioning_BulkReviewScenarioTest : VersioningScenarioTestBase
{
    private static async Task SubmitRenamesAsync(VersioningSampleHost host, SampleUser editor, string title, params int[] ids)
    {
        var layer = await host.OpenLayerAsync(editor, Pipes);

        foreach (var id in ids)
            layer.SetAttribute(layer.Feature(id), "Name", $"Main {id:00} / {editor.Name}");

        await layer.SubmitAsync(title);
    }

    /// <summary>
    /// A whole session that should not have been sent: the reviewer narrows the list to it, ticks all and
    /// rejects with one reason. The other editors' proposals are not touched, and each editor of a
    /// rejected proposal is told the reason.
    /// </summary>
    [SqlServerFact]
    public void Reviewer_NarrowsToOneSession_TicksAll_AndRejectsWithOneReason() => Scenario(async host =>
    {
        await SubmitRenamesAsync(host, Erik, "wrong import", 3, 4, 5);
        await SubmitRenamesAsync(host, Erik, "relining", 6);
        await SubmitRenamesAsync(host, Mila, "survey", 7);

        var review = await OpenReviewAsync(host, Rosa);
        var queue = review.Queue;

        Assert.Equal(5, queue.Singles.Count);
        Assert.Equal(new[] { 3, 2, 4 }, new[] { queue.Editors.Count, queue.Layers.Count, queue.Sessions.Count });

        // by editor, then by session
        queue.SelectedEditor = queue.Editors.Single(e => e.Label == Erik.Name);

        Assert.Equal(4, queue.Singles.Count);

        queue.SelectedSession = queue.Sessions.Single(s => s.Label.StartsWith("wrong import"));

        Assert.Equal(new long?[] { 3, 4, 5 }, queue.Singles.Select(s => s.Item.TargetFeatureId).OrderBy(id => id));

        await VersioningUi.CheckAsync(review.Window, queue, nameof(queue.IsAllSelected));

        Assert.All(queue.Singles, s => Assert.True(s.IsSelected));

        // no reason, no rejection
        Assert.False(await VersioningUi.CanPressAsync(review.Window, queue.BulkRejectSelectedCommand));

        await VersioningUi.TypeAsync(review.Window, queue, nameof(queue.RejectReason), "imported from the wrong file");
        await VersioningUi.PressAsync(review.Window, queue.BulkRejectSelectedCommand, null, review.Busy);

        Assert.Empty(host.Messages);

        // the session is gone from the choices; the editor is still chosen, so his other session is shown
        Assert.Equal(Erik.Name, queue.SelectedEditor.Label);
        Assert.Equal(6, Assert.Single(queue.Singles).Item.TargetFeatureId);
        Assert.Null(queue.RejectReason);

        queue.SelectedEditor = queue.Editors[0];

        Assert.Equal(new long?[] { 6, 7 }, queue.Singles.Select(s => s.Item.TargetFeatureId).OrderBy(id => id));
        Assert.All(queue.Singles, s => Assert.False(s.IsSelected));

        var proposals = await ProposalsAsync(host);

        Assert.All(proposals.Where(p => p.TargetFeatureId <= 5), p => Assert.Equal(ProposalState.Rejected, p.State));
        Assert.All(proposals.Where(p => p.TargetFeatureId >= 6), p => Assert.Equal(ProposalState.Submitted, p.State));

        await using var db = host.Db();

        var reasons = await db.Set<DecisionRecord>().AsNoTracking()
            .Where(d => d.Action == DecisionAction.RejectProposal)
            .Select(d => d.Reason)
            .ToListAsync();

        Assert.Equal(3, reasons.Count);
        Assert.All(reasons, r => Assert.Equal("imported from the wrong file", r));

        Assert.Equal(3, (await NotificationsAsync(host, Erik)).Count(note => note.Type == NotificationType.ClosedNoWinner));
        Assert.Empty(await NotificationsAsync(host, Mila));
    });

    /// <summary>Ticking all works on what the filters show: a row that is filtered out is never part of "accept selected".</summary>
    [SqlServerFact]
    public void TickAll_TakesOnlyTheRowsShown_AndAcceptsThem() => Scenario(async host =>
    {
        await SubmitRenamesAsync(host, Erik, "relining", 3, 4);
        await SubmitRenamesAsync(host, Mila, "survey", 5);

        var review = await OpenReviewAsync(host, Rosa);
        var queue = review.Queue;

        await VersioningUi.CheckAsync(review.Window, queue, nameof(queue.IsAllSelected));

        Assert.Equal(3, queue.Singles.Count(s => s.IsSelected));

        queue.SelectedEditor = queue.Editors.Single(e => e.Label == Mila.Name);

        // narrowing drops the ticks of the rows that left the list
        Assert.True(Assert.Single(queue.Singles).IsSelected);

        await VersioningUi.PressAsync(review.Window, queue.BulkAcceptSelectedCommand, null, review.Busy);

        Assert.Empty(host.Messages);

        var states = (await ProposalsAsync(host)).ToDictionary(p => p.TargetFeatureId!.Value, p => p.State);

        Assert.Equal(ProposalState.SelectedForApproval, states[5]);
        Assert.Equal(ProposalState.Submitted, states[3]);
        Assert.Equal(ProposalState.Submitted, states[4]);
    });

    /// <summary>
    /// The layer's table is changed while a proposal waits: reviewer and approver both see the flag on
    /// that row. A proposal submitted after the change carries none.
    /// </summary>
    [SqlServerFact]
    public void TableChangedAfterSubmit_IsFlaggedAtBothDesks() => Scenario(async host =>
    {
        await AdminSqlAsync(host, "UPDATE [versioning].[VersionedLayer] SET [SchemaSignature] = 'before'");

        await SubmitRenameAsync(host, Erik, 3, "Main 03 / Erik");

        var review = await OpenReviewAsync(host, Rosa);

        Assert.False(Assert.Single(review.Queue.Singles).Item.IsSchemaChanged);

        // what the API does at start-up after a column was added
        await AdminSqlAsync(host, "UPDATE [versioning].[VersionedLayer] SET [SchemaSignature] = 'after'");

        await SubmitRenameAsync(host, Mila, 4, "Main 04 / Mila");
        await RefreshAsync(review);

        Assert.True(review.RowFor(3).Item.IsSchemaChanged);
        Assert.False(review.RowFor(4).Item.IsSchemaChanged);

        await VersioningUi.CheckAsync(review.Window, review.Queue, nameof(review.Queue.IsAllSelected));
        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        var approval = await OpenApprovalAsync(host, Anton);

        Assert.True(approval.RowFor(3).Item.IsSchemaChanged);
        Assert.False(approval.RowFor(4).Item.IsSchemaChanged);

        // a flag, not a stop
        await CommitAsync(approval, approval.Queue.Rows.ToList());

        Assert.Empty(host.Messages);
        Assert.Equal("Main 03 / Erik", (await LivePipeAsync(host, 3))!.Name);
    });
}
