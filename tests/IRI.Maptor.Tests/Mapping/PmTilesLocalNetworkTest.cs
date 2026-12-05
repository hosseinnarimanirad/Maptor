using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Spatial.IO.PmTiles;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The local network mode in the PMTiles layout: one archive per base map on the LAN server,
/// <c>{server}/{provider}/{map}.pmtiles</c>, read with range requests.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class PmTilesLocalNetworkTest
{
    private const string Lan = "http://maps.lan/basemaps/";

    private static TileMapProvider NewBuiltIn() => TileMapProviderFactory.GetAll().First(p => p.Type == BaseMapType.OSM_OpenStreetMap);

    [Fact]
    public void ArchiveAddress_IsTheFolderLayoutsTwoNames_WithTheExtension_Escaped()
    {
        Assert.Equal("http://maps.lan/basemaps/Open%20Street/Road%2FMap.pmtiles",
            TileMapProvider.GetLocalNetworkArchiveAddress(Lan, "Open Street", "Road/Map"));

        Assert.Equal("http://maps.lan/OSM/Map.pmtiles", TileMapProvider.GetLocalNetworkArchiveAddress("http://maps.lan", "OSM", "Map"));
    }

    [Fact]
    public void PmTilesLayout_GivesABuiltInBaseMapItsArchive_OnlyInTheLocalNetworkMode()
    {
        using var provider = NewBuiltIn();

        provider.ChangeMode(TileMapAccessMode.LocalNetwork, Lan, null, LocalNetworkTileLayout.PmTiles);

        Assert.NotNull(provider.TileSource);
        Assert.Equal(TileMapProvider.GetLocalNetworkArchiveAddress(Lan, provider.ProviderEn, provider.MapTypeEn), provider.TileSource!.Description);
        Assert.False(provider.ShouldBeConnectedToInternet());

        // the folder layout (and the old three-argument call) keeps reading tile files
        provider.ChangeMode(TileMapAccessMode.LocalNetwork, Lan, null, LocalNetworkTileLayout.Folder);
        Assert.Null(provider.TileSource);
        Assert.StartsWith("http://maps.lan/basemaps", provider.GetUrl(new TileInfo(1, 2, 3)));

        provider.ChangeMode(TileMapAccessMode.LocalNetwork, Lan, null);
        Assert.Null(provider.TileSource);

        // the layout means nothing in the other modes
        provider.ChangeMode(TileMapAccessMode.Internet, Lan, null, LocalNetworkTileLayout.PmTiles);
        Assert.Null(provider.TileSource);
        Assert.True(provider.ShouldBeConnectedToInternet());

        provider.ChangeMode(TileMapAccessMode.ProxyApp, Lan, "http://proxy.lan", LocalNetworkTileLayout.PmTiles);
        Assert.Null(provider.TileSource);

        // no server address: nothing to read
        provider.ChangeMode(TileMapAccessMode.LocalNetwork, " ", null, LocalNetworkTileLayout.PmTiles);
        Assert.Null(provider.TileSource);
    }

    [Fact]
    public async Task LeavingThePmTilesLayout_ClosesTheOldArchive()
    {
        using var provider = NewBuiltIn();

        provider.ChangeMode(TileMapAccessMode.LocalNetwork, Lan, null, LocalNetworkTileLayout.PmTiles);
        var old = provider.TileSource!;

        provider.ChangeMode(TileMapAccessMode.Internet, null, null);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => old.GetTileAsync(new TileInfo(0, 0, 0)));
    }

    [Fact]
    public async Task APmTilesProvider_KeepsItsOwnArchive_InTheLocalNetworkMode()
    {
        var folder = Path.Combine(Path.GetTempPath(), "maptor-pmtiles-lan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            var file = Path.Combine(folder, "own.pmtiles");
            await File.WriteAllBytesAsync(file, await Archive((0, 0, 0, Png(40))));

            using var provider = new PmTilesTileMapProvider("Someone", "Own", file);

            provider.ChangeMode(TileMapAccessMode.LocalNetwork, Lan, null, LocalNetworkTileLayout.PmTiles);

            Assert.Equal(file, provider.TileSource!.Description);
            Assert.Equal(Png(40), await provider.TileSource.GetTileAsync(new TileInfo(0, 0, 0)));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SettingsModel_TheCheckBoxSetsTheLayout_AndRebuildsOnlyInTheLocalNetworkMode()
    {
        var model = new BaseMapSettingsModel(new BaseMapSettings { LocalNetworkUrl = Lan });
        var rebuilds = 0;
        model.OnBaseMapUrlChanged += (_, _) => rebuilds++;

        Assert.Equal(LocalNetworkTileLayout.Folder, model.LocalNetworkTileLayout);
        Assert.False(model.UsesLocalNetworkArchives);

        // in the Internet mode the layout is only stored
        model.UsesLocalNetworkArchives = true;
        Assert.Equal(LocalNetworkTileLayout.PmTiles, model.LocalNetworkTileLayout);
        Assert.Equal(0, rebuilds);

        model.SelectedTileMapAccessMode = TileMapAccessMode.LocalNetwork;
        rebuilds = 0;

        model.UsesLocalNetworkArchives = false;
        Assert.Equal(LocalNetworkTileLayout.Folder, model.GetData().LocalNetworkTileLayout);
        Assert.Equal(1, rebuilds);

        // the same value again changes nothing
        model.LocalNetworkTileLayout = LocalNetworkTileLayout.Folder;
        Assert.Equal(1, rebuilds);
    }

    [Fact]
    public void Layer_ReadsTheBaseMapFromTheLanServersArchive_WithoutTheDiskCache() => WpfTestHost.Run(() =>
    {
        using var provider = NewBuiltIn();

        var archive = Archive((2, 3, 1, Png(70))).GetAwaiter().GetResult();

        using var server = new LocalRangeServer();
        server.Serve($"/{Uri.EscapeDataString(provider.ProviderEn)}/{Uri.EscapeDataString(provider.MapTypeEn)}.pmtiles", archive);

        provider.ChangeMode(TileMapAccessMode.LocalNetwork, server.BaseUrl, null, LocalNetworkTileLayout.PmTiles);

        var cache = Path.Combine(Path.GetTempPath(), "maptor-pmtiles-lan-cache-" + Guid.NewGuid().ToString("N"));

        try
        {
            var layer = new TileServiceLayer(provider, 1);
            layer.EnableCaching(cache);

            // column 3, row 1 of zoom 2
            var shown = layer.GetTileAsync(new TileInfo(1, 3, 2), (IRI.Maptor.Presentation.Wpf.IHttpProtocol)null!).GetAwaiter().GetResult();

            Assert.True(shown.IsValid);
            Assert.Equal(Png(70), shown.Image);
            Assert.True(server.RangeRequests > 0);

            Assert.False(layer.GetTileAsync(new TileInfo(0, 0, 2), (IRI.Maptor.Presentation.Wpf.IHttpProtocol)null!).GetAwaiter().GetResult().IsValid);

            Assert.False(Directory.Exists(cache) && Directory.EnumerateFiles(cache, "*", SearchOption.AllDirectories).Any());
        }
        finally
        {
            try { Directory.Delete(cache, recursive: true); } catch { }
        }
    });

    private static byte[] Png(byte shade)
    {
        var pixels = Enumerable.Repeat(shade, 4 * 4).ToArray();
        var bitmap = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Gray8, null, pixels, 4);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var stream = new MemoryStream();
        encoder.Save(stream);

        return stream.ToArray();
    }

    private static async Task<byte[]> Archive(params (int Z, int X, int Y, byte[] Bytes)[] tiles)
    {
        var writer = new PmTilesWriter();

        foreach (var tile in tiles)
            writer.AddTile(tile.Z, tile.X, tile.Y, tile.Bytes);

        return await writer.BuildAsync(new PmTilesWriterOptions { TileType = PmTilesTileType.RasterPng, TileCompression = PmTilesCompression.None });
    }

    /// <summary>A real HTTP server on localhost that answers range requests for one file, as IIS does.</summary>
    private sealed class LocalRangeServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private string _path = string.Empty;
        private byte[] _file = [];
        private int _rangeRequests;

        public LocalRangeServer()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            BaseUrl = $"http://localhost:{port}/";
            _listener.Prefixes.Add(BaseUrl);
            _listener.Start();

            _ = Task.Run(LoopAsync);
        }

        public string BaseUrl { get; }

        public int RangeRequests => Volatile.Read(ref _rangeRequests);

        public void Serve(string path, byte[] file)
        {
            _path = path;
            _file = file;
        }

        private async Task LoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;

                try { context = await _listener.GetContextAsync(); }
                catch { return; }

                using var response = context.Response;

                if (context.Request.Url!.AbsolutePath != _path)
                {
                    response.StatusCode = 404;
                    continue;
                }

                var range = context.Request.Headers["Range"]!["bytes=".Length..].Split('-');
                var from = long.Parse(range[0]);
                var to = Math.Min(long.Parse(range[1]), _file.Length - 1);

                Interlocked.Increment(ref _rangeRequests);

                response.StatusCode = 206;
                response.Headers["Content-Range"] = $"bytes {from}-{to}/{_file.Length}";
                response.Headers["ETag"] = "\"v1\"";
                response.ContentLength64 = to - from + 1;

                await response.OutputStream.WriteAsync(_file.AsMemory((int)from, (int)(to - from + 1)));
            }
        }

        public void Dispose()
        {
            try { _listener.Stop(); _listener.Close(); } catch { }
        }
    }
}
