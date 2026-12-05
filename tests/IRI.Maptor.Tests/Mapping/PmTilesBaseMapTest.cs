using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Spatial.IO.PmTiles;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Tests.Common;
using IRI.Maptor.Tests.Spatial;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A PMTiles archive as a base map: the tile source, the provider and the base map layer reading through them.
/// Archives of small made-up PNG tiles, on the disk or behind a fake web server.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class PmTilesBaseMapTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-pmtiles-map-" + Guid.NewGuid().ToString("N"));

    public PmTilesBaseMapTest() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>A 4×4 PNG of one grey, so each tile is told apart by its colour.</summary>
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

    private async Task<string> ArchiveFile(params (int Z, int X, int Y, byte[] Bytes)[] tiles)
    {
        var file = Path.Combine(_folder, "world.pmtiles");

        await File.WriteAllBytesAsync(file, await Archive(tiles));

        return file;
    }

    // column 3, row 1 of zoom 2: TileInfo takes (row, column, zoom), PMTiles (zoom, x = column, y = row)
    private static readonly TileInfo _tile = new(1, 3, 2);

    [Fact]
    public async Task Source_GivesTheTileOfTheSameRowAndColumn_AndNullForAMissingOne()
    {
        var a = Png(10);
        var b = Png(200);

        using var source = new PmTilesTileSource(await ArchiveFile((2, 3, 1, a), (2, 1, 3, b)));

        Assert.Equal(a, await source.GetTileAsync(_tile));
        Assert.Equal(b, await source.GetTileAsync(new TileInfo(3, 1, 2)));
        Assert.Null(await source.GetTileAsync(new TileInfo(0, 0, 2)));
        Assert.Null(await source.GetTileAsync(new TileInfo(1, 3, 9)));               // past the archive's zoom levels

        Assert.Equal(PmTilesTileType.RasterPng, source.TileType);
        Assert.EndsWith("world.pmtiles", source.Description);

        source.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => source.GetTileAsync(_tile));
    }

    [Fact]
    public async Task Source_ReadsTheNewArchive_WhenTheFileOnTheServerWasSwapped()
    {
        var server = new PmTilesSourcesTest.RangeServer(await Archive((2, 3, 1, Png(10))), "\"v1\"");
        using var client = new HttpClient(server);

        using var source = new PmTilesTileSource("http://maps.local/world.pmtiles", client);

        Assert.Equal(Png(10), await source.GetTileAsync(_tile));

        server.Replace(await Archive((2, 3, 1, Png(99)), (0, 0, 0, Png(1))), "\"v2\"");

        // the old reader is refused (412), the archive is read again from the start
        Assert.Equal(Png(99), await source.GetTileAsync(_tile));
        Assert.Equal(Png(1), await source.GetTileAsync(new TileInfo(0, 0, 0)));

        // many tiles at once after a swap: one reopen serves them all
        server.Replace(await Archive((2, 3, 1, Png(50))), "\"v3\"");

        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => source.GetTileAsync(_tile))));

        Assert.All(results, r => Assert.Equal(Png(50), r));
    }

    [Fact]
    public async Task Provider_IsACustomBaseMap_ThatNeedsNoInternetAndNoCache()
    {
        var file = await ArchiveFile((2, 3, 1, Png(10)));

        using var provider = PmTilesTileMapProvider.FromFile(file);

        Assert.Equal(BaseMapType.Custom, provider.Type);
        Assert.Equal("PMTiles-world", provider.FullName);
        Assert.False(provider.AllowCache);
        Assert.NotNull(provider.TileSource);
        Assert.Null(provider.GetUrl(_tile));

        Assert.Equal(TileMapAccessMode.Internet, provider.Mode);
        Assert.False(provider.ShouldBeConnectedToInternet());

        // the access mode of the other base maps does not change where its tiles come from
        provider.ChangeMode(TileMapAccessMode.LocalNetwork, "http://maps.local", null);
        Assert.Null(provider.GetUrl(_tile));
        Assert.Equal(Png(10), await provider.TileSource!.GetTileAsync(_tile));

        Assert.Throws<ArgumentException>(() => new PmTilesTileMapProvider("Someone", "Map", " "));

        // the built-in base maps have no source of their own and still need the internet
        Assert.All(TileMapProviderFactory.GetAll(), p => Assert.Null(p.TileSource));
        Assert.True(TileMapProviderFactory.GetAll().First(p => p.Type == BaseMapType.OSM_OpenStreetMap).ShouldBeConnectedToInternet());

        // disposing the provider closes the archive
        provider.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => provider.TileSource!.GetTileAsync(_tile));
    }

    [Fact]
    public void Layer_DrawsTilesFromTheArchive_OfflineAndWithoutTheDiskCache() => WpfTestHost.Run(() =>
    {
        var file = ArchiveFile((2, 3, 1, Png(10)), (2, 0, 0, System.Text.Encoding.ASCII.GetBytes("not a picture"))).GetAwaiter().GetResult();
        var cache = Path.Combine(_folder, "cache");

        using var provider = new PmTilesTileMapProvider("Someone", "World", file);

        var layer = new TileServiceLayer(provider, 1) { IsOffline = true };
        layer.EnableCaching(cache);

        var shown = layer.GetTileAsync(_tile, (IRI.Maptor.Presentation.Wpf.IHttpProtocol)null!).GetAwaiter().GetResult();

        Assert.True(shown.IsValid);
        Assert.Equal(Png(10), shown.Image);

        // the archive is as quick as the cache: nothing is written there
        Assert.False(Directory.Exists(cache) && Directory.EnumerateFiles(cache, "*", SearchOption.AllDirectories).Any());

        // a missing tile and a tile that is not a picture stay blank
        Assert.False(layer.GetTileAsync(new TileInfo(2, 2, 2), (IRI.Maptor.Presentation.Wpf.IHttpProtocol)null!).GetAwaiter().GetResult().IsValid);
        Assert.False(layer.GetTileAsync(new TileInfo(0, 0, 2), (IRI.Maptor.Presentation.Wpf.IHttpProtocol)null!).GetAwaiter().GetResult().IsValid);

        // the older download path (with a web proxy) reads the archive too
        Assert.True(layer.GetTileAsync(_tile, (System.Net.WebProxy)null!).GetAwaiter().GetResult().IsValid);
    });
}
