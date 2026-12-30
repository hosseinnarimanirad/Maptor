using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Infrastructure.Versioning.Services;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Samples.Versioning;

using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>Switching versioning on and off for a layer, through the API, and when it is refused.</summary>
public class Versioning_LayerSwitchScenarioTest : VersioningScenarioTestBase
{
    [SqlServerFact]
    public void SwitchingOn_RefusesDirectSavesAtOnce_AndOffAllowsThemAgain() => Scenario(async host =>
    {
        // a save before the switch, so the gate holds a list that says "not versioned"
        await SaveStationAsync(host, "Maintenance");

        var on = await SwitchAsync(host, SampleDatabase.PumpStationLayerKey, true);

        Assert.True(on.IsVersioningEnabled);
        Assert.Equal(Stations, on.EntityName);
        Assert.NotNull(await EnabledAtAsync(host, Stations));
        await Assert.ThrowsAnyAsync<Exception>(() => SaveStationAsync(host, "Stopped"));

        var off = await SwitchAsync(host, SampleDatabase.PumpStationLayerKey, false);

        Assert.False(off.IsVersioningEnabled);
        await SaveStationAsync(host, "Running");
    });

    [SqlServerFact]
    public void SwitchingOff_IsRefused_WhileProposalsWaitForReviewOrApproval() => Scenario(async host =>
    {
        await SubmitRenameAsync(host, Erik, 3, "Main 03 / Erik");

        await AssertRefusedAsync(host);

        // reviewed but not committed: it still waits, now for the approver
        await ReviewAndSelectAsync(host, Rosa, 3, Erik);

        await AssertRefusedAsync(host);

        await ApproveAllAsync(host, Anton);

        Assert.False((await SwitchAsync(host, SampleDatabase.WaterPipeLayerKey, false)).IsVersioningEnabled);

        static async Task AssertRefusedAsync(VersioningSampleHost host)
        {
            var response = await VersioningWebApi.SetLayerVersioningAsync(
                host.Api.BaseUrl, SampleDatabase.WaterPipeLayerKey, false, httpClient: host.Http(Anton));

            Assert.False(response.IsSuccess);
            Assert.Equal(Error("HasWaitingProposals"), response.Error?.Detail);
            Assert.Equal("1", response.Error?.Parameters?.Single()?.ToString());
            Assert.True(await IsEnabledAsync(host, Pipes));
        }
    });

    [SqlServerFact]
    public void Switching_IsRefused_WithoutThePermission_AndForAnUnknownLayer() => Scenario(async host =>
    {
        var editor = await VersioningWebApi.SetLayerVersioningAsync(
            host.Api.BaseUrl, SampleDatabase.PumpStationLayerKey, true, httpClient: host.Http(Erik));

        Assert.False(editor.IsSuccess);
        Assert.False(await IsEnabledAsync(host, Stations));

        await using var db = host.Db();

        var unknown = await Assert.ThrowsAsync<VersioningException>(() => VersionedLayerSwitch.SetAsync(db, Guid.NewGuid(), true));

        Assert.Equal("UnknownVersionedLayer", unknown.Code);
        Assert.Equal(IRI.Maptor.Core.Common.Exceptions.ExceptionType.NotFound, unknown.ApiExceptionResultType);
    });

    private static async Task<VersionedLayerInfoDto> SwitchAsync(VersioningSampleHost host, Guid layerKey, bool isEnabled)
        => VersioningSampleHost.Unwrap(await VersioningWebApi.SetLayerVersioningAsync(
            host.Api.BaseUrl, layerKey, isEnabled, httpClient: host.Http(Anton)));

    /// <summary>An editor whose client opened the layer as a plain one saves a station directly.</summary>
    private static async Task SaveStationAsync(VersioningSampleHost host, string status)
    {
        var stations = await host.OpenLayerAsync(Erik, Stations, versionedLayerKey: null);

        stations.SetAttribute(stations.Features.First(), "Status", status);

        await stations.Source.SaveChangesAsync();
    }

    private static async Task<bool> IsEnabledAsync(VersioningSampleHost host, string entityName)
    {
        await using var db = host.Db();

        return await db.Set<VersionedLayer>().AsNoTracking().Where(l => l.EntityName == entityName).Select(l => l.IsVersioningEnabled).SingleAsync();
    }

    private static async Task<DateTime?> EnabledAtAsync(VersioningSampleHost host, string entityName)
    {
        await using var db = host.Db();

        return await db.Set<VersionedLayer>().AsNoTracking().Where(l => l.EntityName == entityName).Select(l => l.EnabledAt).SingleAsync();
    }
}
