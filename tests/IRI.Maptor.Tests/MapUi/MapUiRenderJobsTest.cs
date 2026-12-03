using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Path = System.Windows.Shapes.Path;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// The render work of the map under quick zooming and panning: when the map has come to rest every tile of
/// the view is drawn (no holes), every layer is drawn once, and no job is left. The base map comes from a
/// made-up tile source in memory, slow on purpose; nothing is downloaded and the tile cache is not used.
/// Runs only when <c>MAPTOR_UI_TEST</c> is 1 (see <see cref="MapUiHost"/>); the mouse is not used.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiRenderJobsTest
{
    /// <summary>Every tile is the same small picture, handed over after a wait; a cancelled request ends as HttpClient's does.</summary>
    private sealed class SlowTiles : IHttpProtocol
    {
        private readonly byte[] _picture;

        public int Started;

        public int Finished;

        public int GivenUp;

        public int Running => Volatile.Read(ref Started) - Volatile.Read(ref Finished) - Volatile.Read(ref GivenUp);

        public SlowTiles()
        {
            var bitmap = new WriteableBitmap(8, 8, 96, 96, PixelFormats.Bgra32, null);

            var encoder = new PngBitmapEncoder();

            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using var stream = new MemoryStream();

            encoder.Save(stream);

            _picture = stream.ToArray();
        }

        public void ConfigHttpClient(ProxySettingsModel? model) { }

        public Task<byte[]> GetByteArrayAsync(string? requestUrl) => GetByteArrayAsync(requestUrl, CancellationToken.None);

        public Task<byte[]> GetByteArrayAsync(Uri? requestUrl) => GetByteArrayAsync(requestUrl?.ToString(), CancellationToken.None);

        public Task<byte[]> GetByteArrayAsync(Uri? requestUrl, CancellationToken cancellationToken) => GetByteArrayAsync(requestUrl?.ToString(), cancellationToken);

        public async Task<byte[]> GetByteArrayAsync(string? requestUrl, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Started);

            try
            {
                await Task.Delay(120, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref GivenUp);

                throw;
            }

            Interlocked.Increment(ref Finished);

            return _picture;
        }
    }

    private static int JobCount(MapViewer map)
    {
        var queue = (RenderJobQueue)typeof(MapViewer).GetField("RenderJobs", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(map)!;

        return queue.Count;
    }

    private static VectorLayer Parcel(MapUiHost host, string name, RasterizationMethod method)
    {
        var corners = new[] { new WpfPoint(300, 200), new WpfPoint(600, 200), new WpfPoint(600, 450), new WpfPoint(300, 450) };

        var polygon = Geometry<Point>.CreatePolygon(corners.Select(host.ToMap).ToList(), SridHelper.WebMercator);

        return new VectorLayer(
            layerName: name,
            dataSource: new MemoryDataSource(new List<Feature<Point>> { new(polygon, new Dictionary<string, object> { ["Parcel"] = "1" }) }),
            parameters: new VisualParameters(fill: Colors.Khaki, stroke: Colors.SaddleBrown, strokeThickness: 1, opacity: 0.6),
            type: LayerType.VectorLayer,
            renderMode: RenderMode.Default,
            rasterizationMethod: method,
            visibleRange: ScaleInterval.All);
    }

    [Fact]
    public void AfterQuickZoomingAndPanning_EveryTileIsDrawn_AndNoJobIsLeft()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var view = host.ViewModel;

            var tiles = new SlowTiles();

            // no probe of the network, no tile cache on disk, no real download
            view.DoNotCheckInternet = true;
            view.IsConnected = true;
            view.BaseMapSettings.IsBaseMapCacheEnabled = false;
            view.HttpClient = tiles;

            view.SelectedMapProvider = view.MapProviders.First();

            host.WaitFor(() => tiles.Started > 0, "the base map asked for no tile");

            // faster than a tile arrives (120 ms): most of what is asked for on the way is no longer wanted
            for (int i = 0; i < 5; i++)
            {
                host.Map.ZoomAtViewCenter(zoomIn: true);
                host.Pump(40);
            }

            for (int i = 0; i < 4; i++)
            {
                host.Map.ZoomAtViewCenter(zoomIn: false);
                host.Pump(40);
            }

            for (int i = 0; i < 4; i++)
            {
                host.Map.Pan(260, 90);
                host.Pump(40);
            }

            // back and forth over one zoom level: a tile that left comes back while its download may still run
            host.Map.ZoomAtViewCenter(zoomIn: true);
            host.Pump(30);
            host.Map.ZoomAtViewCenter(zoomIn: false);

            // the zoom and the pan are animated
            host.Pump(1500);

            host.WaitFor(() => JobCount(host.Map) == 0 && tiles.Running == 0, "the render jobs did not come to an end");

            host.Pump(300);

            host.Snapshot("render-jobs-base-map");

            var wanted = host.Map.CurrentTileInfos;

            Assert.NotEmpty(wanted);

            var missing = wanted
                .Where(tile => host.CountInMap<Path>(path => path.Tag is LayerTag { Layer: TileServiceLayer } tag && tile.Equals(tag.Tile)) == 0)
                .Select(tile => tile.ToShortString())
                .ToList();

            Assert.True(missing.Count == 0, $"{missing.Count} of {wanted.Count} tiles of the view are not drawn: {string.Join(", ", missing)}");

            // and no tile of another zoom level or outside the view is left on the map
            Assert.Equal(0, host.CountInMap<Path>(path => path.Tag is LayerTag { Layer: TileServiceLayer, Tile: { } tile } && !wanted.Contains(tile)));

            Assert.True(tiles.GivenUp > 0, $"no download was given up ({tiles.Started} started, {tiles.Finished} finished)");

            Assert.Equal(0, JobCount(host.Map));

            Console.WriteLine($"tiles: {tiles.Started} asked for, {tiles.Finished} finished, {tiles.GivenUp} given up");
        });
    }

    [Fact]
    public void AfterRefreshesOnTopOfEachOther_EveryLayerIsDrawnOnce_AndNoJobIsLeft()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // one drawn off the ui thread (GDI+), one on it
            var offUiThread = Parcel(host, "Off the ui thread", RasterizationMethod.GdiPlus);
            var onUiThread = Parcel(host, "On the ui thread", RasterizationMethod.DrawingVisual);

            host.ViewModel.AddLayer(offUiThread);
            host.ViewModel.AddLayer(onUiThread);

            host.Pump(600);

            // refreshes that do not wait for each other, at one scale and at changing ones
            for (int i = 0; i < 6; i++)
                host.Map.Refresh(isNewExtent: false);

            for (int i = 0; i < 3; i++)
            {
                host.Map.ZoomAtViewCenter(zoomIn: true);
                host.Map.Refresh(isNewExtent: false);
                host.Pump(25);
            }

            for (int i = 0; i < 3; i++)
            {
                host.Map.ZoomAtViewCenter(zoomIn: false);
                host.Pump(25);
                host.Map.Refresh(isNewExtent: false);
            }

            host.Pump(1500);

            host.WaitFor(() => JobCount(host.Map) == 0, "the render jobs did not come to an end");

            host.Pump(300);

            host.Snapshot("render-jobs-layers");

            Assert.Equal(1, host.CountInMap<Path>(path => path.Tag is LayerTag tag && ReferenceEquals(tag.Layer, offUiThread)));
            Assert.Equal(1, host.CountInMap<Path>(path => path.Tag is LayerTag tag && ReferenceEquals(tag.Layer, onUiThread)));

            Assert.Equal(0, JobCount(host.Map));
        });
    }
    // a tiled layer whose one polygon covers the whole view and more, so every tile of the view has a picture
    private static VectorLayer TiledCover(MapUiHost host)
    {
        var corners = new[] { new WpfPoint(-2000, -2000), new WpfPoint(3000, -2000), new WpfPoint(3000, 3000), new WpfPoint(-2000, 3000) };

        var polygon = Geometry<Point>.CreatePolygon(corners.Select(host.ToMap).ToList(), SridHelper.WebMercator);

        return new VectorLayer(
            layerName: "Tiled cover",
            dataSource: new MemoryDataSource(new List<Feature<Point>> { new(polygon, new Dictionary<string, object> { ["Zone"] = "1" }) }),
            parameters: new VisualParameters(fill: Colors.LightSteelBlue, stroke: Colors.SteelBlue, strokeThickness: 1, opacity: 0.5),
            type: LayerType.VectorLayer,
            renderMode: RenderMode.Tiled,
            rasterizationMethod: RasterizationMethod.GdiPlus,
            visibleRange: ScaleInterval.All);
    }

    // the pictures of the layer's tiles on the map, by tile
    private static Dictionary<string, int> TilePictures(MapUiHost host, VectorLayer layer)
    {
        var pictures = new Dictionary<string, int>();

        host.CountInMap<Path>(path =>
        {
            if (path.Tag is LayerTag tag && ReferenceEquals(tag.Layer, layer) && tag.Tile is { } tile)
                pictures[tile.ToShortString()] = pictures.GetValueOrDefault(tile.ToShortString()) + 1;

            return false;
        });

        return pictures;
    }

    private static void AssertEveryTileOnce(MapUiHost host, VectorLayer layer)
    {
        var pictures = TilePictures(host, layer);

        var wanted = host.Map.CurrentTileInfos.Select(tile => tile.ToShortString()).ToList();

        var missing = wanted.Where(tile => !pictures.ContainsKey(tile)).ToList();

        var twice = pictures.Where(p => p.Value > 1).Select(p => p.Key).ToList();

        Assert.True(missing.Count == 0, $"{missing.Count} of {wanted.Count} tiles of the view have no picture: {string.Join(", ", missing)}");
        Assert.True(twice.Count == 0, $"drawn more than once: {string.Join(", ", twice)}");
    }

    [Fact]
    public void ATiledLayerShownJustBeforeARefresh_IsDrawn()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var layer = TiledCover(host);

            host.ViewModel.AddLayer(layer);

            host.Pump(300);

            // shown (as the legend's toggle does), and a refresh before the dispatcher ran the layer's pass:
            // that pass used to be dropped, and the layer stayed undrawn until its tiles left the view
            host.ViewModel.RefreshLayerVisibility(layer);
            host.Map.Refresh(isNewExtent: false);

            host.WaitFor(() => JobCount(host.Map) == 0, "the render jobs did not come to an end");

            host.Pump(300);

            AssertEveryTileOnce(host, layer);
        });
    }

    [Fact]
    public void ATiledLayer_UnderZoomsPansAndRefreshes_HasEachTileOfTheViewOnce()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var layer = TiledCover(host);

            host.ViewModel.AddLayer(layer);

            host.ViewModel.RefreshLayerVisibility(layer);

            for (int i = 0; i < 3; i++)
            {
                host.Map.ZoomAtViewCenter(zoomIn: true);
                host.Map.Refresh(isNewExtent: false);
                host.Pump(30);
            }

            // shown again in between: a new pass, while pictures of the old one are on their way
            host.ViewModel.RefreshLayerVisibility(layer);

            for (int i = 0; i < 3; i++)
            {
                host.Map.Pan(120, 60);
                host.Pump(30);
            }

            host.Map.ZoomAtViewCenter(zoomIn: false);

            host.Pump(1500);

            host.WaitFor(() => JobCount(host.Map) == 0, "the render jobs did not come to an end");

            host.Pump(300);

            host.Snapshot("render-jobs-tiled-layer");

            AssertEveryTileOnce(host, layer);
        });
    }

    [Fact]
    public void ATiledLayerHiddenRightAfterItWasShown_StaysUndrawn()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var layer = TiledCover(host);

            host.ViewModel.AddLayer(layer);

            host.Pump(300);

            host.ViewModel.RefreshLayerVisibility(layer);

            host.Pump(15);

            layer.IsVisible = false;
            host.ViewModel.RefreshLayerVisibility(layer);

            host.Pump(1000);

            host.WaitFor(() => JobCount(host.Map) == 0, "the render jobs did not come to an end");

            host.Pump(300);

            Assert.Empty(TilePictures(host, layer));
        });
    }
}
