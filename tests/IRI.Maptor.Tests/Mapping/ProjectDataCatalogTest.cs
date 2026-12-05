using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models.Project;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Services.Project;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using Path = System.IO.Path;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What a .mtproj project keeps of the data catalog: a base map that was added from the catalog comes back, and a
/// feed comes back as a feed (also on a computer that has no copy of it). Made-up catalog and data; no network.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ProjectDataCatalogTest : IDisposable
{
    private const string Catalog = """
        [
          { "id": "relief", "title": "Relief", "publisher": "Someone", "category": "BaseMap", "mode": "Stream",
            "attribution": "(c) Relief makers",
            "tiles": { "url": "https://tiles.example.test/relief/{z}/{x}/{y}.png" } },
          { "id": "dark", "title": "Dark", "publisher": "CARTO", "category": "BaseMap", "mode": "Stream", "baseMap": "Carto_Dark" },
          { "id": "quakes", "title": "Quakes", "publisher": "Someone", "category": "Live", "mode": "Feed",
            "attribution": "Quake office",
            "downloads": [ { "id": "day", "title": { "en": "Past day" }, "url": "https://feed.example.test/day.geojson", "refreshMinutes": 5 } ] }
        ]
        """;

    private const string TwoQuakes = """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"mag":4.5},"geometry":{"type":"Point","coordinates":[10,50]}},{"type":"Feature","properties":{"mag":2.1},"geometry":{"type":"Point","coordinates":[-120,37]}}]}""";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-project-catalog-" + Guid.NewGuid().ToString("N"));

    public ProjectDataCatalogTest() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string ProjectFile => Path.Combine(_folder, "catalog.mtproj");

    private sealed class CatalogMap : MapViewModelBase
    {
        private readonly string _library;
        private readonly IReadOnlyList<DataCatalogEntry> _entries;

        public CatalogMap(string library, string catalog = Catalog)
        {
            _library = library;
            _entries = DataCatalog.Parse(catalog);

            InitializeSettings(null, null, null, null);

            Layers = new System.Collections.ObjectModel.ObservableCollection<ILayer>();

            RequestAddLayer = layer => Layers.Add(layer);
            RequestRemoveLayer = layer => Layers.Remove(layer);
            RequestClearLayer = (layer, remove, _, _) =>
            {
                if (remove)
                    Layers.Remove(layer);
            };
            RequestRefresh = _ => { };

            DrawingItemCommands = [];
        }

        /// <summary>How many times the feed was asked for.</summary>
        public int Requests { get; private set; }

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override IReadOnlyList<DataCatalogEntry> GetDataCatalogEntries() => _entries;

        protected override string GetDataLibraryFolder() => _library;

        protected override HttpClient CreateDownloadHttpClient() => new(new Server(this));

        private sealed class Server(CatalogMap map) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                map.Requests++;

                return Task.FromResult(new HttpResponseMessage(map.Status) { Content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(TwoQuakes)) });
            }
        }
    }

    private CatalogMap NewMap(string library = "library") => new(Path.Combine(_folder, library));

    private MapProjectLoadResult Open(CatalogMap map, MapProject project)
    {
        MapProjectLoadResult result = null!;

        PasteDataTest.Pump(async () => result = await new MapProjectService(map).ApplyAsync(project, ProjectFile));

        return result;
    }

    /// <summary>Saved and read back as the file would be, so the new fields are known to survive the file.</summary>
    private static MapProject ThroughJson(MapProject project) =>
        System.Text.Json.JsonSerializer.Deserialize<MapProject>(System.Text.Json.JsonSerializer.Serialize(project))!;

    [Fact]
    public void ABaseMapFromATileAddress_ComesBackWithTheProject() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        Assert.True(map.SelectCatalogBaseMap("relief"));
        Assert.Equal("Someone-Relief", map.SelectedMapProvider!.FullName);

        var project = new MapProjectService(map).BuildProject(ProjectFile);

        Assert.Equal("relief", project.BaseMapCatalogId);
        Assert.Equal("Someone-Relief", project.BaseMapFullName);

        // a new session: the base map is not among the offered ones
        var reopened = NewMap();

        Assert.DoesNotContain(reopened.MapProviders, p => p.Is("Someone-Relief"));

        var result = Open(reopened, ThroughJson(project));

        Assert.Empty(result.NotRestored);
        Assert.IsType<TemplateTileMapProvider>(reopened.SelectedMapProvider);
        Assert.Equal("Someone-Relief", reopened.SelectedMapProvider!.FullName);
        Assert.Single(reopened.MapProviders, p => p.Is("Someone-Relief"));

        // opening it once more does not offer the base map twice
        Open(reopened, project);
        Assert.Single(reopened.MapProviders, p => p.Is("Someone-Relief"));
    });

    [Fact]
    public void ABuiltInBaseMapAddedFromTheCatalog_ComesBackToo() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        Assert.True(map.SelectCatalogBaseMap("dark"));

        var project = new MapProjectService(map).BuildProject(ProjectFile);

        Assert.Equal("dark", project.BaseMapCatalogId);

        var reopened = NewMap();

        reopened.MapProviders = reopened.MapProviders.Where(p => p.Type != BaseMapType.Carto_Dark).ToList();

        Open(reopened, project);

        Assert.Equal(BaseMapType.Carto_Dark, reopened.SelectedMapProvider!.Type);
    });

    [Fact]
    public void ABaseMapTheCatalogDoesNotHave_LeavesTheBaseMapAsItIs() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        Assert.False(map.SelectCatalogBaseMap("gone"));
        Assert.False(map.SelectCatalogBaseMap(null));
        Assert.False(map.SelectCatalogBaseMap("quakes"));              // an entry, but not a base map

        var before = map.SelectedMapProvider;

        var result = Open(map, new MapProject { BaseMapFullName = "Nobody-Nothing", BaseMapCatalogId = "gone" });

        Assert.True(result.Succeeded);
        Assert.Equal(before, map.SelectedMapProvider);

        // a base map that is not the catalog's has no catalog id
        Assert.Null(map.GetCatalogIdOfBaseMap(null));
        Assert.Null(map.GetCatalogIdOfBaseMap(new TemplateTileMapProvider("Nobody", "Nothing", TileUrlTemplate.Parse("https://x.example.test/{z}/{x}/{y}"))));
    });

    [Fact]
    public void AFeed_ComesBackAsAFeed_WithItsNameAndState() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        var added = false;
        PasteDataTest.Pump(async () => added = await map.AddDataFeedFromCatalog("quakes", "day"));

        Assert.True(added);
        Assert.Equal(1, map.Requests);                                  // no copy yet: fetched once

        var layer = Assert.Single(PasteDataTest.Leaves(map));

        Assert.Equal("Quakes: Past day", layer.LayerName);
        Assert.IsType<GeoJsonFeedDataSource>(layer.DataSource);

        layer.Opacity = 0.4;

        var project = ThroughJson(new MapProjectService(map).BuildProject(ProjectFile));

        var entry = Assert.Single(project.ImportedLayers);

        Assert.Equal("quakes", entry.Feed!.EntryId);
        Assert.Equal("day", entry.Feed.DownloadId);

        // on the same computer: the copy in the library is used, nothing is fetched to open the project
        var reopened = NewMap();
        var result = Open(reopened, project);

        Assert.Empty(result.SkippedLayers);

        var restored = Assert.Single(PasteDataTest.Leaves(reopened));

        Assert.IsType<GeoJsonFeedDataSource>(restored.DataSource);
        Assert.Equal("Quakes: Past day", restored.LayerName);
        Assert.Equal(0.4, restored.Opacity);
        Assert.Equal(0, reopened.Requests);

        // and it is a feed again: saving the reopened map names the feed again
        Assert.NotNull(Assert.Single(new MapProjectService(reopened).BuildProject(ProjectFile).ImportedLayers).Feed);

        // on another computer, with no copy: fetched, then shown
        var elsewhere = NewMap("other-library");
        result = Open(elsewhere, project);

        Assert.Empty(result.SkippedLayers);
        Assert.Equal(1, elsewhere.Requests);
        Assert.Equal(2, ((GeoJsonFeedDataSource)Assert.Single(PasteDataTest.Leaves(elsewhere)).DataSource!).FeatureCount);
    });

    [Fact]
    public void TheCreditLine_NamesTheCatalogSourcesOnTheMap_AndFollowsTheMap() => WpfTestHost.Run(() =>
    {
        var map = NewMap();
        var raised = 0;

        map.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MapViewModelBase.MapAttribution))
                raised++;
        };

        // the test map starts with whatever base map the settings give; none of the made-up catalog's
        map.SelectedMapProvider = null;
        Assert.Equal(string.Empty, map.MapAttribution);
        Assert.False(map.HasMapAttribution);

        raised = 0;
        map.SelectCatalogBaseMap("relief");

        Assert.Equal("(c) Relief makers", map.MapAttribution);
        Assert.True(map.HasMapAttribution);
        Assert.True(raised > 0);

        raised = 0;
        PasteDataTest.Pump(() => map.AddDataFeedFromCatalog("quakes", "day"));
        PasteDataTest.Pump(() => map.AddDataFeedFromCatalog("quakes", "day"));

        // the base map first, then the layers; a source that is on the map twice is named once
        Assert.Equal("(c) Relief makers | Quake office", map.MapAttribution);
        Assert.True(raised > 0);

        // a base map with no credit text, and a file that is not from the catalog, add nothing
        map.SelectCatalogBaseMap("dark");

        var ownFile = Path.Combine(_folder, "own.geojson");
        File.WriteAllText(ownFile, TwoQuakes);
        PasteDataTest.Pump(() => map.AddGeoJson(ownFile, null, true, 4326));

        Assert.Equal(3, PasteDataTest.Leaves(map).Count);
        Assert.Equal("Quake office", map.MapAttribution);

        foreach (var layer in map.Layers.ToList())
            map.ClearLayer(layer);

        Assert.Equal(string.Empty, map.MapAttribution);
    });

    [Fact]
    public void TheLibrary_KnowsWhichEntryAFileBelongsTo()
    {
        var library = new LocalDataLibrary(Path.Combine(_folder, "library"));

        Assert.Equal("quakes", library.FindEntryIdOf(Path.Combine(_folder, "library", "quakes", "day", "day.geojson")));
        Assert.Equal("quakes", library.FindEntryIdOf(Path.Combine(_folder, "LIBRARY", "quakes", "day", "sub", "x.shp").Replace(Path.DirectorySeparatorChar, '/')));

        Assert.Null(library.FindEntryIdOf(Path.Combine(_folder, "elsewhere", "quakes", "day.geojson")));
        Assert.Null(library.FindEntryIdOf(Path.Combine(_folder, "library", "loose.geojson")));      // not inside an entry's folder
        Assert.Null(library.FindEntryIdOf(Path.Combine(_folder, "library", "..", "quakes", "x")));
        Assert.Null(library.FindEntryIdOf(null));
        Assert.Null(library.FindEntryIdOf("  "));

        Assert.Equal("A | B", DataCatalogAttribution.Build(new[]
        {
            new DataCatalogEntry { Attribution = " A " }, null, new DataCatalogEntry { Attribution = "B" },
            new DataCatalogEntry { Attribution = "a" }, new DataCatalogEntry { Attribution = "" },
        }));
    }

    [Fact]
    public void AFeedThatCannotComeBackAsAFeed_ComesBackAsItsLastCopy_OrIsReported() => WpfTestHost.Run(() =>
    {
        var map = NewMap();

        PasteDataTest.Pump(() => map.AddDataFeedFromCatalog("quakes", "day"));

        var project = new MapProjectService(map).BuildProject(ProjectFile);

        // the application's catalog no longer has the feed, the copy is still on the disk: an ordinary layer
        var withoutFeed = new CatalogMap(Path.Combine(_folder, "library"), "[]");
        var result = Open(withoutFeed, project);

        Assert.Empty(result.SkippedLayers);
        Assert.IsNotType<GeoJsonFeedDataSource>(Assert.Single(PasteDataTest.Leaves(withoutFeed)).DataSource);
        Assert.Equal(0, withoutFeed.Requests);

        // no copy and no network: reported, and the rest of the project is still opened
        var offline = NewMap("empty-library");
        offline.Status = HttpStatusCode.ServiceUnavailable;

        File.Delete(((IRI.Maptor.Core.Persistence.Model.FileLocation)project.ImportedLayers[0].Location!).Path);

        result = Open(offline, project);

        Assert.True(result.Succeeded);
        Assert.Single(result.SkippedLayers);
        Assert.Empty(PasteDataTest.Leaves(offline));

        // a file that is not a feed has no feed reference
        Assert.Null(map.GetCatalogFeedOf(null));
    });
}
