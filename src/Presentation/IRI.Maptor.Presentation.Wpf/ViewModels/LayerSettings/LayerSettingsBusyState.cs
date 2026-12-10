using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>
/// What a Layer Settings tab is doing right now, for its busy bar: the text, how far it is, and whether it can
/// be stopped. One job at a time. It also runs a job over many items in short slices on the tab's own thread
/// (<see cref="RunAsync{T}"/>), so that the window stays alive, shows the count and can stop the job, without
/// a second thread changing a data source that the map is reading.
/// </summary>
public class LayerSettingsBusyState : Notifier
{
    // how long a slice of work may hold the tab's thread before the window gets its turn
    private static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(40);

    // the thread the tab was made on; without one (no UI) a job runs straight through
    private readonly Dispatcher? _dispatcher;

    private CancellationTokenSource? _cancellation;

    private string? _title;

    public LayerSettingsBusyState()
    {
        _dispatcher = Dispatcher.FromThread(Thread.CurrentThread);

        CancelCommand = new RelayCommand(_ => Cancel(), _ => IsActive && CanCancel);
    }

    /// <summary>Raised when a job starts or ends: the tab's commands depend on it.</summary>
    public event Action? ActiveChanged;

    private bool _isActive;
    public bool IsActive
    {
        get => _isActive;
        private set
        {
            if (_isActive == value)
                return;

            _isActive = value;
            RaisePropertyChanged();
            CancelCommand.RaiseCanExecuteChanged();
            ActiveChanged?.Invoke();
        }
    }

    private string? _text;
    /// <summary>"Fixing geometries…" or, once counted, "Fixing geometries… 1,200 of 10,000".</summary>
    public string? Text
    {
        get => _text;
        private set { _text = value; RaisePropertyChanged(); }
    }

    private double _fraction;
    /// <summary>0 to 1; only meaningful when <see cref="IsIndeterminate"/> is false.</summary>
    public double Fraction
    {
        get => _fraction;
        private set { _fraction = value; RaisePropertyChanged(); }
    }

    private bool _isIndeterminate = true;
    /// <summary>True for a job that cannot say how far it is (a save).</summary>
    public bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set { _isIndeterminate = value; RaisePropertyChanged(); }
    }

    private bool _canCancel;
    public bool CanCancel
    {
        get => _canCancel;
        private set
        {
            _canCancel = value;
            RaisePropertyChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }

    public RelayCommand CancelCommand { get; }

    /// <summary>The running job's token; none when it cannot be stopped or nothing runs.</summary>
    public CancellationToken Token => _cancellation?.Token ?? CancellationToken.None;

    public bool IsCancellationRequested => _cancellation?.IsCancellationRequested == true;

    /// <summary>Starts a job. A job that can be stopped gets a new <see cref="Token"/>.</summary>
    public void Begin(string title, bool canCancel)
    {
        _cancellation?.Dispose();
        _cancellation = canCancel ? new CancellationTokenSource() : null;

        _title = title;

        Text = title;
        Fraction = 0;
        IsIndeterminate = true;
        CanCancel = canCancel;
        IsActive = true;
    }

    /// <summary>Says how far the running job is. Safe from any thread.</summary>
    public void Report(int done, int total)
    {
        if (_dispatcher is not null && !_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(() => Report(done, total)), DispatcherPriority.Background);
            return;
        }

        if (!IsActive || total <= 0)
            return;

        IsIndeterminate = false;

        Fraction = Math.Min(1.0, (double)done / total);

        Text = $"{_title} {string.Format(LocalizationManager.Instance["layerSettings_common_progress"], FormatCount(done), FormatCount(total))}";
    }

    public void End()
    {
        IsActive = false;
        CanCancel = false;
        Text = null;
    }

    /// <summary>Asks the running job to stop; it stops at its next item.</summary>
    public void Cancel()
    {
        if (CanCancel)
            _cancellation?.Cancel();
    }

    /// <summary>
    /// Does <paramref name="work"/> for each item on the calling thread, giving the window its turn every
    /// <see cref="Slice"/> and reporting the count. Stops early when the job is cancelled.
    /// </summary>
    /// <returns>How many items were done.</returns>
    public async Task<int> RunAsync<T>(IReadOnlyList<T> items, Action<T> work)
    {
        var watch = Stopwatch.StartNew();

        var done = 0;

        foreach (var item in items)
        {
            if (IsCancellationRequested)
                break;

            work(item);

            done++;

            if (_dispatcher is null || watch.Elapsed < Slice)
                continue;

            Report(done, items.Count);

            await Dispatcher.Yield(DispatcherPriority.Background);

            watch.Restart();
        }

        return done;
    }

    internal static string FormatCount(int count) => count.ToString("#,0", CultureInfo.InvariantCulture);
}
