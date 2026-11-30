using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>
/// One unsaved change in the tab's list: a feature of the layer's data source that was added, updated or
/// deleted. It holds no data of its own; <see cref="Refresh"/> makes the list read the feature again.
/// </summary>
public class PendingChangeRow : Notifier
{
    private FeatureStatus _describedStatus;

    private DateTime? _describedAt;

    public PendingChangeRow(Feature<Point> feature)
    {
        Feature = feature ?? throw new ArgumentNullException(nameof(feature));

        Describe();
    }

    /// <summary>The data source's own feature object.</summary>
    public Feature<Point> Feature { get; }

    public FeatureStatus Status => Feature.Status;

    public DateTime? LastAddOrUpdate => Feature.LastAddOrUpdate;

    public string FeatureLabel { get; private set; } = string.Empty;

    /// <summary>"Added", "Updated" or "Deleted".</summary>
    public string KindText { get; private set; } = string.Empty;

    /// <summary>An updated feature: the names of the changed fields and "geometry"; empty for the others.</summary>
    public string ChangedText { get; private set; } = string.Empty;

    /// <summary>Reads the feature again when it changed since the row was last described.</summary>
    public void Refresh()
    {
        if (_describedStatus == Feature.Status && _describedAt == Feature.LastAddOrUpdate)
            return;

        Describe();

        RaisePropertyChanged(nameof(Status));
        RaisePropertyChanged(nameof(LastAddOrUpdate));
        RaisePropertyChanged(nameof(FeatureLabel));
        RaisePropertyChanged(nameof(KindText));
        RaisePropertyChanged(nameof(ChangedText));
    }

    private void Describe()
    {
        _describedStatus = Feature.Status;

        _describedAt = Feature.LastAddOrUpdate;

        FeatureLabel = GeometryIssueTexts.FeatureLabel(Feature);

        KindText = Feature.Status switch
        {
            FeatureStatus.New => L("layerSettings_trackChanges_added"),
            FeatureStatus.Updated => L("layerSettings_trackChanges_updated"),
            FeatureStatus.Removed => L("layerSettings_trackChanges_deleted"),
            _ => string.Empty,
        };

        ChangedText = string.Join(", ", GetChangedParts(Feature));
    }

    /// <summary>
    /// What differs between an updated feature and its state before the first unsaved edit: the changed
    /// attribute names, then "geometry". Names only, never values.
    /// </summary>
    public static List<string> GetChangedParts(Feature<Point> feature)
    {
        var result = new List<string>();

        if (feature is not { Status: FeatureStatus.Updated, OldVersion: { } old })
            return result;

        var before = old.Attributes;

        var after = feature.Attributes;

        if (before is not null && after is not null)
        {
            foreach (var name in after.Keys.Union(before.Keys))
            {
                before.TryGetValue(name, out var oldValue);

                after.TryGetValue(name, out var newValue);

                if (!SameValue(oldValue, newValue))
                    result.Add(name);
            }
        }

        if (old.TheGeometry?.AsWkt() != feature.TheGeometry?.AsWkt())
            result.Add(L("layerSettings_trackChanges_geometry"));

        return result;
    }

    // the grid can write a value back in another type than it was read in (a number typed as text)
    private static bool SameValue(object? first, object? second)
    {
        if (Equals(first, second))
            return true;

        return string.Equals(
            Convert.ToString(first, CultureInfo.InvariantCulture) ?? string.Empty,
            Convert.ToString(second, CultureInfo.InvariantCulture) ?? string.Empty,
            StringComparison.Ordinal);
    }

    private static string L(string key) => LocalizationManager.Instance[key];
}

/// <summary>
/// Layer Settings › Track Changes: lists the unsaved changes of the layer's data source (added, updated and
/// deleted features, also when no attribute table is open), shows the selected one on the map, and undoes or
/// saves them. The data source is the one holder of the changes: the tab follows its
/// <see cref="IEditableVectorDataSource.ChangesChanged"/>, so it shows edits made on the map, in the attribute
/// table or in the Geometry tab, and they show what is undone here.
/// </summary>
public class LayerSettings_TrackChangesViewModel : ViewModelBase
{
    private readonly IEditableVectorDataSource? _source;

    // the thread the tab was made on; without one (no UI) changes are applied as they come
    private readonly Dispatcher? _dispatcher;

    private bool _reloadPending;

    private bool _hasHighlight;

    public LayerSettings_TrackChangesViewModel(VectorLayer? layer)
    {
        _source = layer?.DataSource as IEditableVectorDataSource;

        _dispatcher = Dispatcher.FromThread(Thread.CurrentThread);

        // weak: the source outlives the dialog
        if (_source is not null)
            WeakEventManager<IEditableVectorDataSource, EventArgs>.AddHandler(_source, nameof(IEditableVectorDataSource.ChangesChanged), OnChangesChanged);

        UndoSelectedCommand = new RelayCommand(_ => UndoSelected(), _ => !IsBusy && SelectedRows.Count > 0);

        UndoAllCommand = new RelayCommand(async _ => await UndoAllAsync(), _ => !IsBusy && HasChanges);

        SaveCommand = new RelayCommand(async _ => await SaveAsync(), _ => !IsBusy && HasChanges);

        Reload();
    }

    #region Callbacks (wired by the dialog's owner)

    /// <summary>Zoom to the feature and highlight it on the map.</summary>
    public Func<Feature<Point>, Task>? RequestShowOnMap { get; set; }

    public Action? RequestClearHighlight { get; set; }

    /// <summary>Repaint the map after an undo.</summary>
    public Action? RequestRefreshMap { get; set; }

    /// <summary>Save the layer's pending edits (through its attribute table when one is open).</summary>
    public Func<Task>? RequestSaveAsync { get; set; }

    /// <summary>Ask a yes/no question; null means yes.</summary>
    public Func<string, Task<bool>>? RequestConfirmAsync { get; set; }

    #endregion

    public ObservableCollection<PendingChangeRow> Changes { get; } = new();

    public int AddedCount => _source?.NumberOfAddedFeatures ?? 0;

    public int UpdatedCount => _source?.NumberOfUpdatedFeatures ?? 0;

    public int DeletedCount => _source?.NumberOfDeletedFeatures ?? 0;

    public bool HasChanges => Changes.Count > 0;

    public bool IsEmpty => Changes.Count == 0;

    /// <summary>True while a row of this tab is highlighted on the map.</summary>
    public bool HasHighlight => _hasHighlight;

    private IReadOnlyList<PendingChangeRow> _selectedRows = Array.Empty<PendingChangeRow>();
    /// <summary>The rows selected in the list (set by the view). One selected row is shown on the map.</summary>
    public IReadOnlyList<PendingChangeRow> SelectedRows
    {
        get => _selectedRows;
        set
        {
            var rows = value ?? Array.Empty<PendingChangeRow>();

            var shown = _selectedRows.Count == 1 ? _selectedRows[0] : null;

            _selectedRows = rows;

            RaisePropertyChanged();
            RaiseCommandsChanged();

            var toShow = rows.Count == 1 ? rows[0] : null;

            if (ReferenceEquals(shown, toShow))
                return;

            if (toShow is not null)
            {
                _hasHighlight = true;

                _ = RequestShowOnMap?.Invoke(toShow.Feature);
            }
            else if (_hasHighlight)
            {
                _hasHighlight = false;

                RequestClearHighlight?.Invoke();
            }
        }
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            _isBusy = value;
            RaisePropertyChanged();
            RaiseCommandsChanged();
        }
    }

    private string? _statusMessage;
    /// <summary>The result of the last undo or save.</summary>
    public string? StatusMessage
    {
        get => _statusMessage;
        private set { _statusMessage = value; RaisePropertyChanged(); }
    }

    private string? _errorMessage;
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set { _errorMessage = value; RaisePropertyChanged(); }
    }

    public RelayCommand UndoSelectedCommand { get; }

    public RelayCommand UndoAllCommand { get; }

    public RelayCommand SaveCommand { get; }

    // Changes come in bursts (delete many, fix all) and possibly from another thread: one reload per burst,
    // on the tab's thread.
    private void OnChangesChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            Reload();
            return;
        }

        if (_reloadPending)
            return;

        _reloadPending = true;

        _dispatcher.BeginInvoke(new Action(() =>
        {
            _reloadPending = false;
            Reload();
        }), DispatcherPriority.Background);
    }

    /// <summary>
    /// Makes <see cref="Changes"/> list the source's unsaved changes. A feature already listed keeps its row
    /// (and so its selection); rows of features with no change left go; new changes are added at the end.
    /// </summary>
    public void Reload()
    {
        var changes = _source?.GetCurrentChanges() ?? new List<Feature<Point>>();

        if (changes.Count == 0)
        {
            Changes.Clear();
        }
        else
        {
            // Feature has no Equals of its own, so these are sets of object references
            var wanted = new HashSet<Feature<Point>>(changes);

            for (int i = Changes.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(Changes[i].Feature))
                    Changes.RemoveAt(i);
            }

            var listed = new HashSet<Feature<Point>>();

            foreach (var row in Changes)
            {
                row.Refresh();

                listed.Add(row.Feature);
            }

            foreach (var feature in changes)
            {
                if (!listed.Contains(feature))
                    Changes.Add(new PendingChangeRow(feature));
            }
        }

        RaisePropertyChanged(nameof(AddedCount));
        RaisePropertyChanged(nameof(UpdatedCount));
        RaisePropertyChanged(nameof(DeletedCount));
        RaisePropertyChanged(nameof(HasChanges));
        RaisePropertyChanged(nameof(IsEmpty));

        RaiseCommandsChanged();
    }

    /// <summary>Undoes the selected changes: an added feature goes, a deleted one comes back, an updated one gets its old state.</summary>
    public void UndoSelected()
    {
        if (_source is null || SelectedRows.Count == 0)
            return;

        ErrorMessage = null;

        var rows = SelectedRows.ToList();

        foreach (var row in rows)
            _source.UndoChanges(row.Feature);

        AfterUndo(rows.Count);
    }

    /// <summary>Undoes every unsaved change of the layer, after asking.</summary>
    public async Task UndoAllAsync()
    {
        if (_source is null || !HasChanges)
            return;

        if (RequestConfirmAsync is not null && !await RequestConfirmAsync(L("dialog_msg_discardPendingChanges")))
            return;

        ErrorMessage = null;

        var count = Changes.Count;

        _source.UndoAllChanges();

        AfterUndo(count);
    }

    private void AfterUndo(int count)
    {
        // the list must not wait for the deferred reload: the status line below describes it
        Reload();

        RequestRefreshMap?.Invoke();

        StatusMessage = string.Format(L("layerSettings_trackChanges_undone"), count.ToString("#,0", CultureInfo.InvariantCulture));
    }

    public async Task SaveAsync()
    {
        if (_source is null)
            return;

        try
        {
            ErrorMessage = null;
            StatusMessage = null;
            IsBusy = true;

            if (RequestSaveAsync is not null)
                await RequestSaveAsync();
            else
                await _source.SaveChangesAsync();

            Reload();

            // a save that was refused or cancelled leaves the changes where they were
            if (!HasChanges)
                StatusMessage = L("layerSettings_trackChanges_saved");
        }
        catch (Exception ex)
        {
            // a known failure (no save address, a versioning rule) has a message in the user's language
            // (a plain DomainException or an unknown error has a general text only: its own message says more)
            var reason = ex is IRI.Maptor.Core.Common.Exceptions.DomainException { MessageResourceKey: var key } &&
                         key is not ("message_error_domainException" or "message_error_unknown")
                ? L(key)
                : ex.Message;

            ErrorMessage = $"{L("layerSettings_trackChanges_failed")} {reason}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RaiseCommandsChanged()
    {
        UndoSelectedCommand?.RaiseCanExecuteChanged();
        UndoAllCommand?.RaiseCanExecuteChanged();
        SaveCommand?.RaiseCanExecuteChanged();
    }

    private static string L(string key) => LocalizationManager.Instance[key];
}
