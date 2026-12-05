using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.PmTiles;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.PmTilesBaseMap;

/// <summary>
/// A PMTiles archive as the base map (<see cref="PmTilesTileMapProvider"/>): a made-up archive written on load, read
/// from the disk or from a small web server on this computer with range requests, and a file of your own.
/// </summary>
public partial class PmTilesBaseMapSample : UserControl
{
    // zoom levels 0 to 4: 341 tiles, made in a second
    private const int MaxZoom = 4;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-gallery-pmtiles");

    private bool _initialized;
    private LocalRangeServer? _server;
    private int _colourScheme;

    public PmTilesBaseMapSample()
    {
        InitializeComponent();
    }

    private MapViewModelBase? Presenter => DataContext as MapViewModelBase;

    private string ArchiveFile => Path.Combine(_folder, "made-up-world.pmtiles");

    private string ServerFile => Path.Combine(_folder, "served", "made-up-world.pmtiles");

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        var presenter = new GalleryMapViewModel();

        presenter.InitializeSettings(
            ProxySettings.Default,
            BaseMapSettings.Default,
            new MapSettings { InitialExtent = BoundingBoxes.WebMercator_Europe },
            GeneralSettings.Default);

        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, presenter);

        DataContext = presenter;

        Directory.CreateDirectory(_folder);

        await File.WriteAllBytesAsync(ArchiveFile, await BuildArchiveAsync(_colourScheme));

        Show(PmTilesTileMapProvider.FromFile(ArchiveFile), "from the file " + ArchiveFile);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // the gallery may show the page again; the server is started again on demand
        _server?.Dispose();
        _server = null;
        swapButton.IsEnabled = false;
    }

    private void OnFromFile(object sender, RoutedEventArgs e)
    {
        Show(PmTilesTileMapProvider.FromFile(ArchiveFile), "from the file " + ArchiveFile);
    }

    private async void OnFromServer(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_server is null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ServerFile)!);

                await File.WriteAllBytesAsync(ServerFile, await BuildArchiveAsync(_colourScheme));

                _server = LocalRangeServer.Start(ServerFile);
            }

            Show(new PmTilesTileMapProvider("PMTiles", "made-up world (server)", _server.Address.ToString()),
                 "from " + _server.Address + " with range requests");

            swapButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            status.Text = "The local server could not start: " + ex.Message;
        }
    }

    private async void OnSwap(object sender, RoutedEventArgs e)
    {
        if (_server is null || Presenter is not { } presenter)
            return;

        _colourScheme = 1 - _colourScheme;

        // a new file in the place of the old one, as an administrator would copy it onto the server
        var bytes = await BuildArchiveAsync(_colourScheme);

        _server.Replace(bytes);

        // the next tile request is refused (the file changed), the archive is read again, and the tiles redrawn
        presenter.RefreshBaseMaps();

        status.Text = "The server's file was replaced: the map read the new one.";
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PMTiles archive (*.pmtiles)|*.pmtiles" };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            Show(PmTilesTileMapProvider.FromFile(dialog.FileName), "from " + dialog.FileName);
    }

    /// <summary>Offers the archive as a base map and selects it, in place of the one shown before.</summary>
    private void Show(PmTilesTileMapProvider provider, string where)
    {
        if (Presenter is not { } presenter)
            return;

        var others = presenter.MapProviders.Where(p => !p.Is(provider.FullName)).ToList();

        presenter.MapProviders = [.. others, provider];
        presenter.SelectedMapProvider = provider;

        status.Text = "Base map " + where + ".";
    }

    /// <summary>
    /// Writes a made-up raster archive: every tile of zoom 0 to <see cref="MaxZoom"/> as a coloured square with its
    /// z/x/y written on it. No real data: the grid itself is the picture.
    /// </summary>
    private static async Task<byte[]> BuildArchiveAsync(int colourScheme)
    {
        var writer = new PmTilesWriter();

        for (var z = 0; z <= MaxZoom; z++)
        {
            var count = 1 << z;

            for (var x = 0; x < count; x++)
                for (var y = 0; y < count; y++)
                    writer.AddTile(z, x, y, DrawTile(z, x, y, colourScheme));
        }

        return await writer.BuildAsync(new PmTilesWriterOptions
        {
            TileType = PmTilesTileType.RasterPng,
            TileCompression = PmTilesCompression.None,
            MetadataJson = "{\"name\":\"made-up world\",\"description\":\"Gallery sample: a labelled tile grid\"}",
        });
    }

    private static byte[] DrawTile(int z, int x, int y, int colourScheme)
    {
        const int size = 256;

        var hue = (x * 37 + y * 59 + z * 83) % 360;
        var fill = colourScheme == 0 ? FromHue(hue, 0.25, 0.92) : FromHue((hue + 180) % 360, 0.45, 0.75);

        var visual = new DrawingVisual();

        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(fill), new Pen(Brushes.SlateGray, 1), new Rect(0.5, 0.5, size - 1, size - 1));

            var text = new FormattedText($"{z}/{x}/{y}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 28, Brushes.DimGray, 1.0);

            dc.DrawText(text, new System.Windows.Point((size - text.Width) / 2, (size - text.Height) / 2));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var stream = new MemoryStream();
        encoder.Save(stream);

        return stream.ToArray();
    }

    private static Color FromHue(double hue, double saturation, double lightness)
    {
        // HSL to RGB
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var h = hue / 60;
        var x = c * (1 - Math.Abs(h % 2 - 1));
        var (r, g, b) = h switch { < 1 => (c, x, 0.0), < 2 => (x, c, 0.0), < 3 => (0.0, c, x), < 4 => (0.0, x, c), < 5 => (x, 0.0, c), _ => (c, 0.0, x) };
        var m = lightness - c / 2;

        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
