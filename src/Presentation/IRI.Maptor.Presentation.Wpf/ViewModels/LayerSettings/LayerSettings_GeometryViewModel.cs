using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>
/// One kind of problem in the tab's summary, with how many times it was found. It is also an on/off filter of
/// the list: switched off, features with only problems of kinds that are off are not listed.
/// </summary>
public class GeometryIssueGroupRow : Notifier
{
    public GeometryIssueGroupRow(GeometryIssueKind kind, string title, int count)
    {
        Kind = kind;
        Title = title;
        Count = count;
    }

    public GeometryIssueKind Kind { get; }

    public string Title { get; }

    public int Count { get; }

    private bool _isShown = true;
    public bool IsShown
    {
        get => _isShown;
        set
        {
            if (_isShown == value)
                return;

            _isShown = value;
            RaisePropertyChanged();
        }
    }
}

/// <summary>One feature with problems in the tab's list.</summary>
public class GeometryProblemRow : Notifier
{
    public GeometryProblemRow(FeatureValidationResult<Point> result)
    {
        Result = result;

        CheckedGeometry = result.Feature.TheGeometry;

        Kinds = result.Issues.Where(i => !i.IsFixedAutomatically).Select(i => i.Kind).Distinct().ToList();

        FeatureLabel = GeometryIssueTexts.FeatureLabel(result.Feature);

        Problems = GeometryIssueTexts.IssuesText(result.Issues.Where(i => !i.IsFixedAutomatically));

        OutcomeText = GeometryIssueTexts.OutcomeText(result.Outcome);
    }

    public FeatureValidationResult<Point> Result { get; }

    public Feature<Point> Feature => Result.Feature;

    /// <summary>The geometry the check looked at; the feature may have got another one since.</summary>
    public Geometry<Point>? CheckedGeometry { get; }

    /// <summary>The kinds of the listed problems (not those fixed automatically).</summary>
    public IReadOnlyList<GeometryIssueKind> Kinds { get; }

    public string FeatureLabel { get; }

    public string Problems { get; }

    public string OutcomeText { get; }

    /// <summary>Fix applies a repaired geometry; otherwise the feature can only be deleted.</summary>
    public bool CanRepair => Result.Outcome == GeometryRepairOutcome.Repaired;

    /// <summary>The feature was deleted (here or elsewhere) after the check.</summary>
    public bool IsGone => Feature.Status is FeatureStatus.Removed or FeatureStatus.CanceledNew;

    /// <summary>
    /// The feature still has the geometry that was checked. An edit made after the check (on the map, an undo)
    /// gives it another one: the row then describes a geometry that is not there, and a fix would overwrite the edit.
    /// </summary>
    public bool IsCurrent => !IsGone && ReferenceEquals(Feature.TheGeometry, CheckedGeometry);
}

/// <summary>
/// Layer Settings › Geometry: checks the layer's geometries (<see cref="GeometryValidator"/>), lists the features with
/// problems, shows the selected ones on the map or in the attribute table, and fixes or deletes them as tracked
/// edits saved with the layer's Save. A Live layer is checked on the features loaded so far only (it would
/// otherwise have to download the whole layer). Without an editable source or the permission to edit geometries
/// the tab only reports. The list belongs to the last check: the tab follows the source's
/// <see cref="IEditableVectorDataSource.ChangesChanged"/> to drop features deleted since and to say when it is out of date.
/// </summary>
public class LayerSettings_GeometryViewModel : ViewModelBase
{
    private readonly VectorLayer? _layer;

    // the thread the tab was made on; without one (no UI) changes of the source are applied as they come
    private readonly Dispatcher? _dispatcher;

    private bool _sourceChangePending;

    private bool _hasHighlight;

    // the features with problems to list, in the check's order; Problems lists those of the kinds shown
    private List<GeometryProblemRow> _all = new();

    // features with a repaired geometry: the listed ones and those whose only problem is ring orientation
    private List<GeometryProblemRow> _repairable = new();

    public LayerSettings_GeometryViewModel(VectorLayer? layer, bool canEditGeometry)
    {
        _layer = layer;

        _dispatcher = Dispatcher.FromThread(Thread.CurrentThread);

        IsLiveLayer = layer?.DataSource is IServerQueryableVectorDataSource { CanQueryServer: true };

        IsEditable = canEditGeometry && layer?.DataSource is IEditableVectorDataSource;

        NotEditableReason = IsEditable ? null : Localize(canEditGeometry ? "layerSettings_geometry_notEditable" : "layerSettings_geometry_noPermission");

        // weak: the source outlives the dialog
        if (layer?.DataSource is IEditableVectorDataSource editable)
            WeakEventManager<IEditableVectorDataSource, EventArgs>.AddHandler(editable, nameof(IEditableVectorDataSource.ChangesChanged), OnSourceChanged);

        Busy.ActiveChanged += () =>
        {
            RaisePropertyChanged(nameof(IsBusy));
            RaiseCommandsChanged();

            // edits made elsewhere while a job ran were not looked at
            if (!Busy.IsActive)
                FollowSource();
        };

        CheckCommand = new RelayCommand(async _ => await CheckAsync(), _ => _layer is not null && !IsBusy);

        ShowInTableCommand = new RelayCommand(async _ => await ShowInTableAsync(),
                                              _ => !IsBusy && RequestShowInAttributeTable is not null && SelectedProblems.Any(r => !r.IsGone));

        FixSelectedCommand = new RelayCommand(async _ => await FixSelectedAsync(), _ => IsEditable && !IsBusy && SelectedProblems.Any(r => r.CanRepair && r.IsCurrent));

        FixAllCommand = new RelayCommand(async _ => await FixAllAsync(), _ => IsEditable && !IsBusy && _repairable.Count > 0);

        DeleteSelectedCommand = new RelayCommand(async _ => await DeleteSelectedAsync(), _ => IsEditable && !IsBusy && SelectedProblems.Any(r => !r.CanRepair && !r.IsGone));

        SaveCommand = new RelayCommand(async _ => await SaveAsync(), _ => IsEditable && !IsBusy && HasPendingChanges);
    }

    #region Callbacks (wired by the dialog's owner)

    /// <summary>Zoom to the feature and highlight it on the map.</summary>
    public Func<Feature<Point>, Task>? RequestShowOnMap { get; set; }

    /// <summary>Zoom to several features together; without it several selected rows show nothing.</summary>
    public Func<IReadOnlyList<Feature<Point>>, Task>? RequestShowManyOnMap { get; set; }

    /// <summary>Show these features in the layer's attribute table, selected and scrolled to.</summary>
    public Func<IReadOnlyList<Feature<Point>>, Task>? RequestShowInAttributeTable { get; set; }

    public Action? RequestClearHighlight { get; set; }

    /// <summary>Repaint the map after a fix or a delete.</summary>
    public Action? RequestRefreshMap { get; set; }

    /// <summary>Save the layer's pending edits (through its attribute table when one is open).</summary>
    public Func<Task>? RequestSaveAsync { get; set; }

    /// <summary>Ask a yes/no question; null means yes.</summary>
    public Func<string, Task<bool>>? RequestConfirmAsync { get; set; }

    #endregion

    /// <summary>The view model asks the list to select this row (after a check, the row that was selected before).</summary>
    public event Action<GeometryProblemRow?>? SelectProblemRequested;

    public bool IsLiveLayer { get; }

    public bool IsEditable { get; }

    /// <summary>Why the Fix/Delete buttons are off: no editable source, or no permission to edit geometries.</summary>
    public string? NotEditableReason { get; }

    public bool HasNotEditableReason => !string.IsNullOrEmpty(NotEditableReason);

    /// <summary>What the tab is doing, for its busy bar.</summary>
    public LayerSettingsBusyState Busy { get; } = new();

    public ObservableCollection<GeometryIssueGroupRow> Groups { get; } = new();

    /// <summary>
    /// The features with problems of the kinds shown. The collection is replaced, not changed row by row: a
    /// check of a big layer can list very many.
    /// </summary>
    public ObservableCollection<GeometryProblemRow> Problems { get; private set; } = new();

    private IReadOnlyList<GeometryProblemRow> _selectedProblems = Array.Empty<GeometryProblemRow>();
    /// <summary>
    /// The rows selected in the list (set by the view). One selected row is shown on the map; several are shown
    /// together when the owner can (<see cref="RequestShowManyOnMap"/>).
    /// </summary>
    public IReadOnlyList<GeometryProblemRow> SelectedProblems
    {
        get => _selectedProblems;
        set
        {
            var rows = value ?? Array.Empty<GeometryProblemRow>();

            var before = _selectedProblems;

            _selectedProblems = rows;

            RaisePropertyChanged();
            RaisePropertyChanged(nameof(SelectedProblem));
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

    /// <summary>The one selected row; null when none or several are selected. Setting it selects that row alone, in the list too.</summary>
    public GeometryProblemRow? SelectedProblem
    {
        get => _selectedProblems.Count == 1 ? _selectedProblems[0] : null;
        set
        {
            SelectedProblems = value is null ? Array.Empty<GeometryProblemRow>() : [value];

            SelectProblemRequested?.Invoke(value);
        }
    }

    /// <summary>True while a row of this tab is highlighted on the map.</summary>
    public bool HasHighlight => _hasHighlight;

    public bool IsBusy => Busy.IsActive;

    private bool _hasResult;
    /// <summary>A check has run (the list and summary belong to it).</summary>
    public bool HasResult
    {
        get => _hasResult;
        private set
        {
            _hasResult = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasProblems));
            RaisePropertyChanged(nameof(IsClean));
            RaisePropertyChanged(nameof(IsFilterEmpty));
        }
    }

    public bool HasProblems => HasResult && _all.Count > 0;

    public bool IsClean => HasResult && _all.Count == 0;

    /// <summary>There are features with problems, but none of the kinds shown.</summary>
    public bool IsFilterEmpty => HasProblems && Problems.Count == 0;

    private bool _isStale;
    /// <summary>
    /// The layer was edited after the check in a way the list does not show: a listed feature got another
    /// geometry or was deleted. Check again to bring the list up to date.
    /// </summary>
    public bool IsStale
    {
        get => _isStale;
        private set
        {
            if (_isStale == value)
                return;

            _isStale = value;
            RaisePropertyChanged();
        }
    }

    private string? _summary;
    /// <summary>"3 of 120 features have geometry problems." or "No geometry problems in 120 features."</summary>
    public string? Summary
    {
        get => _summary;
        private set { _summary = value; RaisePropertyChanged(); }
    }

    private string? _orientationNote;
    /// <summary>"5 features have rings in the wrong direction; Fix all corrects them too." (null when none)</summary>
    public string? OrientationNote
    {
        get => _orientationNote;
        private set { _orientationNote = value; RaisePropertyChanged(); }
    }

    private string? _statusMessage;
    /// <summary>The result of the last fix, delete or save.</summary>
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

    public bool HasPendingChanges => _layer?.DataSource is IEditableVectorDataSource and IDataSource { HasPendingChanges: true };

    public RelayCommand CheckCommand { get; }

    /// <summary>Shows the selected rows' features in the attribute table.</summary>
    public RelayCommand ShowInTableCommand { get; }

    public RelayCommand FixSelectedCommand { get; }

    public RelayCommand FixAllCommand { get; }

    public RelayCommand DeleteSelectedCommand { get; }

    public RelayCommand SaveCommand { get; }

    #region Following the source

    // Changes come in bursts (a fix of many features) and possibly from another thread: one look per burst,
    // on the tab's thread.
    private void OnSourceChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            FollowSource();
            return;
        }

        if (_sourceChangePending)
            return;

        _sourceChangePending = true;

        _dispatcher.BeginInvoke(new Action(() =>
        {
            _sourceChangePending = false;
            FollowSource();
        }), DispatcherPriority.Background);
    }

    // The source's edits changed: the Save button follows them, features deleted since the check leave the
    // list, and the list says so when it no longer describes the layer. A job of this tab ends with a new
    // check, so nothing is looked at while one runs.
    private void FollowSource()
    {
        RaisePropertyChanged(nameof(HasPendingChanges));

        if (IsBusy || !HasResult)
        {
            RaiseCommandsChanged();
            return;
        }

        var stale = _all.Concat(_repairable).Any(r => !r.IsCurrent);

        if (_all.RemoveAll(r => r.IsGone) > 0)
        {
            _repairable.RemoveAll(r => r.IsGone);

            RaisePropertyChanged(nameof(HasProblems));
            RaisePropertyChanged(nameof(IsClean));

            ShowRows();
        }

        IsStale = stale;

        RaiseCommandsChanged();
    }

    #endregion

    #region Check

    /// <summary>Reads the features (Live: the loaded ones), checks them off the UI thread and fills the list.</summary>
    public async Task CheckAsync()
    {
        if (_layer?.DataSource is not IVectorDataSource || IsBusy)
            return;

        ErrorMessage = null;

        try
        {
            await CheckCoreAsync();
        }
        finally
        {
            Busy.End();
        }
    }

    // the check itself, as a job of its own or as the last part of a fix or a delete; the caller ends the job
    private async Task CheckCoreAsync()
    {
        if (_layer?.DataSource is not IVectorDataSource dataSource)
            return;

        // a new token: the fix or delete before it may have been stopped
        Busy.Begin(Localize("layerSettings_geometry_checking"), canCancel: true);

        var token = Busy.Token;

        try
        {
            IReadOnlyList<Feature<Point>> features;

            if (IsLiveLayer && dataSource is IServerQueryableVectorDataSource server)
            {
                features = server.GetLoadedFeatures()?.Features.ToList() ?? [];
            }
            else
            {
                // a lazy source (shapefile) reads its file on first use
                if (!dataSource.IsLoaded)
                    await dataSource.LoadAsync(token);

                features = (await _layer.GetFeaturesAsync())?.Features.ToList() ?? [];
            }

            var progress = new CountProgress(checkedCount => Busy.Report(checkedCount, features.Count));

            var report = await Task.Run(() => GeometryValidator.Validate(features, token, progress), token);

            token.ThrowIfCancellationRequested();

            ShowReport(report);
        }
        catch (OperationCanceledException)
        {
            // the list stays as it was; after a fix or a delete it is then out of date
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{Localize("layerSettings_geometry_failed")} {ex.Message}";
        }
    }

    // straight to the busy state (which goes to its own thread); Progress<T> would need a synchronization context
    private sealed class CountProgress : IProgress<int>
    {
        private readonly Action<int> _report;

        public CountProgress(Action<int> report) => _report = report;

        public void Report(int value) => _report(value);
    }

    private void ShowReport(GeometryValidationReport<Point> report)
    {
        // keep the map selection only if the same feature is still listed
        var previous = SelectedProblem?.Feature;

        // a kind switched off stays off when it is found again
        var hidden = Groups.Where(g => !g.IsShown).Select(g => g.Kind).ToHashSet();

        Groups.Clear();

        foreach (var group in report.Issues.Where(i => !i.IsFixedAutomatically).GroupBy(i => i.Kind).OrderBy(g => g.Key))
        {
            var row = new GeometryIssueGroupRow(group.Key, GeometryIssueTexts.KindTitle(group.Key), group.Count());

            row.IsShown = !hidden.Contains(group.Key);

            Groups.Add(row);
        }

        // only now: a filter change re-lists the rows
        foreach (var group in Groups)
            group.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(GeometryIssueGroupRow.IsShown)) ShowRows(); };

        var rows = report.ProblemFeatures.Select(p => new GeometryProblemRow(p)).ToList();

        _all = rows.Where(r => !r.Result.HasAutomaticFixesOnly).ToList();

        _repairable = rows.Where(r => r.CanRepair).ToList();

        Summary = _all.Count == 0
            ? string.Format(Localize("layerSettings_geometry_noProblems"), FormatCount(report.Features.Count))
            : string.Format(Localize("layerSettings_geometry_summary"), FormatCount(_all.Count), FormatCount(report.Features.Count));

        OrientationNote = report.AutomaticallyFixedFeatureCount + report.ProblemFeatures.Count(p => !p.HasAutomaticFixesOnly && p.Issues.Any(i => i.IsFixedAutomatically)) is var withOrientation and > 0
            ? string.Format(Localize("layerSettings_geometry_orientationNote"), FormatCount(withOrientation))
            : null;

        IsStale = false;

        ShowRows();

        HasResult = true;

        if (previous is not null)
            SelectedProblem = Problems.FirstOrDefault(p => ReferenceEquals(p.Feature, previous));

        RaiseCommandsChanged();
    }

    // Makes Problems list the rows that have a problem of a kind that is shown.
    private void ShowRows()
    {
        var shown = Groups.Where(g => g.IsShown).Select(g => g.Kind).ToHashSet();

        var wanted = _all.Where(r => r.Kinds.Count == 0 || r.Kinds.Any(shown.Contains)).ToList();

        if (!wanted.SequenceEqual(Problems))
        {
            var listed = new HashSet<GeometryProblemRow>(wanted);

            Problems = new ObservableCollection<GeometryProblemRow>(wanted);

            RaisePropertyChanged(nameof(Problems));

            // a row that left the list is not selected any more
            if (_selectedProblems.Any(r => !listed.Contains(r)))
                SelectedProblems = _selectedProblems.Where(listed.Contains).ToList();
        }

        RaisePropertyChanged(nameof(IsFilterEmpty));
    }

    #endregion

    #region Show in the attribute table

    public async Task ShowInTableAsync()
    {
        var features = SelectedProblems.Where(r => !r.IsGone).Select(r => r.Feature).ToList();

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

    #endregion

    #region Fix, delete, save

    /// <summary>Applies the repaired geometries of the selected features (tracked edits).</summary>
    public Task FixSelectedAsync() => FixAsync(SelectedProblems.ToList());

    /// <summary>Applies every repaired geometry, ring-orientation-only fixes included (tracked edits).</summary>
    public Task FixAllAsync() => FixAsync(_repairable);

    private async Task FixAsync(IReadOnlyList<GeometryProblemRow> rows)
    {
        if (!IsEditable || IsBusy || _layer?.DataSource is not IEditableVectorDataSource editable)
            return;

        // not a feature edited since the check: its repaired geometry was worked out from the old one
        var toFix = rows.Where(r => r.CanRepair && r.IsCurrent).ToList();

        if (toFix.Count == 0)
            return;

        var fixedCount = 0;

        await EditAsync(
            Localize("layerSettings_geometry_fixing"),
            toFix,
            row =>
            {
                if (editable.UpdateGeometry(row.Feature, row.Result.RepairedGeometry!))
                    fixedCount++;
            },
            () => string.Format(Localize("layerSettings_geometry_fixed"), FormatCount(fixedCount)));
    }

    /// <summary>Deletes the selected features that cannot be repaired, after asking (tracked edits).</summary>
    public async Task DeleteSelectedAsync()
    {
        if (!IsEditable || IsBusy || _layer?.DataSource is not IEditableVectorDataSource editable)
            return;

        var toDelete = SelectedProblems.Where(r => !r.CanRepair && !r.IsGone).ToList();

        if (toDelete.Count == 0)
            return;

        var question = toDelete.Count == 1
            ? string.Format(Localize("layerSettings_geometry_deleteConfirm"), toDelete[0].FeatureLabel)
            : string.Format(Localize("layerSettings_geometry_deleteManyConfirm"), FormatCount(toDelete.Count));

        if (RequestConfirmAsync is not null && !await RequestConfirmAsync(question))
            return;

        var deleted = 0;

        await EditAsync(
            Localize("layerSettings_geometry_deleting"),
            toDelete,
            row =>
            {
                editable.Remove(row.Feature);

                deleted++;
            },
            () => deleted == 1 && toDelete.Count == 1
                ? string.Format(Localize("layerSettings_geometry_deleted"), toDelete[0].FeatureLabel)
                : string.Format(Localize("layerSettings_geometry_deletedMany"), FormatCount(deleted)));
    }

    // One job: the edit of each row (tracked by the source), a repaint of the map and a new check, so that the
    // list shows what is left. Stopped halfway, the rows done so far stay done and the message says how many.
    private async Task EditAsync(string title, IReadOnlyList<GeometryProblemRow> rows, Action<GeometryProblemRow> edit, Func<string> doneMessage)
    {
        ErrorMessage = null;
        StatusMessage = null;

        Busy.Begin(title, canCancel: true);

        try
        {
            var done = await Busy.RunAsync(rows, edit);

            if (_hasHighlight)
            {
                _hasHighlight = false;

                RequestClearHighlight?.Invoke();
            }

            RequestRefreshMap?.Invoke();

            await CheckCoreAsync();

            StatusMessage = done < rows.Count
                ? $"{string.Format(Localize("layerSettings_common_stopped"), FormatCount(done), FormatCount(rows.Count))} {doneMessage()}"
                : doneMessage();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{Localize("layerSettings_geometry_failed")} {ex.Message}";
        }
        finally
        {
            Busy.End();

            RaisePropertyChanged(nameof(HasPendingChanges));
            RaiseCommandsChanged();
        }
    }

    public async Task SaveAsync()
    {
        if (IsBusy)
            return;

        try
        {
            ErrorMessage = null;
            StatusMessage = null;

            // no Cancel: a save stopped halfway would leave some changes saved and some not
            Busy.Begin(Localize("layerSettings_common_saving"), canCancel: false);

            if (RequestSaveAsync is not null)
                await RequestSaveAsync();
            else if (_layer?.DataSource is IEditableVectorDataSource editable)
                await editable.SaveChangesAsync();

            // a save that was refused or cancelled leaves the changes where they were
            if (!HasPendingChanges)
                StatusMessage = Localize("layerSettings_common_saved");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{Localize("layerSettings_trackChanges_failed")} {LayerSettingsSaveTexts.FailureReason(ex)}";
        }
        finally
        {
            Busy.End();

            RaisePropertyChanged(nameof(HasPendingChanges));
            RaiseCommandsChanged();
        }
    }

    #endregion

    private void RaiseCommandsChanged()
    {
        CheckCommand?.RaiseCanExecuteChanged();
        ShowInTableCommand?.RaiseCanExecuteChanged();
        FixSelectedCommand?.RaiseCanExecuteChanged();
        FixAllCommand?.RaiseCanExecuteChanged();
        DeleteSelectedCommand?.RaiseCanExecuteChanged();
        SaveCommand?.RaiseCanExecuteChanged();
    }

    private static string Localize(string key) => LocalizationManager.Instance[key];

    private static string FormatCount(int count) => LayerSettingsBusyState.FormatCount(count);
}
