using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Import;
using IRI.Maptor.Core.Persistence.Model;
using IRI.Maptor.Core.Persistence.RasterDataSources;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.IO.PmTiles;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Presentation.Wpf.Services.Project;
using IRI.Maptor.Tests.Common;

using Path = System.IO.Path;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A .pmtiles file opened as a layer: the data source reads the tiles of a view, the import and the projects
/// know the format, and an archive of vector tiles is refused. Generated archives only.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class PmTilesLayerTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-pmtiles-layer-" + Guid.NewGuid().ToString("N"));

    public PmTilesLayerTest() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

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

    /// <summary>Every tile of zooms 0-2 in PNG, each a grey of its own (10 + its index).</summary>
    private async Task<string> RasterArchive(string? metadataJson = """{"name":"Test grid"}""")
    {
        var writer = new PmTilesWriter();
        byte shade = 10;

        for (var z = 0; z <= 2; z++)
            for (var x = 0; x < 1 << z; x++)
                for (var y = 0; y < 1 << z; y++)
                    writer.AddTile(z, x, y, Png(shade++));

        var file = Path.Combine(_folder, "grid.pmtiles");

        await File.WriteAllBytesAsync(file, await writer.BuildAsync(new PmTilesWriterOptions
        {
            TileType = PmTilesTileType.RasterPng,
            TileCompression = PmTilesCompression.None,
            MetadataJson = metadataJson,
        }));

        return file;
    }

    private async Task<string> VectorArchive()
    {
        var writer = new PmTilesWriter();
        writer.AddTile(0, 0, 0, new byte[] { 1, 2, 3 });

        var file = Path.Combine(_folder, "vector.pmtiles");

        await File.WriteAllBytesAsync(file, await writer.BuildAsync(new PmTilesWriterOptions { TileType = PmTilesTileType.VectorMvt }));

        return file;
    }

    private static readonly BoundingBox _world = new(-180, -85, 180, 85);

    // the map scale of each zoom level, as the map computes it
    private static double ScaleOf(int zoom) => WebMercatorUtility.GetGoogleMapScale(zoom);

    [Fact]
    public async Task DataSource_ReadsNameKindAndExtent_FromTheArchive()
    {
        using var source = await PmTilesDataSource.OpenAsync(await RasterArchive());

        Assert.Equal("Test grid", source.Name);
        Assert.Equal(DataSourceKind.PMTiles, source.DataSourceKind);
        Assert.Equal(PmTilesTileType.RasterPng, source.TileType);
        Assert.Equal((0, 2), (source.MinZoom, source.MaxZoom));
        Assert.Equal(Path.Combine(_folder, "grid.pmtiles"), ((FileLocation)source.Location!).Path);
        Assert.Equal(SridHelper.WebMercator, source.Srid);
        Assert.False(source.WebMercatorExtent.IsNaN());
    }

    [Fact]
    public async Task DataSource_WithoutAName_IsCalledAfterItsFile()
    {
        using var source = await PmTilesDataSource.OpenAsync(await RasterArchive(metadataJson: null));

        Assert.Equal("grid", source.Name);
    }

    [Fact]
    public async Task DataSource_RefusesAnArchiveOfVectorTiles()
    {
        await Assert.ThrowsAsync<MaptorVectorPmTilesNotSupportedException>(async () => await PmTilesDataSource.OpenAsync(await VectorArchive()));
    }

    [Fact]
    public async Task DataSource_GivesTheTilesOfTheView_AtTheZoomOfTheScale_KeptInsideTheArchivesZooms()
    {
        using var source = await PmTilesDataSource.OpenAsync(await RasterArchive());

        // zoom 1: four tiles cover the world
        var tiles = await source.GetTilesAsync(_world, ScaleOf(1));
        Assert.Equal(4, tiles.Count);

        // a tile lands where its zoom, row and column say: column 1, row 0 of zoom 1 is the north-east quarter
        var northEast = tiles.Single(t => t.GeodeticWgs84BoundingBox.XMin >= 0 && t.GeodeticWgs84BoundingBox.YMin >= 0);
        Assert.Equal(WebMercatorUtility.GetWgs84ImageBoundingBox(0, 1, 1).XMax, northEast.GeodeticWgs84BoundingBox.XMax, 6);
        Assert.Equal(Png(10 + 1 + 2), northEast.Image); // zoom 0 has 1 tile; then x = 1, y = 0 is the third of zoom 1

        // past the archive's last zoom the last one is used
        Assert.Equal(16, (await source.GetTilesAsync(_world, ScaleOf(9))).Count);

        // a view the archive does not cover gives nothing
        var addresses = source.GetTileAddresses(new BoundingBox(10, 10, 11, 11), ScaleOf(2));
        Assert.All(addresses, a => Assert.Equal(2, a.Zoom));
        Assert.Single(addresses);
    }

    [Fact]
    public async Task DataSource_ReadsNothing_WhenAViewWouldNeedTooManyTiles()
    {
        var writer = new PmTilesWriter();
        writer.AddTile(12, 0, 0, Png(1));

        var file = Path.Combine(_folder, "deep.pmtiles");
        await File.WriteAllBytesAsync(file, await writer.BuildAsync(new PmTilesWriterOptions
        {
            TileType = PmTilesTileType.RasterPng,
            TileCompression = PmTilesCompression.None,
            BoundsOverride = new PmTilesBounds(new PmTilesPosition(-180_0000000, -85_0000000), new PmTilesPosition(180_0000000, 85_0000000)),
        }));

        using var source = await PmTilesDataSource.OpenAsync(file);

        // the whole world at zoom 12 (the archive's only zoom)
        Assert.Empty(source.GetTileAddresses(_world, ScaleOf(2)));
    }

    [Fact]
    public void Import_KnowsTheFormat_AndAddsItWithoutTheOptionsDialog()
    {
        Assert.Equal(DataSourceKind.PMTiles, ImportFormatDetector.DetectFromFile(Path.Combine(_folder, "any.PMTiles")));
        Assert.Contains(DataSourceKind.PMTiles, ImportFormatDetector.FileKinds);
        Assert.True(ImportFormatDetector.CanAddWithoutOptions(DataSourceKind.PMTiles, null));
        Assert.Contains("*.pmtiles", ImportFormatDetector.GetFileDialogFilter("All"));
    }

    [Fact]
    public void AddData_PutsTheArchiveOnTheMapAsAGroupedRasterLayer_ThatDraws() => WpfTestHost.Run(() =>
    {
        var file = RasterArchive().GetAwaiter().GetResult();

        var map = NewMap();

        PasteDataTest.Pump(() => map.AddDataFromFile(file, null!));

        var layer = Assert.IsType<RasterLayer>(Assert.Single(PasteDataTest.Leaves(map)));
        Assert.Equal("Test grid", layer.LayerName);
        Assert.IsType<PmTilesDataSource>(layer.DataSource);
        Assert.Empty(Recorder(map).Errors);

        // the layer draws the tiles of the view
        List<System.Windows.Shapes.Path>? paths = null;
        PasteDataTest.Pump(async () => paths = await layer.ParseToPath(
            _world.Transform(MapProjects.GeodeticWgs84ToWebMercator),
            box => new RectangleGeometry(new System.Windows.Rect(box.XMin, box.YMin, box.Width, box.Height)),
            ScaleOf(1),
            1));

        Assert.Equal(4, paths!.Count);
    });

    [Fact]
    public void AddData_RefusesAVectorArchive_WithItsOwnMessage() => WpfTestHost.Run(() =>
    {
        var file = VectorArchive().GetAwaiter().GetResult();

        var map = NewMap();

        PasteDataTest.Pump(() => map.AddDataFromFile(file, null!));

        Assert.Empty(map.Layers);
        Assert.Equal(typeof(MaptorVectorPmTilesNotSupportedException), Assert.Single(Recorder(map).Errors));
    });

    [Fact]
    public void AProject_SavesTheArchive_AndOpensItAgain() => WpfTestHost.Run(() =>
    {
        var file = RasterArchive().GetAwaiter().GetResult();
        var projectFile = Path.Combine(_folder, "grid.mtproj");

        var map = NewMap();
        PasteDataTest.Pump(() => map.AddPmTiles(file));

        var project = new MapProjectService(map).BuildProject(projectFile);

        var entry = Assert.Single(project.ImportedLayers);
        Assert.Equal(DataSourceKind.PMTiles, entry.Kind);

        var reopened = NewMap();
        PasteDataTest.Pump(async () => await new MapProjectService(reopened).ApplyAsync(project, projectFile));

        var layer = Assert.IsType<RasterLayer>(Assert.Single(PasteDataTest.Leaves(reopened)));
        Assert.IsType<PmTilesDataSource>(layer.DataSource);
    });

    private static PasteDataTest.TestMap NewMap()
        => new() { DialogService = DispatchProxy.Create<IDialogService, AddDataFromFileTest.DialogRecorder>(), DrawingItemCommands = [] };

    private static AddDataFromFileTest.DialogRecorder Recorder(PasteDataTest.TestMap map) => (AddDataFromFileTest.DialogRecorder)(object)map.DialogService;
}
