using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Infrastructure.WebApi;

namespace IRI.Maptor.Tests.Persistence;

/// <summary>
/// A Live layer whose map tiles bring only the columns the map draws with, against a made-up server in memory:
/// such a feature holds few attributes until it is read by geometry, shown in the table or saved, and then it is
/// the same object with all of them. A save never sends a row with attributes missing.
/// </summary>
public class WebApiLeanLiveTest
{
    private static readonly string[] AllColumns = { "Id", "Name", "Kind", "Owner", "Note" };

    private sealed class Server : HttpMessageHandler
    {
        private readonly object _sync = new();

        public readonly List<Feature<Point>> Rows = new();

        public readonly List<FeatureQueryDto> Queries = new();

        public FeatureSetChangesDto? Saved;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;

            if (path.EndsWith("/Extent", StringComparison.OrdinalIgnoreCase))
                return Json("{}");

            var body = await request.Content!.ReadAsStringAsync(cancellationToken);

            if (path.EndsWith("/sync", StringComparison.OrdinalIgnoreCase))
            {
                Saved = JsonHelper.Deserialize<FeatureSetChangesDto>(body);

                return Json(JsonHelper.SerializeWithIgnoreNullOption(new SyncResultDto()));
            }

            var query = JsonHelper.Deserialize<FeatureQueryDto>(body)!;

            lock (_sync)
                Queries.Add(query);

            IEnumerable<Feature<Point>> rows = Rows;

            if (query.Filters?.FirstOrDefault(f => f.Operator == FeatureFilterOperator.In)?.Values is { } values)
            {
                var ids = values.Select(v => v is JsonElement element ? element.GetInt32() : Convert.ToInt32(v)).ToHashSet();

                rows = rows.Where(r => ids.Contains(r.Id));
            }

            if (query.PageIndex is not null)
                rows = rows.Take(query.PageSize);

            var set = new FeatureSetDto(rows.Select(r => FeatureDto.Parse(r, SridHelper.GeodeticWGS84)).ToList(), null, 1);

            var page = FeaturePageDto.Create(set, null, query.PageIndex, query.PageSize, false, query.Columns);

            return Json(JsonSerializer.Serialize(page, JsonHelper.DefaultOptions));
        }

        public List<FeatureQueryDto> QueriesSoFar()
        {
            lock (_sync)
                return Queries.ToList();
        }

        private static HttpResponseMessage Json(string json)
            => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    // three made-up pumps somewhere in France, in Web Mercator as the map holds them
    private static readonly BoundingBox View = new(249_000, 6_249_000, 253_000, 6_251_000);

    private static Feature<Point> Row(int id, double x)
    {
        var feature = Geometry<Point>.Create(x, 6_250_000, SridHelper.WebMercator).AsFeature();

        feature.Id = id;
        feature.Attributes = new Dictionary<string, object>
        {
            ["Id"] = id,
            ["Name"] = "Pump " + id,
            ["Kind"] = "Pump",
            ["Owner"] = "Owner " + id,
            ["Note"] = "Made-up row " + id,
        };

        return feature;
    }

    private static async Task<(WebApiDataSource Source, Server Server)> CreateAsync(IReadOnlyCollection<string>? drawColumns)
    {
        var server = new Server();

        server.Rows.AddRange(new[] { Row(1, 250_000), Row(2, 251_000), Row(3, 252_000) });

        var parameters = new WebApiSourceParameter("http://layers.test/list", "http://layers.test/sync")
        {
            HttpClient = new HttpClient(server),
            LoadMode = LayerLoadMode.Live,
            QueryUrl = "http://layers.test/LayerQuery/1",
            DrawColumns = drawColumns,
        };

        var source = new WebApiDataSource(parameters);

        await source.LoadAsync();

        return (source, server);
    }

    private static Geometry<Point> ViewAsGeometry() => Geometry<Point>.CreatePolygon(new List<Point>
    {
        new(View.XMin, View.YMin), new(View.XMax, View.YMin), new(View.XMax, View.YMax), new(View.XMin, View.YMax),
    }, SridHelper.WebMercator);

    private static string[] Names(Feature<Point> feature) => feature.Attributes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();

    [Fact]
    public void APage_WithColumns_KeepsThoseAndTheId()
    {
        var set = new FeatureSetDto(new List<FeatureDto> { FeatureDto.Parse(Row(1, 250_000), SridHelper.GeodeticWGS84) }, null, 1);

        var page = FeaturePageDto.Create(set, null, null, null, false, new[] { "name" });

        Assert.Equal(new[] { "Id", "Name" }, page.Columns);
        Assert.Equal(2, page.Rows[0].Values.Length);
        Assert.Equal("Pump 1", page.Rows[0].Values[1]);

        Assert.Equal(new[] { "Id" }, FeaturePageDto.Create(set, null, null, null, false, Array.Empty<string>()).Columns);
        Assert.Equal(AllColumns, FeaturePageDto.Create(set, null, null, null, false).Columns);
    }

    [Fact]
    public void APage_WithAnUnknownColumn_IsRefused()
    {
        var set = new FeatureSetDto(new List<FeatureDto> { FeatureDto.Parse(Row(1, 250_000), SridHelper.GeodeticWGS84) }, null, 1);

        Assert.Throws<FeatureQueryException>(() => FeaturePageDto.Create(set, null, null, null, false, new[] { "Nmae" }));
    }

    [Fact]
    public async Task TheMapsTiles_BringOnlyTheDrawColumns()
    {
        var (source, server) = await CreateAsync(new[] { "Name" });

        var drawn = (await source.GetAsFeatureSetAsync(5000, View)).Features;

        Assert.Equal(3, drawn.Count);
        Assert.All(drawn, f => Assert.Equal(new[] { "Id", "Name" }, Names(f)));

        // every query with a box (a tile) asked for the draw columns
        var tiles = server.QueriesSoFar().Where(q => q.HasBoundingBox).ToList();

        Assert.NotEmpty(tiles);
        Assert.All(tiles, q => Assert.Equal(new[] { "Name" }, q.Columns));
    }

    [Fact]
    public async Task WithoutDrawColumns_TheTilesBringEverything()
    {
        var (source, server) = await CreateAsync(drawColumns: null);

        var drawn = (await source.GetAsFeatureSetAsync(5000, View)).Features;

        Assert.All(drawn, f => Assert.Equal(AllColumns.OrderBy(k => k, StringComparer.Ordinal), Names(f)));
        Assert.All(server.QueriesSoFar(), q => Assert.Null(q.Columns));
    }

    [Fact]
    public async Task AReadByGeometry_GivesTheSameFeatures_WithAllTheirAttributes()
    {
        var (source, server) = await CreateAsync(new[] { "Name" });

        var drawn = (await source.GetAsFeatureSetAsync(5000, View)).Features;

        var before = server.QueriesSoFar().Count;

        var identified = (await source.GetAsFeatureSetAsync(ViewAsGeometry())).Features;

        Assert.Equal(3, identified.Count);
        Assert.All(identified, f => Assert.Contains(drawn, d => ReferenceEquals(d, f)));
        Assert.All(identified, f => Assert.Equal(5, f.Attributes.Count));
        Assert.Equal("Owner 2", identified.Single(f => f.Id == 2).Attributes["Owner"]);

        // one request by id for the three of them, and none the second time
        Assert.Equal(before + 1, server.QueriesSoFar().Count);

        await source.GetAsFeatureSetAsync(ViewAsGeometry());

        Assert.Equal(before + 1, server.QueriesSoFar().Count);
    }

    [Fact]
    public async Task ATablePage_CompletesAFeatureTheMapHolds()
    {
        var (source, _) = await CreateAsync(new[] { "Name" });

        var drawn = (await source.GetAsFeatureSetAsync(5000, View)).Features;

        var page = await source.QueryPageAsync(new FeatureQueryDto { PageIndex = 0, PageSize = 100 });

        Assert.All(page.Features, f => Assert.Contains(drawn, d => ReferenceEquals(d, f)));
        Assert.All(drawn, f => Assert.Equal(5, f.Attributes.Count));
    }

    [Fact]
    public async Task SavingAFeatureMovedOnTheMap_SendsAllItsAttributes()
    {
        var (source, server) = await CreateAsync(new[] { "Name" });

        var moved = (await source.GetAsFeatureSetAsync(5000, View)).Features.Single(f => f.Id == 2);

        Assert.Equal(2, moved.Attributes.Count);

        moved.UpdateGeometry(Geometry<Point>.Create(251_050, 6_250_050, SridHelper.WebMercator));

        Assert.Equal(FeatureStatus.Updated, moved.Status);

        await source.SaveChangesAsync();

        var sent = Assert.Single(server.Saved!.Updated);

        Assert.Equal(2, sent.Id);
        Assert.Equal("Owner 2", sent.Attributes["Owner"]?.ToString());
        Assert.Equal(5, sent.Attributes.Count);
    }

    [Fact]
    public async Task AFeatureMovedThroughTheSource_GetsItsAttributesAtOnce()
    {
        var (source, _) = await CreateAsync(new[] { "Name" });

        var moved = (await source.GetAsFeatureSetAsync(5000, View)).Features.Single(f => f.Id == 3);

        Assert.True(source.UpdateGeometry(moved, Geometry<Point>.Create(252_050, 6_250_050, SridHelper.WebMercator)));

        for (int i = 0; i < 100 && moved.Attributes.Count < 5; i++)
            await Task.Delay(20);

        Assert.Equal(5, moved.Attributes.Count);

        // the version before the edit got them too, so they do not count as changes
        Assert.Equal(5, moved.OldVersion!.Attributes.Count);
    }

    [Fact]
    public async Task Complete_GivesHeldFeaturesAllTheirAttributes()
    {
        var (source, _) = await CreateAsync(new[] { "Name" });

        Assert.False(source.CanDrawWithColumns);

        var held = source.GetLoadedFeatures().Features;

        Assert.Empty(held);

        await source.GetAsFeatureSetAsync(5000, View);

        held = source.GetLoadedFeatures().Features;

        Assert.All(held, f => Assert.Equal(2, f.Attributes.Count));

        await source.CompleteAsync(held);

        Assert.All(held, f => Assert.Equal(5, f.Attributes.Count));
    }

    [Fact]
    public async Task AnotherDrawColumn_ReachesTheFeaturesAlreadyHeld()
    {
        var (source, _) = await CreateAsync(new[] { "Name" });

        var drawn = (await source.GetAsFeatureSetAsync(5000, View)).Features;

        source.SetDrawColumns(new[] { "Name", "Kind" });

        var again = (await source.GetAsFeatureSetAsync(5000, View)).Features;

        Assert.All(again, f => Assert.Contains(drawn, d => ReferenceEquals(d, f)));
        Assert.All(again, f => Assert.Equal(new[] { "Id", "Kind", "Name" }, Names(f)));
    }
}
