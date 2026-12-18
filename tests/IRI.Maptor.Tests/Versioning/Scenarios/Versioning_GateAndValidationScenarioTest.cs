using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Samples.Versioning;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>The door (direct saves), what a session may contain, what a commit can write, and the smaller windows.</summary>
public class Versioning_GateAndValidationScenarioTest : VersioningScenarioTestBase
{
    private readonly ITestOutputHelper _output;

    public Versioning_GateAndValidationScenarioTest(ITestOutputHelper output)
    {
        _output = output;
    }

    [SqlServerFact]
    public void DirectSave_IsRefusedOnAVersionedLayer_AndAllowedOnAnOrdinaryOne() => Scenario(async host =>
    {
        // an old client that still saves the pipe layer the direct way
        var pipes = await host.OpenLayerAsync(Erik, Pipes, versionedLayerKey: null);

        pipes.SetAttribute(pipes.Feature(3), "Name", "Main 03 / direct");

        await Assert.ThrowsAnyAsync<Exception>(() => pipes.Source.SaveChangesAsync());

        Assert.Equal("Main 03", (await LivePipeAsync(host, 3))!.Name);

        // the station layer is registered but not under versioning: it opens as a plain layer and saves at once
        var stations = await host.OpenLayerAsync(Erik, Stations);

        Assert.False(stations.IsVersioned);

        stations.SetAttribute(stations.Features.First(), "Status", "Maintenance");

        await stations.Source.SaveChangesAsync();

        await using var db = host.Db();

        Assert.Equal(1, await db.PumpStations.CountAsync(s => s.Status == "Maintenance"));
        Assert.Equal(0, await db.Set<Proposal>().CountAsync());
    });

    /// <summary>
    /// The door remembers its list of versioned layers for 60 seconds (it is asked on every save). A layer
    /// switched on in the database by hand is therefore still open to direct saves until the door reads the
    /// list again: after the 60 seconds, after a restart, or when the code that switched it tells the door.
    /// This is the documented behaviour (the package README, "Switching versioning on or off for a layer").
    /// </summary>
    [SqlServerFact]
    public void SwitchingVersioningOn_AppliesWhenTheDoorReadsItsListAgain() => Scenario(async host =>
    {
        var stations = await host.OpenLayerAsync(Erik, Stations);
        var station = stations.Features.First();

        stations.SetAttribute(station, "Status", "First");

        await stations.Source.SaveChangesAsync();

        // an administrator switches versioning on for stations (the registry row only, as the application does)
        await using (var db = host.Db())
            await db.Set<VersionedLayer>().Where(l => l.EntityName == Stations).ExecuteUpdateAsync(s => s.SetProperty(l => l.IsVersioningEnabled, true));

        stations.SetAttribute(station, "Status", "Second");

        await stations.Source.SaveChangesAsync();

        await using (var db = host.Db())
            Assert.Equal(1, await db.PumpStations.CountAsync(s => s.Status == "Second"));

        // once the door looks again, it is shut
        VersionedLayerGate.InvalidateCache();

        stations.SetAttribute(station, "Status", "Third");

        await Assert.ThrowsAnyAsync<Exception>(() => stations.Source.SaveChangesAsync());
    });

    /// <summary>
    /// When the door cannot read which layers are under versioning, it must not let the write through:
    /// with no list read yet the error goes to the caller; a database that has no versioning tables at
    /// all is the one case that means "nothing is under versioning".
    /// </summary>
    [SqlServerFact]
    public void Door_StaysShut_WhenTheRegistryCannotBeRead() => Scenario(async host =>
    {
        // a server that does not answer
        var unreachable = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(host.ConnectionString)
        {
            DataSource = "tcp:127.0.0.1,1",
            ConnectTimeout = 2,
        }.ConnectionString;

        VersionedLayerGate.InvalidateCache();

        await using (var broken = new SampleVersioningContext(unreachable))
            await Assert.ThrowsAnyAsync<Exception>(() => VersionedLayerGate.IsVersioningEnabledAsync(broken, Pipes));

        // the failure was not remembered as "nothing is under versioning"
        await using (var db = host.Db())
            Assert.True(await VersionedLayerGate.IsVersioningEnabledAsync(db, Pipes));

        // a database without the versioning tables
        VersionedLayerGate.InvalidateCache();

        await using (var bare = new SampleVersioningContext(SampleDatabase.ConnectionStringFor("tempdb")))
            Assert.False(await VersionedLayerGate.IsVersioningEnabledAsync(bare, Pipes));

        VersionedLayerGate.InvalidateCache();
    });

    [SqlServerFact]
    public void Session_ThatBreaksARule_IsRefusedWhole() => Scenario(async host =>
    {
        var rowVersion = (await LivePipeAsync(host, 2))!.RowVersion;
        var wkb = SampleDatabase.PipeLine(2, 0).AsWkb();

        ProposalSubmitDto Update(long id = 2) => new()
        {
            LayerKey = SampleDatabase.WaterPipeLayerKey,
            TargetFeatureId = id,
            ClientKey = Guid.NewGuid(),
            ChangeType = ProposalChangeType.Update,
            GeometryBytes = wkb,
            Srid = 4326,
            Attributes = EditorLayer.PipeAttributes("x").ToDictionary(p => p.Key, p => (object?)p.Value),
            BaseRowVersion = rowVersion,
        };

        async Task<string?> SubmitAsync(params ProposalSubmitDto[] proposals)
        {
            var response = await VersioningWebApi.SubmitSessionAsync(
                host.Api.BaseUrl, new SessionSubmitDto { Proposals = proposals.ToList() }, httpClient: host.Http(Erik));

            return response.IsSuccess ? null : response.Error?.Detail;
        }

        var unknownLayer = Update(); unknownLayer.LayerKey = Guid.NewGuid();
        var disabledLayer = Update(); disabledLayer.LayerKey = SampleDatabase.PumpStationLayerKey;
        var createWithTarget = Update(); createWithTarget.ChangeType = ProposalChangeType.Create;
        var updateWithoutBase = Update(); updateWithoutBase.BaseRowVersion = null;
        var updateWithoutTarget = Update(); updateWithoutTarget.TargetFeatureId = null;
        var wrongSrid = Update(); wrongSrid.Srid = 3857;
        var noGeometry = Update(); noGeometry.GeometryBytes = null;
        var noAttributes = Update(); noAttributes.Attributes = null;
        var missingFeature = Update(9999);

        var answers = new Dictionary<string, string?>
        {
            ["empty session"] = await SubmitAsync(),
            ["unknown layer"] = await SubmitAsync(unknownLayer),
            ["layer not under versioning"] = await SubmitAsync(disabledLayer),
            ["create with a target"] = await SubmitAsync(createWithTarget),
            ["update without base version"] = await SubmitAsync(updateWithoutBase),
            ["update without target"] = await SubmitAsync(updateWithoutTarget),
            ["wrong srid"] = await SubmitAsync(wrongSrid),
            ["no geometry"] = await SubmitAsync(noGeometry),
            ["no attributes"] = await SubmitAsync(noAttributes),
            ["same feature twice"] = await SubmitAsync(Update(), Update()),
            ["feature that does not exist"] = await SubmitAsync(missingFeature),
            ["one good, one bad"] = await SubmitAsync(Update(3), updateWithoutBase),
        };

        foreach (var answer in answers)
            _output.WriteLine($"{answer.Key}: {answer.Value ?? "ACCEPTED"}");

        Assert.Equal(Error("InvalidSubmission"), answers["empty session"]);
        Assert.Equal(Error("UnknownVersionedLayer"), answers["unknown layer"]);
        Assert.Equal(Error("VersioningNotEnabled"), answers["layer not under versioning"]);
        Assert.Equal(Error("InvalidProposal"), answers["create with a target"]);
        Assert.Equal(Error("InvalidProposal"), answers["update without base version"]);
        Assert.Equal(Error("InvalidProposal"), answers["update without target"]);
        Assert.Equal(Error("InvalidProposal"), answers["wrong srid"]);
        Assert.Equal(Error("InvalidProposal"), answers["no geometry"]);
        Assert.Equal(Error("InvalidProposal"), answers["no attributes"]);
        Assert.Equal(Error("InvalidSubmission"), answers["same feature twice"]);
        Assert.Equal(Error("InvalidProposal"), answers["one good, one bad"]);

        Assert.Equal(Error("InvalidProposal"), answers["feature that does not exist"]);

        Assert.Empty(await ProposalsAsync(host));
    });

    [SqlServerFact]
    public void Roles_AreCheckedOnEveryDesk() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");

        var competitionId = (await CompetitionsAsync(host)).Single().Id;

        Assert.Equal(403, (await VersioningWebApi.GetReviewQueueAsync(host.Api.BaseUrl, null, httpClient: host.Http(Erik))).StatusCode);
        Assert.Equal(403, (await VersioningWebApi.GetApprovalQueueAsync(host.Api.BaseUrl, null, httpClient: host.Http(Rosa))).StatusCode);

        // known gap (B6): the compare page belongs to the review role, so an approver cannot look at
        // what a proposal changes before committing it
        Assert.Equal(403, (await VersioningWebApi.GetCompetitionCompareAsync(host.Api.BaseUrl, competitionId, httpClient: host.Http(Anton))).StatusCode);
    });

    /// <summary>
    /// A commit writes by column name: an attribute the table does not have is left out with a warning.
    /// A value that cannot become the column's type is refused when it is submitted; one that became
    /// wrong afterwards (the table changed while the proposal waited) stops the commit.
    /// </summary>
    [SqlServerFact]
    public void Commit_DropsUnknownAttributes_AndStopsOnAValueTheColumnCannotTake() => Scenario(async host =>
    {
        async Task SubmitAsync(long id, string attribute, object value)
        {
            var live = (await LivePipeAsync(host, id))!;
            var attributes = EditorLayer.PipeAttributes(live.Name).ToDictionary(p => p.Key, p => (object?)p.Value);

            attributes[attribute] = value;

            VersioningSampleHost.Unwrap(await VersioningWebApi.SubmitSessionAsync(host.Api.BaseUrl, new SessionSubmitDto
            {
                Proposals =
                {
                    new ProposalSubmitDto
                    {
                        LayerKey = SampleDatabase.WaterPipeLayerKey, TargetFeatureId = id, ClientKey = Guid.NewGuid(),
                        ChangeType = ProposalChangeType.Update, GeometryBytes = live.SHAPE!.AsWkb(), Srid = 4326,
                        Attributes = attributes, BaseRowVersion = live.RowVersion,
                    },
                },
            }, httpClient: host.Http(Erik)));
        }

        await SubmitAsync(7, "Colour", "blue");
        await SubmitAsync(8, "DiameterMm", 250);

        // as if the column changed its type after the proposal was submitted (and the proposal is one
        // from before the changed names were recorded, so every value is written)
        await AdminSqlAsync(host, """UPDATE [versioning].[Proposal] SET [ChangedAttributeNamesJson] = NULL, [ProposedAttributesJson] = REPLACE([ProposedAttributesJson], '"DiameterMm":250', '"DiameterMm":"wide"') WHERE [TargetFeatureId] = 8""");

        var review = await OpenReviewAsync(host, Rosa);

        foreach (var row in review.Queue.Singles)
            await VersioningUi.CheckAsync(review.Window, row, nameof(row.IsSelected));

        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        Assert.Empty(host.Messages);

        var approval = await OpenApprovalAsync(host, Anton);

        await CommitAsync(approval, new[] { approval.RowFor(8) });

        Assert.Equal(Error("SchemaMismatch"), Assert.Single(host.Messages));

        host.Messages.Clear();

        await VersioningUi.CheckAsync(approval.Window, approval.RowFor(8), "IsSelected", false);

        var direct = VersioningSampleHost.Unwrap(await VersioningWebApi.CommitAsync(host.Api.BaseUrl, new CommitRequestDto
        {
            Items = { new CommitItemDto { CompetitionId = approval.RowFor(7).Item.CompetitionId, CompetitionRowVersion = approval.RowFor(7).Item.CompetitionRowVersion } },
        }, httpClient: host.Http(Anton)));

        Assert.Contains(direct.Warnings, w => w.Contains("Colour"));
    });

    [SqlServerFact]
    public void Inbox_CountsUnread_AndMarksAllRead() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 2, "Main 02 / Erik");
        await SubmitRenameAsync(host, Mila, 2, "Main 02 / Mila");
        await ReviewAndSelectAsync(host, Rosa, 2, Mila, reason: "newer");
        await ApproveAllAsync(host, Anton);

        var (window, inbox) = await OpenInboxAsync(host, Erik);

        Assert.Equal(2, inbox.Rows.Count);
        Assert.Equal(2, inbox.UnreadCount);

        await VersioningUi.PressAsync(window, inbox.MarkAllReadCommand, null, () => inbox.IsBusy);

        Assert.Empty(host.Messages);
        Assert.Equal(0, inbox.UnreadCount);
        Assert.All(await NotificationsAsync(host, Erik), n => Assert.NotNull(n.ReadAt));

        // another person's notifications are untouched
        Assert.All(await NotificationsAsync(host, Mila), n => Assert.Null(n.ReadAt));
    });

    [SqlServerFact]
    public void LargeSession_OfNewFeatures_GoesThroughAllThreeDesks() => Scenario(async host =>
    {
        const int count = 150;

        var layer = await host.OpenLayerAsync(Erik, Pipes);

        for (int i = 0; i < count; i++)
        {
            var y = 45.60 + i * 0.0005;

            layer.Draw(SampleDatabase.Line(5.10, y, 5.11, y), EditorLayer.PipeAttributes($"Bulk {i:000}"));
        }

        var watch = Stopwatch.StartNew();

        Assert.Equal(count, (await layer.SubmitAsync("bulk")).Proposals.Count);

        var submit = watch.Elapsed;

        var review = await OpenReviewAsync(host, Rosa);

        Assert.Equal(count, review.Queue.Singles.Count);

        foreach (var row in review.Queue.Singles)
            row.IsSelected = true;

        watch.Restart();

        await VersioningUi.PressAsync(review.Window, review.Queue.BulkAcceptSelectedCommand, null, review.Busy);

        var accept = watch.Elapsed;

        review.Window.Close();

        var approval = await OpenApprovalAsync(host, Anton);

        foreach (var row in approval.Queue.Rows)
            row.IsSelected = true;

        watch.Restart();

        await VersioningUi.PressAsync(approval.Window, approval.Queue.CommitSelectedCommand, null, approval.Busy);

        var commit = watch.Elapsed;

        _output.WriteLine($"{count} creates: submit {submit.TotalSeconds:0.0} s, accept {accept.TotalSeconds:0.0} s, commit {commit.TotalSeconds:0.0} s");

        Assert.Empty(host.Messages);

        await using var db = host.Db();

        Assert.Equal(SampleDatabase.SeededPipeCount + count, await db.WaterPipes.CountAsync());
        Assert.Equal(1, await db.Set<VersionNotification>().CountAsync(n => n.Type == NotificationType.Committed));
    });
}
