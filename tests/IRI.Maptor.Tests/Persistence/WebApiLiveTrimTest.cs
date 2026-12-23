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
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Infrastructure.WebApi;

namespace IRI.Maptor.Tests.Persistence;

/// <summary>
/// A Live layer with <see cref="WebApiSourceParameter.MaxLiveFeatures"/>, against a made-up server in memory: what
/// the map has left is let go and fetched again on the way back, a pending change never goes, and an edit through
/// a feature that was let go is still tracked.
/// </summary>
public class WebApiLiveTrimTest
{
    private sealed class Server : HttpMessageHandler
    {
        private readonly object _sync = new();

        public readonly List<Feature<Point>> Rows = new();

        /// <summary>The width in degrees of every box asked, in the order the requests arrived.</summary>
        public readonly List<double> BoxWidths = new();

        /// <summary>When set, a request with a box waits for it.</summary>
        public Task? Hold;

        public int Requests;

        /// <summary>The columns of the latest request (null: all of them).</summary>
        public List<string>? LastColumns;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/Extent", StringComparison.OrdinalIgnoreCase))
                return Json("{}");

            var query = JsonHelper.Deserialize<FeatureQueryDto>(await request.Content!.ReadAsStringAsync(cancellationToken))!;

            IEnumerable<Feature<Point>> rows = Rows;

            if (query.MinX is double minX && query.MaxX is double maxX && query.MinY is double minY && query.MaxY is double maxY)
            {
                lock (_sync)
                    BoxWidths.Add(maxX - minX);

                if (Hold is not null)
                    await Hold;

                rows = rows.Where(r =>
                {
                    var p = MapProjects.WebMercatorToGeodeticWgs84(r.TheGeometry.AsPoint());

                    return p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY;
                });
            }

            if (query.Filters?.FirstOrDefault(f => f.Operator == FeatureFilterOperator.In)?.Values is { } values)
            {
                var ids = values.Select(v => v is JsonElement element ? element.GetInt32() : Convert.ToInt32(v)).ToHashSet();

                rows = rows.Where(r => ids.Contains(r.Id));
            }

            if (query.PageIndex is int pageIndex)
                rows = rows.Skip(pageIndex * query.PageSize).Take(query.PageSize);

            Interlocked.Increment(ref Requests);

            LastColumns = query.Columns;

            var set = new FeatureSetDto(rows.Select(r => FeatureDto.Parse(r, SridHelper.GeodeticWGS84)).ToList(), null, 1);

            var page = FeaturePageDto.Create(set, null, query.PageIndex, query.PageSize, false, query.Columns);

            return Json(JsonSerializer.Serialize(page, JsonHelper.DefaultOptions));
        }

        public List<double> BoxWidthsSoFar()
        {
            lock (_sync)
                return BoxWidths.ToList();
        }

        private static HttpResponseMessage Json(string json)
            => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    // made-up valves on a line across France, 10 km apart, in Web Mercator as the map holds them
    private const double FirstX = 100_000, Y = 6_250_000, Step = 10_000;

    private static Feature<Point> Row(int id)
    {
        var feature = Geometry<Point>.Create(FirstX + id * Step, Y, SridHelper.WebMercator).AsFeature();

        feature.Id = id;
        feature.Attributes = new Dictionary<string, object> { ["Id"] = id, ["Name"] = "Valve " + id, ["Note"] = "Made-up row " + id };

        return feature;
    }

    /// <summary>A map view of 800 m around valve <paramref name="id"/>: it holds that valve only.</summary>
    private static BoundingBox ViewOf(int id) => new(FirstX + id * Step - 400, Y - 400, FirstX + id * Step + 400, Y + 400);

    private static Geometry<Point> AsGeometry(BoundingBox box) => Geometry<Point>.CreatePolygon(new List<Point>
    {
        new(box.XMin, box.YMin), new(box.XMax, box.YMin), new(box.XMax, box.YMax), new(box.XMin, box.YMax),
    }, SridHelper.WebMercator);

    private static async Task<(WebApiDataSource Source, Server Server)> CreateAsync(int rows, int maxLiveFeatures)
    {
        var server = new Server();

        server.Rows.AddRange(Enumerable.Range(1, rows).Select(Row));

        var parameters = new WebApiSourceParameter("http://layers.test/list", "http://layers.test/sync")
        {
            HttpClient = new HttpClient(server),
            LoadMode = LayerLoadMode.Live,
            QueryUrl = "http://layers.test/LayerQuery/1",
            DrawColumns = new[] { "Name" },
            MaxLiveFeatures = maxLiveFeatures,
        };

        var source = new WebApiDataSource(parameters);

        await source.LoadAsync();

        return (source, server);
    }

    private const double MapScale = 1 / 5000d;

    /// <summary>The map shows the valves one after the other, as when the user pans along the line.</summary>
    private static async Task TravelAsync(WebApiDataSource source, int from, int to)
    {
        for (int id = from; id <= to; id++)
            Assert.Single((await source.GetAsFeatureSetAsync(MapScale, ViewOf(id))).Features);
    }

    /// <summary>The user pages through the table: seven thousand rows, more than the layer keeps as rows.</summary>
    private static async Task PageThroughTheTableAsync(WebApiDataSource source)
    {
        for (int page = 0; page < 7; page++)
            await source.QueryPageAsync(new FeatureQueryDto { PageIndex = page, PageSize = 1000 });
    }

    private static HashSet<int> HeldIds(WebApiDataSource source) => source.GetLoadedFeatures().GetAllFeatures().Select(f => f.Id).ToHashSet();

    /// <summary>
    /// The renderer asks tile by tile; the edges of a tile are rounded, so its box can be a hair larger than the tile.
    /// It is still that one tile, not one of the level above (four times as large) and not a neighbour as well.
    /// </summary>
    [Fact]
    public async Task ABoxOfOneTile_AsksForThatTileOnly()
    {
        const double half = 20037508.342789244;

        for (int zoom = 8; zoom <= 20; zoom++)
        {
            var (source, server) = await CreateAsync(rows: 0, maxLiveFeatures: 0);

            var count = 1 << zoom;
            var size = 2 * half / count;

            for (int i = 0; i < 40; i++)
            {
                // across France, one tile after the other
                int x = (int)((half + 100_000) / size) + i, y = (int)((half - 6_250_000) / size) + i % 3;

                await source.GetAsFeatureSetAsync(MapScale, new BoundingBox(x * size - half, half - (y + 1) * size, (x + 1) * size - half, half - y * size));
            }

            var asked = server.BoxWidthsSoFar();

            Assert.True(asked.Count == 40, $"zoom {zoom}: {asked.Count} tiles asked for 40");
            Assert.All(asked, width => Assert.Equal(360d / count, width, tolerance: 1e-9));
        }
    }

    [Fact]
    public async Task WithoutALimit_EverythingFetchedStays()
    {
        var (source, _) = await CreateAsync(rows: 400, maxLiveFeatures: 0);

        await TravelAsync(source, 1, 400);

        Assert.Equal(400, HeldIds(source).Count);
    }

    [Fact]
    public async Task WithALimit_WhatTheMapLeftIsLetGo_AndFetchedAgainOnTheWayBack()
    {
        var (source, server) = await CreateAsync(rows: 400, maxLiveFeatures: 50);

        await TravelAsync(source, 1, 400);

        var held = HeldIds(source);

        Assert.DoesNotContain(1, held);
        Assert.Contains(400, held);
        Assert.True(held.Count < 400, $"{held.Count} features held");

        var before = server.Requests;

        var back = await source.GetAsFeatureSetAsync(MapScale, ViewOf(1));

        Assert.Equal(1, Assert.Single(back.Features).Id);
        Assert.True(server.Requests > before, "the tile that was let go is asked again");
    }

    [Fact]
    public async Task APendingChange_IsNeverLetGo_AndIsSaved()
    {
        var (source, _) = await CreateAsync(rows: 400, maxLiveFeatures: 50);

        var first = Assert.Single((await source.GetAsFeatureSetAsync(MapScale, ViewOf(1))).Features);

        Assert.True(source.UpdateGeometry(first, Geometry<Point>.Create(FirstX + Step + 50, Y, SridHelper.WebMercator)));

        await TravelAsync(source, 2, 400);

        Assert.True(source.Holds(first));
        Assert.Same(first, Assert.Single(source.GetCurrentChanges()));
    }

    [Fact]
    public async Task AnEditThroughAFeatureThatWasLetGo_IsTracked()
    {
        var (source, _) = await CreateAsync(rows: 7000, maxLiveFeatures: 50);

        // identified: the user keeps this object in a window while the map goes elsewhere
        var kept = Assert.Single((await source.GetAsFeatureSetAsync(AsGeometry(ViewOf(1)))).Features);

        Assert.Equal(3, kept.Attributes.Count);

        await TravelAsync(source, 2, 400);

        // its tile is gone, but it is still among the recent rows
        Assert.True(source.Holds(kept));

        await PageThroughTheTableAsync(source);

        Assert.False(source.Holds(kept));

        Assert.True(source.UpdateGeometry(kept, Geometry<Point>.Create(FirstX + Step + 50, Y, SridHelper.WebMercator)));

        Assert.True(source.Holds(kept));
        Assert.Same(kept, Assert.Single(source.GetCurrentChanges()));
    }

    [Fact]
    public async Task AnEditThroughAFeatureLetGoAndFetchedAgain_TakesThePlaceOfTheNewCopy()
    {
        var (source, _) = await CreateAsync(rows: 7000, maxLiveFeatures: 50);

        var kept = Assert.Single((await source.GetAsFeatureSetAsync(AsGeometry(ViewOf(1)))).Features);

        await TravelAsync(source, 2, 400);

        await PageThroughTheTableAsync(source);

        // back on the map: the layer has a new object for the same valve
        var again = Assert.Single((await source.GetAsFeatureSetAsync(MapScale, ViewOf(1))).Features);

        Assert.NotSame(kept, again);

        source.Remove(kept);

        Assert.True(source.Holds(kept));
        Assert.False(source.Holds(again));
        Assert.Equal(FeatureStatus.Removed, Assert.Single(source.GetCurrentChanges()).Status);
        Assert.Single(source.GetLoadedFeatures().GetAllFeatures(), f => f.Id == 1);
    }

    [Fact]
    public async Task AFeatureOfAnotherLayer_IsNotTakenIn()
    {
        var (source, _) = await CreateAsync(rows: 10, maxLiveFeatures: 50);

        var foreign = Row(3);

        Assert.False(source.UpdateGeometry(foreign, Geometry<Point>.Create(FirstX, Y, SridHelper.WebMercator)));
        Assert.False(source.Holds(foreign));
    }

    [Fact]
    public async Task TablePages_KeepOnlyTheMostRecentRows()
    {
        var (source, _) = await CreateAsync(rows: 7000, maxLiveFeatures: 100_000);

        FeatureQueryPage? firstPage = null, lastPage = null;

        for (int page = 0; page < 7; page++)
        {
            lastPage = await source.QueryPageAsync(new FeatureQueryDto { PageIndex = page, PageSize = 1000 });

            firstPage ??= lastPage;
        }

        Assert.Equal(1000, lastPage!.Features.Count);
        Assert.All(lastPage.Features, f => Assert.True(source.Holds(f)));
        Assert.False(source.Holds(firstPage!.Features[0]));
        Assert.True(HeldIds(source).Count <= 5000, $"{HeldIds(source).Count} rows held");
    }

    [Fact]
    public async Task TheWholeLayerForOneReader_HasOnlyTheNamedColumns_AndTheLayerKeepsNoneOfIt()
    {
        var (source, server) = await CreateAsync(rows: 7000, maxLiveFeatures: 50);

        await TravelAsync(source, 1, 3);

        var heldBefore = HeldIds(source);

        // "Height" is not a column of the layer: it is left out instead of being refused by the server
        var read = await source.ReadAllAsync(new[] { "Note", "Height" });

        Assert.Equal(7000, read.Count);
        Assert.Equal(new[] { "Note" }, server.LastColumns);
        Assert.All(read, f => Assert.Equal(new[] { "Id", "Note" }, f.Attributes.Keys.OrderBy(k => k)));

        Assert.Equal(heldBefore, HeldIds(source));
        Assert.All(read.Take(10), f => Assert.False(source.Holds(f)));
    }

    [Fact]
    public async Task TheWholeLayerForOneReader_ShowsTheUnsavedEdits()
    {
        var (source, _) = await CreateAsync(rows: 400, maxLiveFeatures: 50);

        // drawn with "Name" only, then moved and renamed; another valve is removed
        var moved = Assert.Single((await source.GetAsFeatureSetAsync(MapScale, ViewOf(1))).Features);
        var removed = Assert.Single((await source.GetAsFeatureSetAsync(MapScale, ViewOf(2))).Features);

        var newPlace = Geometry<Point>.Create(FirstX + Step + 50, Y, SridHelper.WebMercator);

        Assert.True(source.UpdateGeometry(moved, newPlace));

        var old = new Dictionary<string, object>(moved.Attributes);
        moved.Attributes["Name"] = "Renamed";
        Assert.True(source.UpdateAttributes(moved, old));

        source.Remove(removed);

        var read = await source.ReadAllAsync(new[] { "Name", "Note" });

        Assert.Equal(399, read.Count);
        Assert.DoesNotContain(read, f => f.Id == 2);

        var copy = Assert.Single(read, f => f.Id == 1);

        Assert.NotSame(moved, copy);
        Assert.Equal(newPlace.AsPoint().X, copy.TheGeometry.AsPoint().X);
        Assert.Equal("Renamed", copy.Attributes["Name"]);
        Assert.Equal("Made-up row 1", copy.Attributes["Note"]?.ToString());
    }

    [Fact]
    public async Task TheWholeLayerComplete_IsHandedOver_AndNotKept_WhenTheLayerHasALimit()
    {
        var (source, _) = await CreateAsync(rows: 7000, maxLiveFeatures: 50);

        var all = await source.GetAsFeatureSetAsync((Geometry<Point>?)null);

        Assert.Equal(7000, all.Features.Count);
        Assert.All(all.Features.Take(10), f => Assert.Equal(3, f.Attributes.Count));

        Assert.True(HeldIds(source).Count <= 5000, $"{HeldIds(source).Count} features held after the whole-layer read");

        // the map still fetches its tiles: the layer is not "fully loaded"
        await TravelAsync(source, 1, 3);
    }

    [Fact]
    public async Task TheWholeLayerComplete_IsKept_WithoutALimit()
    {
        var (source, server) = await CreateAsync(rows: 300, maxLiveFeatures: 0);

        Assert.Equal(300, (await source.GetAsFeatureSetAsync((Geometry<Point>?)null)).Features.Count);
        Assert.Equal(300, HeldIds(source).Count);

        var requests = server.Requests;

        // from memory, for the named-columns reader too
        Assert.Equal(300, (await source.ReadAllAsync(new[] { "Name" })).Count);
        Assert.Equal(requests, server.Requests);
    }

    [Fact]
    public async Task TilesOfAZoomLevelTheMapLeft_WaitBehindThoseOfTheLevelItShows()
    {
        var (source, server) = await CreateAsync(rows: 40, maxLiveFeatures: 0);

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        server.Hold = release.Task;

        // twelve tiles of a wide view, far from each other; at most four requests run at once
        var wide = Enumerable.Range(1, 12)
            .Select(i => source.GetAsFeatureSetAsync(1 / 50_000d, new BoundingBox(FirstX + i * 3 * Step - 4000, Y - 4000, FirstX + i * 3 * Step + 4000, Y + 4000)))
            .ToList();

        await Task.Delay(300);

        // the user zooms in, elsewhere
        var near = source.GetAsFeatureSetAsync(MapScale, new BoundingBox(900_000, Y - 200, 900_400, Y + 200));

        await Task.Delay(300);

        release.SetResult();

        await Task.WhenAll(wide.Append(near));

        var widths = server.BoxWidthsSoFar();

        var narrowest = widths.Min();

        var firstNear = widths.FindIndex(w => w < narrowest * 2);
        var lastWide = widths.FindLastIndex(w => w >= narrowest * 2);

        Assert.True(firstNear < lastWide, $"the near tile was request {firstNear + 1} of {widths.Count}");

        // every wide tile was still fetched: nothing was given up
        Assert.True(widths.Count(w => w >= narrowest * 2) >= 12);
    }
}
