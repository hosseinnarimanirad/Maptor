using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Samples.Versioning;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>What is read back about the work: the editor's own sessions, what an update changed, and the report.</summary>
public class Versioning_HistoryAndReportScenarioTest : VersioningScenarioTestBase
{
    /// <summary>
    /// "My sessions" lists the editor's jobs. Who decided a proposal and why is shown only once the
    /// outcome is final: before the approver commits, the loser still reads "under review".
    /// </summary>
    [SqlServerFact]
    public void Editor_SeesTheirSessions_AndTheDecisionOnlyOnceItIsFinal() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");
        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "Mila's survey is newer");

        var (window, eriks) = await OpenMySessionsAsync(host, Erik);

        var session = Assert.Single(eriks.Sessions);

        Assert.Equal(1, session.Item.ProposalCount);
        Assert.Equal(1, session.Item.WaitingCount);
        Assert.Equal(0, session.Item.RejectedCount);
        Assert.Empty(eriks.Proposals);

        eriks.SelectedSession = session;
        await VersioningUi.SettleAsync(() => eriks.IsBusy);

        var waiting = Assert.Single(eriks.Proposals);

        Assert.Equal(EditorFacingStatus.UnderReview, waiting.Item.Status);
        Assert.Null(waiting.Item.Reason);
        Assert.Null(waiting.Item.ReviewerDisplayName);

        await ApproveAllAsync(host, Anton);

        // refresh keeps the chosen session and reloads its proposals
        await VersioningUi.PressAsync(window, eriks.RefreshCommand, null, () => eriks.IsBusy);

        session = Assert.Single(eriks.Sessions);

        Assert.Same(session, eriks.SelectedSession);
        Assert.Equal(0, session.Item.WaitingCount);
        Assert.Equal(1, session.Item.RejectedCount);

        var rejected = Assert.Single(eriks.Proposals);

        Assert.Equal(EditorFacingStatus.Rejected, rejected.Item.Status);
        Assert.Equal("Mila's survey is newer", rejected.Item.Reason);
        Assert.Equal(Rosa.Name, rejected.Item.ReviewerDisplayName);
        Assert.Equal(Anton.Name, rejected.Item.ApproverDisplayName);
        Assert.NotNull(rejected.Item.FinalizedAt);

        var (_, milas) = await OpenMySessionsAsync(host, Mila);

        milas.SelectedSession = Assert.Single(milas.Sessions);
        await VersioningUi.SettleAsync(() => milas.IsBusy);

        var committed = Assert.Single(milas.Proposals);

        Assert.Equal(EditorFacingStatus.Committed, committed.Item.Status);
        Assert.Null(committed.Item.Reason);
        Assert.Equal(Rosa.Name, committed.Item.ReviewerDisplayName);
        Assert.Equal(Anton.Name, committed.Item.ApproverDisplayName);

        // somebody else's session answers nothing
        var foreign = VersioningSampleHost.Unwrap(await VersioningWebApi.GetMySessionProposalsAsync(
            host.Api.BaseUrl, session.Item.SessionId, httpClient: host.Http(Mila)));

        Assert.Empty(foreign);
        Assert.Empty(host.Messages);
    });

    /// <summary>
    /// "All edits" finds an edit without its session: by status and by feature id. A row opens the edit
    /// next to the live feature (that one proposal only), shows it on the map, and opens the feature's
    /// history, which a new feature has only once it is committed.
    /// </summary>
    [SqlServerFact]
    public void Editor_FindsTheirEdits_AndOpensOne() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Erik, 3, "Main 03 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");

        var layer = await host.OpenLayerAsync(Erik, Pipes);
        layer.Draw(SampleDatabase.Line(4.95, 45.75, 4.955, 45.755), EditorLayer.PipeAttributes("New main"));
        await layer.SubmitAsync("new main");

        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "Mila's survey is newer");
        await ReviewAndSelectAsync(host, Rosa, 3, Erik);
        await ApproveAllAsync(host, Anton);

        var (window, mine) = await OpenMySessionsAsync(host, Erik);
        var edits = mine.Edits;

        async Task ChooseAsync(MyEditOutcome? outcome)
        {
            edits.SelectedOutcome = edits.Outcomes.Single(o => o.Outcome == outcome);
            await VersioningUi.SettleAsync(() => mine.IsBusy);
        }

        async Task TypeFeatureAsync(string? text)
        {
            edits.FeatureIdText = text;
            await VersioningUi.PressAsync(window, mine.RefreshCommand, null, () => mine.IsBusy);
        }

        mine.SelectedTabIndex = 1;
        await VersioningUi.SettleAsync(() => mine.IsBusy);

        // everything of the period, newest first; the layer filter is filled
        Assert.Equal(3, edits.Edits.Count);
        Assert.Equal(ProposalChangeType.Create, edits.Edits[0].Item.ChangeType);
        Assert.True(edits.Layers.Count > 1);

        // by status
        await ChooseAsync(MyEditOutcome.Waiting);

        var waiting = Assert.Single(edits.Edits);

        Assert.Equal(ProposalChangeType.Create, waiting.Item.ChangeType);
        Assert.Null(waiting.Item.TargetFeatureId);
        Assert.Equal("new main", waiting.Item.SessionTitle);
        Assert.False(mine.Actions.ShowHistoryCommand.CanExecute(waiting));

        await VersioningUi.PressAsync(window, mine.Actions.ShowOnMapCommand, waiting, () => mine.Actions.IsBusy);

        Assert.Equal((false, true), Assert.Single(host.MapComparisons));

        // by feature id
        await ChooseAsync(null);
        await TypeFeatureAsync("3");

        var committed = Assert.Single(edits.Edits);

        Assert.Equal(EditorFacingStatus.Committed, committed.Item.Status);
        Assert.True(mine.Actions.ShowHistoryCommand.CanExecute(committed));

        mine.Actions.ShowHistoryCommand.Execute(committed);

        Assert.Equal((committed.Item.LayerKey, 3L), Assert.Single(host.OpenedHistories));

        await TypeFeatureAsync("not an id");

        Assert.True(edits.IsEmpty);

        await TypeFeatureAsync(null);

        // the rejected edit next to the live feature: Erik's proposal alone, with the reason
        await ChooseAsync(MyEditOutcome.Rejected);

        var rejected = Assert.Single(edits.Edits);

        Assert.Equal(2, rejected.Item.TargetFeatureId);
        Assert.Equal("Mila's survey is newer", rejected.Item.Reason);

        await VersioningUi.PressAsync(window, mine.Actions.OpenCompareCommand, rejected, () => mine.Actions.IsBusy);

        var compare = mine.Actions.CurrentCompare;

        Assert.NotNull(compare);
        Assert.True(compare!.IsReadOnly);
        Assert.False(mine.Actions.IsListVisible);

        var shown = Assert.Single(compare.Proposals);

        Assert.Equal(Erik.Id, shown.Item.EditorUserId);
        Assert.Equal("Mila's survey is newer", shown.Item.RejectionReason);
        Assert.False(shown.IsWinner);
        Assert.Equal(Rosa.Name, compare.ReviewerDisplayName);
        Assert.Contains(compare.AttributeRows, r => r.FieldName == "Name" && r.LiveValue == "Main 02 / Mila");

        compare.BackCommand.Execute(null);

        Assert.Null(mine.Actions.CurrentCompare);
        Assert.Empty(host.Messages);

        // somebody else's proposal is not answered, and their list does not hold it
        var foreign = await VersioningWebApi.GetMyEditCompareAsync(host.Api.BaseUrl, rejected.Item.ProposalId, httpClient: host.Http(Mila));

        Assert.False(foreign.IsSuccess);

        var milas = VersioningSampleHost.Unwrap(await VersioningWebApi.GetMyEditsAsync(host.Api.BaseUrl, new MyEditsFilterDto(), httpClient: host.Http(Mila)));

        Assert.NotEqual(rejected.Item.ProposalId, Assert.Single(milas).ProposalId);
    });

    /// <summary>
    /// At submit the server notes what an update changes against the live feature. A geometry the
    /// editor did not touch went through the map's projection and back and still counts as unchanged.
    /// </summary>
    [SqlServerFact]
    public void Submit_RecordsWhatAnUpdateChanges() => Scenario(async host =>
    {
        var layer = await host.OpenLayerAsync(Erik, Pipes);

        layer.SetAttribute(layer.Feature(3), "Name", "Main 03 (relined)");
        layer.Reshape(layer.Feature(4), SampleDatabase.PipeLine(4, shiftDegrees: 0.0005));
        layer.SetAttribute(layer.Feature(2), "Name", "Main 02 (moved)");
        layer.Reshape(layer.Feature(2), SampleDatabase.PipeLine(2, shiftDegrees: 0.0005));
        layer.Draw(SampleDatabase.Line(4.95, 45.75, 4.955, 45.755), EditorLayer.PipeAttributes("New main"));
        layer.Delete(layer.Feature(5));

        await layer.SubmitAsync("spring works");

        var proposals = await ProposalsAsync(host);

        (bool?, int?) Changes(ProposalChangeType type, long? featureId)
        {
            var proposal = proposals.Single(p => p.ChangeType == type && (featureId is null || p.TargetFeatureId == featureId));

            return (proposal.GeometryChanged, proposal.ChangedAttributeCount);
        }

        Assert.Equal((false, 1), Changes(ProposalChangeType.Update, 3));
        Assert.Equal((true, 0), Changes(ProposalChangeType.Update, 4));
        Assert.Equal((true, 1), Changes(ProposalChangeType.Update, 2));
        Assert.Equal((null, null), Changes(ProposalChangeType.Create, null));
        Assert.Equal((null, null), Changes(ProposalChangeType.Delete, 5));

        var total = VersioningSampleHost.Unwrap(await VersioningWebApi.GetReportAsync(
            host.Api.BaseUrl, new VersioningReportFilterDto(), httpClient: host.Http(Erik))).Total;

        Assert.Equal((1, 1, 1), (total.AttributeOnly, total.GeometryOnly, total.AttributeAndGeometry));
        Assert.Equal((1, 3, 1), (total.Creates, total.Updates, total.Deletes));
        Assert.Equal(5, total.Features);
        Assert.Equal(1, total.Sessions);
    });

    /// <summary>
    /// The report counts by editor and by layer. An approver sees everyone, a reviewer the editors whose
    /// proposals she has decided, an editor only their own, whatever filter is asked for.
    /// </summary>
    [SqlServerFact]
    public void Report_CountsByEditorAndLayer_WithinWhatTheCallerMaySee() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");
        await SubmitRenameAsync(host, Mila, 5, "Main 05 / Mila");
        await SubmitRenameAsync(host, Jonas, 3, "Main 03 / Jonas");

        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "Mila's survey is newer");
        await ReviewAndSelectAsync(host, Rosa, 5, Mila);
        await ApproveAllAsync(host, Anton);

        // the approver: everyone, Jonas's waiting proposal included
        var path = Path.Combine(Path.GetTempPath(), $"maptor-report-{Guid.NewGuid():N}.xlsx");

        var (window, all) = await OpenReportAsync(host, Anton, path);

        Assert.Equal(new[] { Erik.Name, Jonas.Name, Mila.Name }, all.ByEditor.Select(r => r.Name));

        var mila = all.ByEditor.Single(r => r.EditorUserId == Mila.Id);

        Assert.Equal((2, 2, 2), (mila.Sessions, mila.Proposals, mila.Features));
        Assert.Equal((2, 2), (mila.Updates, mila.AttributeOnly));
        Assert.Equal((2, 0, 0), (mila.Committed, mila.Rejected, mila.Waiting));
        Assert.NotNull(mila.AverageWaitHours);

        Assert.Equal(1, all.ByEditor.Single(r => r.EditorUserId == Erik.Id).Rejected);

        var jonas = all.ByEditor.Single(r => r.EditorUserId == Jonas.Id);

        Assert.Equal(1, jonas.Waiting);
        Assert.Null(jonas.AverageWaitHours);

        var pipes = Assert.Single(all.ByLayer);

        Assert.Equal((4, 3), (pipes.Proposals, pipes.Features));
        Assert.Equal(15, all.Totals.Count);

        // filter by one editor; the list of editors stays whole
        all.SelectedEditor = all.Editors.Single(e => e.EditorUserId == Erik.Id);
        await VersioningUi.SettleAsync(() => all.IsBusy);

        Assert.Equal(Erik.Name, Assert.Single(all.ByEditor).Name);
        Assert.Equal(4, all.Editors.Count);
        Assert.Equal(Erik.Id, all.SelectedEditor.EditorUserId);

        await VersioningUi.PressAsync(window, all.ExportCommand, null, () => all.IsBusy);

        Assert.Empty(host.Messages);
        Assert.True(File.Exists(path));
        File.Delete(path);

        // the reviewer who decided: the editors she reviewed, not Jonas
        var (_, rosas) = await OpenReportAsync(host, Rosa);

        Assert.Equal(new[] { Erik.Name, Mila.Name }, rosas.ByEditor.Select(r => r.Name));
        Assert.False(rosas.CanExport);

        // a reviewer who has decided nothing yet
        var (_, claras) = await OpenReportAsync(host, Clara);

        Assert.True(claras.IsEmpty);

        // an editor: their own only, also when asking for somebody else
        var own = VersioningSampleHost.Unwrap(await VersioningWebApi.GetReportAsync(
            host.Api.BaseUrl, new VersioningReportFilterDto { EditorUserId = Mila.Id }, httpClient: host.Http(Erik)));

        Assert.Empty(own.ByEditor);
        Assert.Equal(Erik.Id, Assert.Single(own.Editors).UserId);
    });
}
