using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Models.DataCatalog;

/// <summary>
/// One downloadable file in the data catalog dialog: whether it is on the disk, being downloaded (and how far) or
/// neither, and its actions: download, cancel, put on the map, delete. Downloading and keeping the file are the jobs
/// of <see cref="FileDownloader"/> and <see cref="LocalDataLibrary"/>; this row only drives them and shows the state.
/// </summary>
public class DataCatalogDownloadItem : Notifier
{
    private readonly LocalDataLibrary _library;
    private readonly FileDownloader _downloader;
    private readonly Action<DataCatalogDownloadItem> _addToMap;

    private CancellationTokenSource? _cancellation;
    private LocalDataFile? _localFile;
    private bool _isDownloading;
    private FileDownloadProgress _progress;
    private string? _error;

    /// <param name="addToMap">Called when the user asks for the downloaded file on the map.</param>
    public DataCatalogDownloadItem(DataCatalogEntry entry, DataCatalogDownload download, LocalDataLibrary library, FileDownloader downloader, Action<DataCatalogDownloadItem> addToMap)
    {
        Entry = entry;
        Download = download;

        _library = library;
        _downloader = downloader;
        _addToMap = addToMap;

        Title = download.GetTitle(LocalizationManager.Instance.CurrentCulture);

        _localFile = FindLocalFile();

        DownloadCommand = new RelayCommand(async _ => await DownloadAsync(), _ => !IsDownloading && !IsDownloaded);
        CancelCommand = new RelayCommand(_ => Cancel(), _ => IsDownloading);
        AddToMapCommand = new RelayCommand(_ => _addToMap(this), _ => IsDownloaded);
        DeleteCommand = new RelayCommand(_ => Delete(), _ => IsDownloaded);
    }

    public DataCatalogEntry Entry { get; }

    public DataCatalogDownload Download { get; }

    public string Title { get; }

    /// <summary>The downloaded file to open, or null when it is not on the disk.</summary>
    public LocalDataFile? LocalFile
    {
        get => _localFile;
        private set
        {
            _localFile = value;
            RaiseStateChanged();
        }
    }

    public bool IsDownloaded => LocalFile is not null;

    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            _isDownloading = value;
            RaiseStateChanged();
        }
    }

    /// <summary>Neither on the disk nor on its way: the row offers "Download".</summary>
    public bool CanDownload => !IsDownloading && !IsDownloaded;

    /// <summary>0..100 while downloading; 0 when the server gave no size (the bar then runs without an end).</summary>
    public double ProgressPercent => (_progress.Fraction ?? 0) * 100;

    public bool IsProgressUnknown => _progress.Fraction is null;

    /// <summary>What went wrong with the last download or delete, or null.</summary>
    public string? Error
    {
        get => _error;
        private set
        {
            _error = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(StatusText));
        }
    }

    /// <summary>The line under the title: the error, the progress, the download date, or the size.</summary>
    public string StatusText
    {
        get
        {
            var l = LocalizationManager.Instance;

            if (Error is not null)
                return Error;

            if (IsDownloading)
            {
                var amount = _progress.Fraction is { } fraction
                    ? fraction.ToString("P0", l.CurrentCulture)
                    : FormatMegabytes(_progress.BytesReceived / 1048576.0);

                return string.Format(l.CurrentCulture, l["dialog_dataCatalog_downloading"], amount);
            }

            if (LocalFile is { } file)
                return string.Format(l.CurrentCulture, l["dialog_dataCatalog_downloadedOn"], file.DownloadedOnUtc.ToLocalTime().ToString("d", l.CurrentCulture));

            var sizeText = Download.SizeMb is { } size ? FormatMegabytes(size) : string.Empty;

            if (!Download.IsFeed)
                return sizeText;

            var refreshText = string.Format(l.CurrentCulture, l["dialog_dataCatalog_refreshEvery"], Download.RefreshMinutes);

            return sizeText.Length == 0 ? refreshText : $"{sizeText} · {refreshText}";
        }
    }

    public RelayCommand DownloadCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand AddToMapCommand { get; }

    public RelayCommand DeleteCommand { get; }

    /// <summary>
    /// Downloads the file and takes it into the library. A failure ends up in <see cref="Error"/>; a cancelled
    /// download leaves the row as it was.
    /// </summary>
    public async Task DownloadAsync()
    {
        if (!CanDownload)
            return;

        using var cancellation = new CancellationTokenSource();

        _cancellation = cancellation;
        _progress = default;
        Error = null;
        IsDownloading = true;

        try
        {
            var incoming = _library.GetIncomingFile(Entry, Download);

            var progress = new Progress<FileDownloadProgress>(p =>
            {
                _progress = p;
                RaisePropertyChanged(nameof(ProgressPercent));
                RaisePropertyChanged(nameof(IsProgressUnknown));
                RaisePropertyChanged(nameof(StatusText));
            });

            await _downloader.DownloadAsync(Download.Url, incoming, progress, cancellationToken: cancellation.Token);

            // unpacking a large archive takes a while: off the calling thread
            var file = await Task.Run(() => _library.Add(Entry, Download, incoming));

            _isDownloading = false;
            LocalFile = file;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Error = string.Format(LocalizationManager.Instance.CurrentCulture, LocalizationManager.Instance["dialog_dataCatalog_downloadFailed"], ex.Message);
        }
        finally
        {
            _cancellation = null;
            IsDownloading = false;
        }
    }

    /// <summary>Stops a running download; nothing happens when none is running.</summary>
    public void Cancel()
    {
        try
        {
            _cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the download ended at the same moment
        }
    }

    private void Delete()
    {
        try
        {
            Error = null;
            _library.Remove(Entry, Download);
            LocalFile = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // typically: a layer on the map still has the file open
            Error = ex.Message;
        }
    }

    private LocalDataFile? FindLocalFile()
    {
        try
        {
            return _library.Find(Entry, Download);
        }
        catch (InvalidDataException)
        {
            // an id that cannot be a folder name: never downloaded, and the download will say why
            return null;
        }
    }

    private void RaiseStateChanged()
    {
        RaisePropertyChanged(nameof(LocalFile));
        RaisePropertyChanged(nameof(IsDownloaded));
        RaisePropertyChanged(nameof(IsDownloading));
        RaisePropertyChanged(nameof(CanDownload));
        RaisePropertyChanged(nameof(StatusText));

        DownloadCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        AddToMapCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
    }

    private static string FormatMegabytes(double megabytes) =>
        megabytes.ToString(megabytes < 10 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
}
