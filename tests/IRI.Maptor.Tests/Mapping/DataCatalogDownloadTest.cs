using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Wpf.Models.DataCatalog;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Downloading catalog files and keeping them on the disk: <see cref="FileDownloader"/>, <see cref="LocalDataLibrary"/>
/// and the dialog's download rows (<see cref="DataCatalogDownloadItem"/>). No network: the "server" is a message
/// handler that answers from memory, and the files are made here.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class DataCatalogDownloadTest : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "maptor-catalog-" + Guid.NewGuid().ToString("N"));

    private readonly DataCatalogEntry _entry = new() { Id = "sample", Title = "Sample" };

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static DataCatalogDownload ZipDownload(string open = "towns.geojson") => new()
    {
        Id = "towns",
        Url = "https://example.test/files/towns.zip",
        Open = open,
        Title = { ["en"] = "Towns", ["fa"] = "شهرها" },
        SizeMb = 0.5,
    };

    private static DataCatalogDownload PlainDownload() => new() { Id = "lakes", Url = "https://example.test/files/lakes.geojson" };

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        using var memory = new MemoryStream();

        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return memory.ToArray();
    }

    private string Incoming(byte[] bytes, string name)
    {
        Directory.CreateDirectory(_root);

        var file = Path.Combine(_root, name);
        File.WriteAllBytes(file, bytes);

        return file;
    }

    // ---- FileDownloader ----

    [Fact]
    public async Task Downloader_WritesTheFile_AndReportsProgress()
    {
        var bytes = Enumerable.Range(0, 3_000_000).Select(i => (byte)i).ToArray();
        var target = Path.Combine(_root, "a", "file.bin");
        var reports = new List<FileDownloadProgress>();

        await new FileDownloader(new HttpClient(new FakeServer(bytes)))
            .DownloadAsync("https://example.test/file.bin", target, new Immediate(reports.Add));

        Assert.Equal(bytes, File.ReadAllBytes(target));
        Assert.False(File.Exists(target + ".part"));
        Assert.Equal(3_000_000, reports[^1].BytesReceived);
        Assert.Equal(1.0, reports[^1].Fraction);
        Assert.True(reports.Count >= 3);
    }

    [Theory]
    [InlineData("http://example.test/file.bin")]
    [InlineData("file:///c:/file.bin")]
    [InlineData("files/file.bin")]
    public async Task Downloader_RefusesAnythingButHttps(string url)
    {
        var downloader = new FileDownloader(new HttpClient(new FakeServer(new byte[10])));

        await Assert.ThrowsAsync<ArgumentException>(() => downloader.DownloadAsync(url, Path.Combine(_root, "file.bin")));

        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Downloader_LeavesNothingBehind_WhenTheServerRefuses_OrTheFileIsTooLarge_OrItIsCancelled()
    {
        var target = Path.Combine(_root, "file.bin");

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new FileDownloader(new HttpClient(new FakeServer(new byte[10], HttpStatusCode.NotFound))).DownloadAsync("https://example.test/x", target));

        // with the size in the header, and without it
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new FileDownloader(new HttpClient(new FakeServer(new byte[5000]))).DownloadAsync("https://example.test/x", target, maxBytes: 1000));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new FileDownloader(new HttpClient(new FakeServer(new byte[5000], sendLength: false))).DownloadAsync("https://example.test/x", target, maxBytes: 1000));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new FileDownloader(new HttpClient(new FakeServer(new byte[5000]))).DownloadAsync("https://example.test/x", target, cancellationToken: cancelled.Token));

        Assert.False(File.Exists(target));
        Assert.False(File.Exists(target + ".part"));
    }

    // ---- LocalDataLibrary ----

    [Fact]
    public void Library_UnpacksAZip_FindsIt_AndRemovesIt()
    {
        var library = new LocalDataLibrary(_root);
        var download = ZipDownload();

        Assert.Null(library.Find(_entry, download));

        var incoming = library.GetIncomingFile(_entry, download);
        Directory.CreateDirectory(Path.GetDirectoryName(incoming)!);
        File.WriteAllBytes(incoming, Zip(("towns.geojson", "{}"), ("docs/readme.txt", "hello")));

        var added = library.Add(_entry, download, incoming);

        Assert.True(File.Exists(added.Path));
        Assert.Equal("towns.geojson", Path.GetFileName(added.Path));
        Assert.StartsWith(_root, added.Path);
        Assert.False(File.Exists(incoming));
        Assert.True((DateTime.UtcNow - added.DownloadedOnUtc).TotalMinutes < 1);

        var found = library.Find(_entry, download);

        Assert.Equal(added.Path, found!.Path);
        Assert.Equal(DateTimeKind.Utc, found.DownloadedOnUtc.Kind);

        library.Remove(_entry, download);

        Assert.Null(library.Find(_entry, download));
        Assert.False(File.Exists(added.Path));
    }

    [Fact]
    public void Library_KeepsAPlainFileAsItIs()
    {
        var library = new LocalDataLibrary(_root);

        var added = library.Add(_entry, PlainDownload(), Incoming(new byte[] { 1, 2, 3 }, "x.incoming"));

        Assert.Equal("lakes.geojson", Path.GetFileName(added.Path));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(added.Path));
        Assert.Equal(added.Path, library.Find(_entry, PlainDownload())!.Path);
    }

    [Fact]
    public void Library_RefusesAZipThatWritesOutsideItsFolder_AndKeepsNothingOfIt()
    {
        var library = new LocalDataLibrary(Path.Combine(_root, "library"));
        var download = ZipDownload();

        var incoming = Incoming(Zip(("towns.geojson", "{}"), ("../../escaped.txt", "out")), "evil.zip");

        Assert.Throws<InvalidDataException>(() => library.Add(_entry, download, incoming));

        Assert.Null(library.Find(_entry, download));
        Assert.False(File.Exists(Path.Combine(_root, "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(_root, "library", "escaped.txt")));
        Assert.False(File.Exists(incoming));
    }

    [Fact]
    public void Library_RefusesAZipWithoutTheFileToOpen_AndAnOpenPathOutsideTheFolder()
    {
        var library = new LocalDataLibrary(_root);

        Assert.Throws<InvalidDataException>(() => library.Add(_entry, ZipDownload(), Incoming(Zip(("other.geojson", "{}")), "a.zip")));
        Assert.Throws<InvalidDataException>(() => library.Add(_entry, ZipDownload(open: ""), Incoming(Zip(("towns.geojson", "{}")), "b.zip")));
        Assert.Throws<InvalidDataException>(() => library.Add(_entry, ZipDownload(open: @"..\..\towns.geojson"), Incoming(Zip(("towns.geojson", "{}")), "c.zip")));

        Assert.Null(library.Find(_entry, ZipDownload()));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData("c:")]
    [InlineData("")]
    public void Library_RefusesIdsThatAreNotPlainNames(string id)
    {
        var library = new LocalDataLibrary(_root);

        Assert.Throws<InvalidDataException>(() => library.Find(new DataCatalogEntry { Id = id }, PlainDownload()));
        Assert.Throws<InvalidDataException>(() => library.GetIncomingFile(_entry, new DataCatalogDownload { Id = id, Url = "https://example.test/a.zip" }));
    }

    // ---- the dialog's download rows ----

    [Fact]
    public async Task Row_Downloads_ThenOffersAddToMap_ThenDeletes()
    {
        var library = new LocalDataLibrary(_root);
        var download = ZipDownload();
        DataCatalogDownloadItem? asked = null;

        var row = new DataCatalogDownloadItem(_entry, download, library,
            new FileDownloader(new HttpClient(new FakeServer(Zip(("towns.geojson", "{}"))))), r => asked = r);

        Assert.True(row.CanDownload);
        Assert.False(row.AddToMapCommand.CanExecute(null));
        Assert.Equal("0.5 MB", row.StatusText);

        await row.DownloadAsync();

        Assert.Null(row.Error);
        Assert.True(row.IsDownloaded);
        Assert.False(row.IsDownloading);
        Assert.False(row.DownloadCommand.CanExecute(null));
        Assert.True(File.Exists(row.LocalFile!.Path));
        Assert.NotEqual("0.5 MB", row.StatusText);

        row.AddToMapCommand.Execute(null);
        Assert.Same(row, asked);

        // a new row for the same file starts as downloaded: the library remembers
        Assert.True(new DataCatalogDownloadItem(_entry, download, library, new FileDownloader(new HttpClient(new FakeServer(Array.Empty<byte>()))), _ => { }).IsDownloaded);

        row.DeleteCommand.Execute(null);

        Assert.False(row.IsDownloaded);
        Assert.True(row.CanDownload);
        Assert.Null(library.Find(_entry, download));
    }

    [Fact]
    public async Task Row_ShowsTheError_WhenTheDownloadFails_AndCanTryAgain()
    {
        var row = new DataCatalogDownloadItem(_entry, ZipDownload(), new LocalDataLibrary(_root),
            new FileDownloader(new HttpClient(new FakeServer(new byte[10], HttpStatusCode.ServiceUnavailable))), _ => { });

        await row.DownloadAsync();

        Assert.NotNull(row.Error);
        Assert.Equal(row.Error, row.StatusText);
        Assert.False(row.IsDownloaded);
        Assert.True(row.CanDownload);

        // a file that is not a zip archive although its address says so
        var notZip = new DataCatalogDownloadItem(_entry, ZipDownload(), new LocalDataLibrary(_root),
            new FileDownloader(new HttpClient(new FakeServer(new byte[] { 1, 2, 3 }))), _ => { });

        await notZip.DownloadAsync();

        Assert.NotNull(notZip.Error);
        Assert.False(notZip.IsDownloaded);
    }

    [Fact]
    public async Task Dialog_ReturnsTheDownloadedFile_AndOffersNoDownloadWithoutALibrary()
    {
        var entries = DataCatalog.Parse("""
            [ { "id": "sample", "title": "Sample", "downloads": [
                  { "id": "towns", "title": { "en": "Towns" }, "url": "https://example.test/towns.zip", "open": "towns.geojson", "sizeMb": 0.5 } ] },
              { "id": "other", "title": "Other" } ]
            """);

        Assert.Empty(new DataCatalogDialogViewModel(entries).Items[0].Downloads);

        var dialog = new DataCatalogDialogViewModel(entries, new LocalDataLibrary(_root),
            new FileDownloader(new HttpClient(new FakeServer(Zip(("towns.geojson", "{}"))))));

        var sample = dialog.Items[0];
        var row = sample.Downloads.Single();

        Assert.True(sample.IsUsableFromHere);
        Assert.False(dialog.Items[1].IsUsableFromHere);
        Assert.Equal("Towns", row.Title);

        dialog.SelectedItem = sample;
        Assert.False(dialog.ShowsNotYetHint);
        Assert.False(dialog.AddToMapCommand.CanExecute(null));              // the footer's button is for base maps

        await row.DownloadAsync();
        row.AddToMapCommand.Execute(null);

        Assert.True(dialog.DialogResult);
        Assert.Equal("sample", dialog.Result!.Entry.Id);
        Assert.Equal(row.LocalFile!.Path, dialog.Result.FilePath);
    }

    [Fact]
    public void BuiltInCatalog_DownloadsAreWellFormed()
    {
        var library = new LocalDataLibrary(_root);
        var downloads = DataCatalog.LoadBuiltIn().SelectMany(e => e.Downloads.Select(d => (Entry: e, Download: d))).ToList();

        Assert.NotEmpty(downloads);

        foreach (var (entry, download) in downloads)
        {
            Assert.StartsWith("https://", download.Url);
            Assert.False(string.IsNullOrWhiteSpace(download.Title["en"]), download.Id);
            Assert.False(string.IsNullOrWhiteSpace(download.Title["fa"]), download.Id);
            // a feed's size changes all the time, so it gives its refresh interval instead
            Assert.True(download.IsFeed ? download.Url.EndsWith(".geojson") : download.SizeMb > 0, download.Id);

            // the ids are usable as folder names, and a zip names its file
            Assert.Null(library.Find(entry, download));
            Assert.Equal(download.Url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), download.Open.Length > 0);
        }

        Assert.All(downloads.GroupBy(d => d.Entry.Id), g => Assert.Equal(g.Count(), g.Select(d => d.Download.Id).Distinct().Count()));
    }

    /// <summary>
    /// The real thing, over the network: every download of the built-in catalog arrives, is taken into a library,
    /// and, when it is a shapefile, is read by the shapefile reader. Runs only with <c>MAPTOR_NETWORK_TEST=1</c>
    /// (about 35 MB); otherwise it returns at once.
    /// </summary>
    [Fact]
    public async Task BuiltInCatalog_EveryDownload_ArrivesAndOpens()
    {
        if (Environment.GetEnvironmentVariable("MAPTOR_NETWORK_TEST") != "1")
            return;

        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Maptor-DataCatalog/1.0");

        var library = new LocalDataLibrary(_root);

        foreach (var entry in DataCatalog.LoadBuiltIn())
        {
            foreach (var download in entry.Downloads)
            {
                var row = new DataCatalogDownloadItem(entry, download, library, new FileDownloader(client), _ => { });

                await row.DownloadAsync();

                Assert.True(row.Error is null, $"{entry.Id}/{download.Id}: {row.Error}");
                Assert.True(new FileInfo(row.LocalFile!.Path).Length > 1000, download.Id);

                if (download.IsFeed)
                {
                    var feed = await IRI.Maptor.Core.Persistence.DataSources.GeoJsonFeedDataSource.CreateFromFileAsync(row.LocalFile.Path);

                    await feed.ReloadAsync();

                    Assert.True(feed.FeatureCount >= 0, download.Id);

                    continue;
                }

                if (!row.LocalFile.Path.EndsWith(".shp", StringComparison.OrdinalIgnoreCase))
                    continue;

                var source = IRI.Maptor.Core.Persistence.DataSources.ShapefileDataSourceFactory.CreateLazy(row.LocalFile.Path, null, null);

                var failure = await Record.ExceptionAsync(() => source.LoadAsync());

                Assert.True(failure is null, $"{entry.Id}/{download.Id}: {failure?.Message}");
            }
        }
    }

    // ---- feeds ----

    private static string Quakes(params (double Lon, double Lat, double Mag)[] quakes) =>
        "{\"type\":\"FeatureCollection\",\"features\":[" +
        string.Join(",", quakes.Select(q => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{{\"type\":\"Feature\",\"properties\":{{\"mag\":{q.Mag}}},\"geometry\":{{\"type\":\"Point\",\"coordinates\":[{q.Lon},{q.Lat}]}}}}"))) +
        "]}";

    private static DataCatalogDownload Feed() => new()
    {
        Id = "quakes",
        Url = "https://example.test/feed/quakes.geojson",
        RefreshMinutes = 5,
        Title = { ["en"] = "Earthquakes" },
    };

    private string FeedFile(string json)
    {
        Directory.CreateDirectory(_root);

        var file = Path.Combine(_root, "feed.geojson");
        File.WriteAllText(file, json);

        return file;
    }

    [Fact]
    public async Task FeedSource_ReadsTheFileAgain_AndAcceptsAnEmptyCopy()
    {
        var file = FeedFile(Quakes((10, 50, 4.5), (-120, 37, 2.1)));

        var source = await IRI.Maptor.Core.Persistence.DataSources.GeoJsonFeedDataSource.CreateFromFileAsync(file);

        Assert.Equal(2, source.FeatureCount);
        Assert.Contains(source.Fields, f => f.Name == "mag");

        // longitude first, WGS 84, shown in web Mercator: 10° east is about 1 113 195 m
        var all = await source.GetAsFeatureSetAsync(source.WebMercatorExtent);
        Assert.Contains(all.Features, f => Math.Abs(f.TheGeometry.AsPoint().X - 1113194.9) < 1);

        File.WriteAllText(file, Quakes((10, 50, 4.5), (-120, 37, 2.1), (140, 36, 6.0)));
        await source.ReloadAsync();
        Assert.Equal(3, source.FeatureCount);

        File.WriteAllText(file, Quakes());
        await source.ReloadAsync();
        Assert.Equal(0, source.FeatureCount);
        Assert.Contains(source.Fields, f => f.Name == "mag");               // the layer's columns stay

        // a copy that is not GeoJSON leaves the features as they were
        File.WriteAllText(file, Quakes((10, 50, 4.5)));
        await source.ReloadAsync();
        File.WriteAllText(file, "<html>service unavailable</html>");
        await Assert.ThrowsAnyAsync<Exception>(() => source.ReloadAsync());
        Assert.Equal(1, source.FeatureCount);

        // and a feed that is empty when it is first opened
        var empty = await IRI.Maptor.Core.Persistence.DataSources.GeoJsonFeedDataSource.CreateFromFileAsync(FeedFile(Quakes()));
        Assert.Equal(0, empty.FeatureCount);
    }

    [Fact]
    public async Task Refresher_FetchesTheFeed_ReloadsTheSource_AndRedraws()
    {
        var library = new LocalDataLibrary(Path.Combine(_root, "library"));
        var source = await IRI.Maptor.Core.Persistence.DataSources.GeoJsonFeedDataSource.CreateFromFileAsync(FeedFile(Quakes((10, 50, 4.5))));
        var server = new FakeServer(System.Text.Encoding.UTF8.GetBytes(Quakes((10, 50, 4.5), (-120, 37, 2.1), (140, 36, 6.0))), sendLength: false);
        var redraws = 0;
        var raised = 0;

        // the source reads the library's copy from now on, as on the map
        var refresher = new IRI.Maptor.Presentation.Wpf.Services.DataFeedRefresher(
            source, _entry, Feed(), library, new HttpClient(server), isOnMap: () => true, redraw: () => redraws++);

        refresher.Refreshed += (_, _) => raised++;

        await refresher.RefreshAsync();

        // the library has the new copy, but this source was made from another file: it shows what its own file holds
        Assert.Null(refresher.LastError);
        Assert.Equal(1, redraws);
        Assert.Equal(1, raised);
        Assert.NotNull(refresher.LastRefreshedUtc);
        Assert.NotNull(library.Find(_entry, Feed()));

        // made from the library's copy, the source follows the feed
        var onMap = await IRI.Maptor.Core.Persistence.DataSources.GeoJsonFeedDataSource.CreateFromFileAsync(library.Find(_entry, Feed())!.Path);
        Assert.Equal(3, onMap.FeatureCount);

        var changing = new FakeServer(System.Text.Encoding.UTF8.GetBytes(Quakes((10, 50, 4.5))));
        var second = new IRI.Maptor.Presentation.Wpf.Services.DataFeedRefresher(
            onMap, _entry, Feed(), library, new HttpClient(changing), isOnMap: () => true, redraw: () => redraws++);

        await second.RefreshAsync();

        Assert.Null(second.LastError);
        Assert.Equal(1, onMap.FeatureCount);
        Assert.Equal(2, redraws);
    }

    [Fact]
    public async Task Refresher_KeepsWhatTheLayerShows_WhenTheRefreshFails_AndStopsWhenTheLayerIsGone()
    {
        var library = new LocalDataLibrary(Path.Combine(_root, "library"));

        // a first good copy in the library, and a source on it
        var first = new DataCatalogDownloadItem(_entry, Feed(), library,
            new FileDownloader(new HttpClient(new FakeServer(System.Text.Encoding.UTF8.GetBytes(Quakes((10, 50, 4.5), (20, 40, 3.0)))))), _ => { });

        await first.DownloadAsync();

        var source = await IRI.Maptor.Core.Persistence.DataSources.GeoJsonFeedDataSource.CreateFromFileAsync(first.LocalFile!.Path);
        var redraws = 0;
        var onMap = true;

        var refresher = new IRI.Maptor.Presentation.Wpf.Services.DataFeedRefresher(
            source, _entry, Feed(), library, new HttpClient(new FakeServer(new byte[10], HttpStatusCode.ServiceUnavailable)),
            isOnMap: () => onMap, redraw: () => redraws++);

        await refresher.RefreshAsync();

        Assert.NotNull(refresher.LastError);
        Assert.Equal(2, source.FeatureCount);
        Assert.Equal(0, redraws);
        Assert.NotNull(library.Find(_entry, Feed()));                       // the earlier copy is still there
        Assert.False(refresher.IsDisposed);

        onMap = false;

        await refresher.RefreshAsync();

        Assert.True(refresher.IsDisposed);
        Assert.Equal(0, redraws);

        // a download that is not a feed cannot have a refresher
        Assert.Throws<ArgumentException>(() => new IRI.Maptor.Presentation.Wpf.Services.DataFeedRefresher(
            source, _entry, PlainDownload(), library, new HttpClient(), () => true, () => { }));
    }

    [Fact]
    public void Row_OfAFeed_SaysHowOftenItIsRefreshed()
    {
        var row = new DataCatalogDownloadItem(_entry, Feed(), new LocalDataLibrary(_root),
            new FileDownloader(new HttpClient(new FakeServer(Array.Empty<byte>()))), _ => { });

        Assert.Contains("5", row.StatusText);
        Assert.DoesNotContain("dialog_dataCatalog", row.StatusText);
    }

    /// <summary>Answers every request with the same bytes and status, from memory.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        private readonly byte[] _bytes;
        private readonly HttpStatusCode _status;
        private readonly bool _sendLength;

        public FakeServer(byte[] bytes, HttpStatusCode status = HttpStatusCode.OK, bool sendLength = true)
        {
            _bytes = bytes;
            _status = status;
            _sendLength = sendLength;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HttpContent content = _sendLength ? new ByteArrayContent(_bytes) : new StreamContent(new NoLengthStream(_bytes));

            return Task.FromResult(new HttpResponseMessage(_status) { Content = content });
        }
    }

    /// <summary>A stream that cannot tell its length, so the response carries no Content-Length.</summary>
    private sealed class NoLengthStream : MemoryStream
    {
        public NoLengthStream(byte[] bytes) : base(bytes) { }

        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();
    }

    /// <summary>Progress reported on the calling thread, so a test sees every report before it asserts.</summary>
    private sealed class Immediate : IProgress<FileDownloadProgress>
    {
        private readonly Action<FileDownloadProgress> _report;

        public Immediate(Action<FileDownloadProgress> report) => _report = report;

        public void Report(FileDownloadProgress value) => _report(value);
    }
}
