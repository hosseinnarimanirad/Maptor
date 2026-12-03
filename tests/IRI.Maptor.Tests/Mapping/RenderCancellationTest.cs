using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Tests.Common;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What a cancelled render job stops: the drawing of a layer's picture and the download of a tile. And
/// that nothing changes for a caller that does not cancel.
/// </summary>
[Collection(WpfCollection.Name)]
public class RenderCancellationTest
{
    private const int Width = 300;

    private const int Height = 150;

    private static Feature<Point>[] Features()
        => [new(Geometry<Point>.Create(150, 75), new Dictionary<string, object> { ["name"] = "Lyon" })];

    private static LabelSymbolizer Labels()
    {
        var parameters = VisualParameters.CreateLabel(ScaleInterval.All, 16, Brushes.Black, new FontFamily("Tahoma"), geometry => geometry.GetCentroidPlusPoint(), false);

        parameters.LabelPlacement = LabelPlacementOptions.CreateFixed(0.5, 0.5);

        return new LabelSymbolizer(parameters, "name");
    }

    private static byte[] Pixels(ImageBrush? brush)
    {
        var pixels = new byte[Width * Height * 4];

        if (brush?.ImageSource is BitmapSource image)
            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, Width * 4, 0);

        return pixels;
    }

    private static CancellationToken Cancelled()
    {
        var source = new CancellationTokenSource();

        source.Cancel();

        return source.Token;
    }

    [Fact]
    public void GdiRender_WithATokenThatIsNotCancelled_IsThePictureItAlwaysWas()
    {
        WpfTestHost.Run(() =>
        {
            var plain = Pixels(new GdiBitmapRenderStrategy([Labels()]).Render(Features(), 1.0 / 1000, Width, Height));

            using var source = new CancellationTokenSource();

            var withToken = Pixels(new GdiBitmapRenderStrategy([Labels()]).Render(Features(), 1.0 / 1000, Width, Height, source.Token));

            Assert.Contains(plain, b => b != 0);
            Assert.Equal(plain, withToken);
        });
    }

    [Fact]
    public void GdiRender_Cancelled_GivesNoPicture()
    {
        WpfTestHost.Run(() =>
        {
            var strategy = new GdiBitmapRenderStrategy([Labels()]);

            Assert.Null(strategy.Render(Features(), 1.0 / 1000, Width, Height, Cancelled()));
            Assert.Null(strategy.AsGdiBitmap(Features(), 1.0 / 1000, Width, Height, Cancelled()));

            // and the strategy is as usable afterwards
            Assert.NotNull(strategy.Render(Features(), 1.0 / 1000, Width, Height));
        });
    }

    [Fact]
    public void AStrategyThatDoesNotLookAtTheTokenItself_StillGivesNoPictureWhenCancelled()
    {
        WpfTestHost.Run(() =>
        {
            RenderStrategy strategy = new DrawingVisualRenderStrategy([Labels()]);

            Assert.Null(strategy.Render(Features(), 1.0 / 1000, Width, Height, Cancelled()));
            Assert.NotNull(strategy.Render(Features(), 1.0 / 1000, Width, Height, CancellationToken.None));
        });
    }

    #region Tile download

    private sealed class FakeHttp : IHttpProtocol
    {
        public int WithoutToken;

        public int WithToken;

        public int GivenUp;

        public TaskCompletionSource<byte[]> Pending = new();

        public void ConfigHttpClient(ProxySettingsModel? model) { }

        public Task<byte[]> GetByteArrayAsync(string? requestUrl)
        {
            WithoutToken++;

            return Task.FromResult(Array.Empty<byte>());
        }

        public Task<byte[]> GetByteArrayAsync(Uri? requestUrl) => GetByteArrayAsync(requestUrl?.ToString());

        // as HttpClient: the request ends with a cancellation when its token is cancelled
        public Task<byte[]> GetByteArrayAsync(string? requestUrl, CancellationToken cancellationToken)
        {
            WithToken++;

            cancellationToken.Register(() =>
            {
                GivenUp++;

                Pending.TrySetCanceled(cancellationToken);
            });

            return Pending.Task;
        }

        public Task<byte[]> GetByteArrayAsync(Uri? requestUrl, CancellationToken cancellationToken) => GetByteArrayAsync(requestUrl?.ToString(), cancellationToken);
    }

    private static TileServiceLayer TileLayer() => new TileServiceLayer(TileMapProviderFactory.GetDefault().First(), 1);

    [Fact]
    public async Task TileDownload_Cancelled_IsGivenUp_AndSaysSo()
    {
        var http = new FakeHttp();

        using var source = new CancellationTokenSource();

        var download = TileLayer().GetTileAsync(new TileInfo(1, 1, 2), http, source.Token);

        Assert.Equal(1, http.WithToken);
        Assert.False(download.IsCompleted);

        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);

        Assert.Equal(1, http.GivenUp);
    }

    [Fact]
    public async Task TileDownload_ThatEndsInACancellationNobodyAskedFor_IsStillATileNotFound()
    {
        // a time-out of the http client arrives as a cancellation too, but not of our token
        var http = new FakeHttp();

        using var source = new CancellationTokenSource();

        var download = TileLayer().GetTileAsync(new TileInfo(1, 1, 2), http, source.Token);

        http.Pending.TrySetCanceled();

        var tile = await download;

        Assert.False(tile.IsValid);
    }

    [Fact]
    public async Task TileDownload_WithoutAToken_IsTheCallItAlwaysWas()
    {
        var http = new FakeHttp();

        var tile = await TileLayer().GetTileAsync(new TileInfo(1, 1, 2), http);

        Assert.Equal(1, http.WithoutToken);
        Assert.Equal(0, http.WithToken);
        Assert.False(tile.IsValid);
    }

    #endregion
}
