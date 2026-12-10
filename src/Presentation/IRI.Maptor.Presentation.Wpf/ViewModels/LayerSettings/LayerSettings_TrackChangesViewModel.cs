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

    private string? _changedText;
    /// <summary>
    /// An updated feature: the names of the changed fields and "geometry"; empty for the others. Worked out
    /// when first read (it compares both geometries), which the list does for the rows on screen only.
    /// </summary>
    public string ChangedText => _changedText ??= string.Join(", ", GetChangedParts(Feature));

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

        _changedText = null;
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

    // more rows than this coming or going at once: the list is replaced, not changed row by row
    private const int SmallChange = 64;

    private bool _reloadPending;

    private bool _hasHighlight;

    // every unsaved change, in the source's order; Changes lists those of the kinds shown
    private List<PendingChangeRow> _all = new();

    private Dictionary<Feature<Point>, PendingChangeRow> _rowOf = new();

    public LayerSettings_TrackChangesViewModel(VectorLayer? layer)
    {
        _source = layer?.DataSource as IEditableVectorDataSource;

        _dispatcher = Dispatcher.FromThread(Thread.CurrentThread);

        // weak: the source outlives the dialog
        if (_source is not null)
            WeakEventManager<IEditableVectorDataSource, EventArgs>.AddHandler(_source, nameof(IEditableVectorDataSource.ChangesChanged), OnChangesChanged);

        Busy.ActiveChanged += () =>
        {
            RaisePropertyChanged(nameof(IsBusy));
            RaiseCommandsChanged();
        };

        ViewChangesCommand = new RelayCommand(_ => ViewChanges(), _ => !IsBusy && SelectedRows.Count == 1 && CanViewChanges(SelectedRows[0].Feature));

        ShowInTableCommand = new RelayCommand(async _ => await ShowInTableAsync(),
                                              _ => !IsBusy && RequestShowInAttributeTable is not null && SelectedRows.Any(r => IsInTable(r.Feature)));

        UndoSelectedCommand = new RelayCommand(_ => UndoSelected(), _ => !IsBusy && SelectedRows.Count > 0);

        UndoAllCommand = new RelayCommand(async _ => await UndoAllAsync(), _ => !IsBusy && HasChanges);

        SaveCommand = new RelayCommand(async _ => await SaveAsync(), _ => !IsBusy && HasChanges);

        Reload();
    }

    #region Callbacks (wired by the dialog's owner)

    /// <summary>Zoom to the feature and highlight it on the map.</summary>
    public Func<Feature<Point>, Task>? RequestShowOnMap { get; set; }

    /// <summary>Zoom to several features together; without it several selected rows show nothing.</summary>
    public Func<IReadOnlyList<Feature<Point>>, Task>? RequestShowManyOnMap { get; set; }

    /// <summary>Open the window that shows what changed in one feature (old and new values).</summary>
    public Action<Feature<Point>>? RequestViewChanges { get; set; }

    /// <summary>Show these features in the layer's attribute table, selected and scrolled to.</summary>
    public Func<IReadOnlyList<Feature<Point>>, Task>? RequestShowInAttributeTable { get; set; }

    public Action? RequestClearHighlight { get; set; }

    /// <summary>Repaint the map after an undo.</summary>
    public Action? RequestRefreshMap { get; set; }

    /// <summary>Save the layer's pending edits (through its attribute table when one is open).</summary>
    public Func<Task>? RequestSaveAsync { get; set; }

    /// <summary>Ask a yes/no question; null means yes.</summary>
    public Func<string, Task<bool>>? RequestConfirmAsync { get; set; }

    #endregion

    /// <summary>
    /// The unsaved changes of the kinds shown. The collection itself is replaced when very many rows come or
    /// go at once (a row-by-row change of 100,000 rows would hold the window).
    /// </summary>
    public ObservableCollection<PendingChangeRow> Changes { get; private set; } = new();

    /// <summary>What the tab is doing, for its busy bar.</summary>
    public LayerSettingsBusyState Busy { get; } = new();

    public int AddedCount => _source?.NumberOfAddedFeatures ?? 0;

    public int UpdatedCount => _source?.NumberOfUpdatedFeatures ?? 0;

    public int DeletedCount => _source?.NumberOfDeletedFeatures ?? 0;

    public bool HasChanges => _all.Count > 0;

    public bool IsEmpty => _all.Count == 0;

    /// <summary>There are unsaved changes, but none of the kinds shown.</summary>
    public bool IsFilterEmpty => HasChanges && Changes.Count == 0;

    private bool _showAdded = true;
    /// <summary>List the added features (the count chip is an on/off filter).</summary>
    public bool ShowAdded
    {
        get => _showAdded;
        set { _showAdded = value; RaisePropertyChanged(); ShowRows(); }
    }

    private bool _showUpdated = true;
    public bool ShowUpdated
    {
        get => _showUpdated;
        set { _showUpdated = value; RaisePropertyChanged(); ShowRows(); }
    }

    private bool _showDeleted = true;
    public bool ShowDeleted
    {
        get => _showDeleted;
        set { _showDeleted = value; RaisePropertyChanged(); ShowRows(); }
    }

    /// <summary>True while a row of this tab is highlighted on the map.</summary>
    public bool HasHighlight => _hasHighlight;

    private IReadOnlyList<PendingChangeRow> _selectedRows = Array.Empty<PendingChangeRow>();
    /// <summary>
    /// The rows selected in the list (set by the view). One selected row is shown on the map; several are
    /// shown together when the owner can (<see cref="RequestShowManyOnMap"/>).
    /// </summary>
    public IReadOnlyList<PendingChangeRow> SelectedRows
    {
        get => _selectedRows;
        set
        {
            var rows = value ?? Array.Empty<PendingChangeRow>();

            var before = _selectedRows;

            _selectedRows = rows;

            RaisePropertyChanged();
            RaiseCommandsChanged();

            if (before.Count == rows.Count && before.SequenceEqual(rows))
                return;

            if (rows.Count == 1)
            {
                _hasHighlight = true;

                _ = RequestShowOnMap?.Invoke(rows[0].Feature);
            }
            else if (rows.Count > 1 && RequestShowManyOnMap is not null)
            {
                _hasHighlight = true;

                _ = RequestShowManyOnMap.Invoke(rows.Select(r => r.Feature).ToList());
            }
            else if (_hasHighlight)
            {
                _hasHighlight = false;

                RequestClearHighlight?.Invoke();
            }
        }
    }

    public bool IsBusy => Busy.IsActive;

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

    /// <summary>Opens the changes window for the one selected row (also the row's double-click).</summary>
    public RelayCommand ViewChangesCommand { get; }

    /// <summary>Shows the selected rows in the attribute table; deleted features are left out (it does not list them).</summary>
    public RelayCommand ShowInTableCommand { get; }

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
    /// Reads the source's unsaved changes again. A feature already listed keeps its row (and so its selection);
    /// rows of features with no change left go. One pass over the changes, whatever their number.
    /// </summary>
    public void Reload()
    {
        var changes = _source?.GetCurrentChanges() ?? new List<Feature<Point>>();

        // Feature has no Equals of its own, so this is keyed by object reference
        var rowOf = new Dictionary<Feature<Point>, PendingChangeRow>(changes.Count);

        var all = new List<PendingChangeRow>(changes.Count);

        foreach (var feature in changes)
        {
            if (rowOf.ContainsKey(feature))
                continue;

            if (_rowOf.TryGetValue(feature, out var row))
                row.Refresh();
            else
                row = new PendingChangeRow(feature);

            rowOf.Add(feature, row);

            all.Add(row);
        }

        _rowOf = rowOf;

        _all = all;

        ShowRows();

        RaisePropertyChanged(nameof(AddedCount));
        RaisePropertyChanged(nameof(UpdatedCount));
        RaisePropertyChanged(nameof(DeletedCount));
        RaisePropertyChanged(nameof(HasChanges));
        RaisePropertyChanged(nameof(IsEmpty));

        RaiseCommandsChanged();
    }

    private bool IsShown(PendingChangeRow row) => row.Status switch
    {
        FeatureStatus.New => ShowAdded,
        FeatureStatus.Updated => ShowUpdated,
        FeatureStatus.Removed => ShowDeleted,
        _ => true,
    };

    // Makes Changes list the rows of the kinds shown. A few rows coming or going are taken out and added (new
    // ones at the end), which keeps the list's selection and scroll position; a big change replaces the list.
    private void ShowRows()
    {
        var wanted = _all.Where(IsShown).ToList();

        // the usual case, an edit of a feature that is already listed: nothing comes or goes
        if (wanted.Count == Changes.Count && wanted.SequenceEqual(Changes))
        {
            RaisePropertyChanged(nameof(IsFilterEmpty));
            return;
        }

        var wantedSet = new HashSet<PendingChangeRow>(wanted);

        var listed = new HashSet<PendingChangeRow>(Changes);

        var leaving = listed.Count(r => !wantedSet.Contains(r));

        var coming = wanted.Where(r => !listed.Contains(r)).ToList();

        if (leaving > 0 || coming.Count > 0)
        {
            if (leaving + coming.Count <= SmallChange)
            {
                for (int i = Changes.Count - 1; i >= 0; i--)
                {
                    if (!wantedSet.Contains(Changes[i]))
                        Changes.RemoveAt(i);
                }

                foreach (var row in coming)
                    Changes.Add(row);
            }
            else
            {
                Changes = new ObservableCollection<PendingChangeRow>(wanted);

                RaisePropertyChanged(nameof(Changes));
            }

            // a row that left the list is not selected any more
            if (leaving > 0 && _selectedRows.Any(r => !wantedSet.Contains(r)))
                SelectedRows = _selectedRows.Where(wantedSet.Contains).ToList();
        }

        RaisePropertyChanged(nameof(IsFilterEmpty));
    }

    /// <summary>The changes window has something to show: an updated feature's old state, or an added or deleted feature's values.</summary>
    public static bool CanViewChanges(Feature<Point> feature) => feature switch
    {
        { Status: FeatureStatus.Updated, OldVersion: not null } => true,
        { Status: FeatureStatus.New or FeatureStatus.Removed } => true,
        _ => false,
    };

    // the attribute table lists the features of the layer as it is now: not the deleted ones
    private static bool IsInTable(Feature<Point> feature) => feature.Status is FeatureStatus.New or FeatureStatus.Updated;

    public void ViewChanges()
    {
        if (SelectedRows.Count == 1 && CanViewChanges(SelectedRows[0].Feature))
            RequestViewChanges?.Invoke(SelectedRows[0].Feature);
    }

    public async Task ShowInTableAsync()
    {
        var features = SelectedRows.Select(r => r.Feature).Where(IsInTable).ToList();

        if (features.Count == 0 || RequestShowInAttributeTable is null)
            return;

        try
        {
            ErrorMessage = null;

            await RequestShowInAttributeTable(features);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>Undoes the selected changes: an added feature goes, a deleted one comes back, an updated one gets its old state.</summary>
    public void UndoSelected()
    {
        if (_source is null || SelectedRows.Count == 0)
            return;

        ErrorMessage = null;

        var features = SelectedRows.Select(r => r.Feature).ToList();

        // one call: a call per feature searches the whole source each time
        _source.UndoChanges(features);

        AfterUndo(features.Count);
    }

    /// <summary>Undoes every unsaved change of the layer, after asking.</summary>
    public async Task UndoAllAsync()
    {
        if (_source is null || !HasChanges)
            return;

        if (RequestConfirmAsync is not null && !await RequestConfirmAsync(L("dialog_msg_discardPendingChanges")))
            return;

        ErrorMessage = null;

        var count = _all.Count;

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

            // no Cancel: a save stopped halfway would leave some changes saved and some not
            Busy.Begin(L("layerSettings_common_saving"), canCancel: false);

            if (RequestSaveAsync is not null)
                await RequestSaveAsync();
            else
                await _source.SaveChangesAsync();

            Reload();

            // a save that was refused or cancelled leaves the changes where they were
            if (!HasChanges)
                StatusMessage = L("layerSettings_common_saved");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{L("layerSettings_trackChanges_failed")} {LayerSettingsSaveTexts.FailureReason(ex)}";
        }
        finally
        {
            Busy.End();
        }
    }

    private void RaiseCommandsChanged()
    {
        ViewChangesCommand?.RaiseCanExecuteChanged();
        ShowInTableCommand?.RaiseCanExecuteChanged();
        UndoSelectedCommand?.RaiseCanExecuteChanged();
        UndoAllCommand?.RaiseCanExecuteChanged();
        SaveCommand?.RaiseCanExecuteChanged();
    }

    private static string L(string key) => LocalizationManager.Instance[key];
}
