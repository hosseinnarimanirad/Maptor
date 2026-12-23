using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Infrastructure.WebApi;

namespace IRI.Maptor.Tests.Persistence;

/// <summary>
/// Saving the changes of a layer that comes from a web service, against a made-up server in memory: a layer
/// with no sync address says so instead of reporting a save, and a feature added by the user carries a
/// temporary id (-1, -2, ...) until the server's answer gives it its real one.
/// </summary>
public class WebApiSaveTest
{
    private sealed class Server : HttpMessageHandler
    {
        public int Calls;

        public FeatureSetChangesDto? Received;

        public Func<FeatureSetChangesDto, SyncResultDto> Answer = _ => new SyncResultDto();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;

            Received = JsonHelper.Deserialize<FeatureSetChangesDto>(await request.Content!.ReadAsStringAsync(cancellationToken));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonHelper.SerializeWithIgnoreNullOption(Answer(Received!)), Encoding.UTF8, "application/json"),
            };
        }
    }

    private static (WebApiDataSource Source, Server Server) Create(string syncUrl)
    {
        var server = new Server();

        var parameters = new WebApiSourceParameter("http://layers.test/list", syncUrl) { HttpClient = new HttpClient(server) };

        return (new WebApiDataSource(parameters), server);
    }

    // somewhere in France, in Web Mercator as the map holds it
    private static Feature<Point> NewFeature(WebApiDataSource source, double x)
    {
        var feature = Geometry<Point>.Create(x, 6_250_000, SridHelper.WebMercator).AsFeature();

        feature.Key = Guid.NewGuid();
        feature.Id = source.GetNewId();

        source.Add(feature);

        return feature;
    }

    private sealed class RefusingServer(string detail) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    $$$"""{"success":false,"error":{"code":"SomeRule","resourceKey":"{{{detail}}}","parameters":[2,"a,b"]}}""", Encoding.UTF8, "application/json"),
            });
    }

    [Fact]
    public async Task ARefusalOfTheApplication_KeepsItsKeyAndParameters_AndTheChanges()
    {
        var source = new WebApiDataSource(new WebApiSourceParameter("http://layers.test/list", "http://layers.test/sync")
        {
            HttpClient = new HttpClient(new RefusingServer("app_some_rule")),
        });

        NewFeature(source, 250_000);

        ServerRefusedException? raised = null;
        source.SaveRefused += (_, refusal) => raised = refusal;

        var thrown = await Assert.ThrowsAsync<ServerRefusedException>(() => source.SaveChangesAsync());

        Assert.Same(raised, thrown);
        Assert.Equal("app_some_rule", thrown.MessageResourceKey);
        Assert.Equal(new[] { "2", "a,b" }, thrown.MessageResourceParameters!.Select(p => p.ToString()));
        Assert.True(source.HasPendingChanges);
    }

    [Theory]
    [InlineData("The server is busy.")]
    [InlineData("Failed")]
    [InlineData(null)]
    public void APlainText_IsNotARefusalKey(string? detail) => Assert.Null(ServerRefusedException.TryCreate(detail, null));

    [Fact]
    public async Task WithNoSyncAddress_SaveSaysSo_AndTheChangesStay()
    {
        var (source, server) = Create(syncUrl: string.Empty);

        NewFeature(source, 250_000);

        await Assert.ThrowsAsync<MaptorNoSaveAddressException>(() => source.SaveChangesAsync());

        Assert.Equal(0, server.Calls);
        Assert.True(source.HasPendingChanges);
        Assert.True(source.HasError);
    }

    [Fact]
    public async Task NewFeatures_CarryTemporaryIds_ThatTheServerAnswerReplacesByKey()
    {
        var (source, server) = Create("http://layers.test/sync");

        var first = NewFeature(source, 250_000);
        var second = NewFeature(source, 260_000);

        Assert.Equal(-1, first.Id);
        Assert.Equal(-2, second.Id);

        // the answer names the features by key, in another order than they were sent
        server.Answer = changes => new SyncResultDto
        {
            NewIds = changes.Added.Select(a => new KeyIdPairDto { Key = a.Key, Id = a.Key == first.Key ? 101 : 102 }).Reverse().ToList(),
        };

        await source.SaveChangesAsync();

        Assert.Equal(1, server.Calls);

        // what went out: both as new, with ids the server reads as "new" (0 or less)
        Assert.Equal(2, server.Received!.Added.Count);
        Assert.All(server.Received.Added, added => Assert.True(added.Id <= 0));
        Assert.Empty(server.Received.Updated);

        Assert.Equal(101, first.Id);
        Assert.Equal(102, second.Id);
        Assert.False(source.HasPendingChanges);
        Assert.False(source.HasError);

        // and the next new feature does not reuse a temporary id
        Assert.Equal(-3, source.GetNewId());
    }

    [Fact]
    public async Task AnAnswerThatNamesNoKey_LeavesTheTemporaryId()
    {
        // the limit as it is today: without the key there is nothing to match the new id to
        var (source, server) = Create("http://layers.test/sync");

        var feature = NewFeature(source, 250_000);

        server.Answer = _ => new SyncResultDto { NewIds = [new KeyIdPairDto { Key = Guid.Empty, Id = 101 }] };

        await source.SaveChangesAsync();

        Assert.Equal(-1, feature.Id);
        Assert.False(source.HasPendingChanges);
    }
}
