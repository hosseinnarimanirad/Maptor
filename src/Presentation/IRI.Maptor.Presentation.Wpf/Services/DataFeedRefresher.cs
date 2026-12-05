using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Presentation.Core.DataCatalog;

namespace IRI.Maptor.Presentation.Wpf.Services;

/// <summary>
/// Keeps one feed layer current: every <see cref="DataCatalogDownload.RefreshMinutes"/> it downloads the feed again
/// into the local data library, has the layer's data source read the new copy, and asks for the layer to be redrawn.
/// A refresh that fails (no network, a bad answer) changes nothing: the layer keeps what it shows and the next tick
/// tries again. It stops by itself once the layer is no longer on the map.
/// </summary>
public sealed class DataFeedRefresher : IDisposable
{
    /// <summary>The largest feed copy accepted: 200 MB.</summary>
    public const long MaxFeedBytes = 200L * 1024 * 1024;

    private readonly GeoJsonFeedDataSource _source;
    private readonly DataCatalogEntry _entry;
    private readonly DataCatalogDownload _feed;
    private readonly LocalDataLibrary _library;
    private readonly HttpClient _client;
    private readonly FileDownloader _downloader;
    private readonly Func<bool> _isOnMap;
    private readonly Action _redraw;
    private readonly CancellationTokenSource _cancellation = new();

    private DispatcherTimer? _timer;
    private bool _busy;
    private bool _disposed;

    /// <param name="client">The client to download with; the refresher owns it and disposes it.</param>
    /// <param name="isOnMap">Whether the feed's layer is still on the map; when it is not, the refresher stops.</param>
    /// <param name="redraw">Redraws the layer after its data source took a new copy.</param>
    public DataFeedRefresher(GeoJsonFeedDataSource source, DataCatalogEntry entry, DataCatalogDownload feed, LocalDataLibrary library, HttpClient client, Func<bool> isOnMap, Action redraw)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _feed = feed ?? throw new ArgumentNullException(nameof(feed));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _isOnMap = isOnMap ?? throw new ArgumentNullException(nameof(isOnMap));
        _redraw = redraw ?? throw new ArgumentNullException(nameof(redraw));

        if (feed.RefreshMinutes <= 0)
            throw new ArgumentException("The download is not a feed: it has no refresh interval.", nameof(feed));

        _downloader = new FileDownloader(client);
    }

    public bool IsDisposed => _disposed;

    /// <summary>The data source of the layer this keeps current.</summary>
    public GeoJsonFeedDataSource Source => _source;

    public DataCatalogEntry Entry => _entry;

    public DataCatalogDownload Feed => _feed;

    /// <summary>When the layer last took a new copy (UTC), or null when it has not yet.</summary>
    public DateTime? LastRefreshedUtc { get; private set; }

    /// <summary>Why the last refresh failed, or null when it worked.</summary>
    public Exception? LastError { get; private set; }

    /// <summary>Raised after the layer took a new copy and was redrawn.</summary>
    public event EventHandler? Refreshed;

    /// <summary>
    /// Starts the timer on the calling (UI) thread, and refreshes at once when the copy on the disk is older than the
    /// feed's interval.
    /// </summary>
    public void Start()
    {
        if (_disposed || _timer is not null)
            return;

        var interval = TimeSpan.FromMinutes(_feed.RefreshMinutes);

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();

        var copy = _library.Find(_entry, _feed);

        if (copy is null || DateTime.UtcNow - copy.DownloadedOnUtc >= interval)
            _ = RefreshAsync();
    }

    /// <summary>
    /// Downloads the feed once and shows it. Does nothing while another refresh runs; never throws, the reason of a
    /// failure is in <see cref="LastError"/>.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (_disposed || _busy)
            return;

        if (!_isOnMap())
        {
            Dispose();

            return;
        }

        _busy = true;

        try
        {
            var incoming = _library.GetIncomingFile(_entry, _feed);

            await _downloader.DownloadAsync(_feed.Url, incoming, null, MaxFeedBytes, _cancellation.Token);

            await Task.Run(() => _library.Add(_entry, _feed, incoming));

            await _source.ReloadAsync();

            // the layer may have left the map while the download ran
            if (_disposed || !_isOnMap())
                return;

            _redraw();

            LastRefreshedUtc = DateTime.UtcNow;
            LastError = null;

            Refreshed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            // a timer must never bring the application down; the next tick tries again
            LastError = ex;

            Trace.TraceWarning($"Data feed '{_entry.Id}/{_feed.Id}' was not refreshed: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        _timer?.Stop();
        _timer = null;

        _cancellation.Cancel();
        _cancellation.Dispose();

        _client.Dispose();
    }
}
