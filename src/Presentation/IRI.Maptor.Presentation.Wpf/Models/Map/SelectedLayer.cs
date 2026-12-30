using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Presentation.Wpf.Services;
using System.Windows.Input;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf.Models.Filters;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Core.Spatial.Dtos;
using System.ComponentModel;

namespace IRI.Maptor.Presentation.Wpf.Models;

public class SelectedLayer : Notifier
{
    private IDialogService _dialogService;

    public Guid Id => AssociatedLayer?.LayerId ?? Guid.Empty;

    public VectorLayer AssociatedLayer { get; set; }

    public string LayerName => AssociatedLayer?.LayerName ?? string.Empty;

    public List<Field>? Fields { get; set; }

    private ObservableCollection<Feature<Point>> _features;
    public ObservableCollection<Feature<Point>> Features
    {
        get { return _features; }
        set
        {
            _features = value;
            RaisePropertyChanged();
            RefreshPagingView();
        }
    }


    private ObservableCollection<Feature<Point>> _highlightedFeatures = new ObservableCollection<Feature<Point>>();
    public ObservableCollection<Feature<Point>> HighlightedFeatures
    {
        get { return _highlightedFeatures; }
        set
        {
            if (_highlightedFeatures != null)
                _highlightedFeatures.CollectionChanged -= highlightedFeatures_CollectionChanged;

            _highlightedFeatures = value;
            RaisePropertyChanged();

            if (_highlightedFeatures != null)
                _highlightedFeatures.CollectionChanged += highlightedFeatures_CollectionChanged;

            RefreshHighlightedFeaturesOnMap(HighlightedFeatures);

            NotifyAll();
        }
    }

    public bool ShowSelectedOnMap { get; set; } = false;

    public bool IsSingleValueHighlighted => HighlightedFeatures?.Count == 1;

    public bool CanUndo
    {
        get
        {
            if (!IsSingleValueHighlighted || HighlightedFeatures?.FirstOrDefault() is not Feature<Point> feature)
                return false;

            return feature.Status == FeatureStatus.Updated && feature.OldVersion != null ||
                   feature.Status == FeatureStatus.New ||
                   feature.Status == FeatureStatus.Removed;
        }
    }

    public bool CanViewChanges
    {
        get
        {
            if (!IsSingleValueHighlighted || HighlightedFeatures?.FirstOrDefault() is not Feature<Point> feature)
                return false;

            return feature.Status == FeatureStatus.Updated && feature.OldVersion != null;
        }
    }

    public bool HasPendingChanges => AssociatedLayer.HasPendingChanges;

    public int CountOfSelectedFeatures => Features?.Count ?? 0;

    #region Actions and Funcs


    public Func<IEnumerable<Feature<Point>>, double?, Task>? RequestFeaturesChangedAsync { get; set; }

    public Func<IEnumerable<Feature<Point>>, double?, Task>? RequestHighlightFeaturesChangedAsync { get; set; }

    public Action<Feature<Point>>? RequestFlashSinglePoint { get; set; }

    public Action<IEnumerable<Feature<Point>>, Action>? RequestZoomTo { get; set; }

    public Func<Feature<Point>, Task>? RequestEditAsync { get; set; }

    public Action<Feature<Point>>? RequestViewChanges { get; set; }

    public Func<GeometryType, Task<Geometry<Point>?>>? RequestDrawAsync { get; set; }

    public Action? RequestRemoveSelectedLayer { get; set; }

    // wired by FeatureTable so the view can drop the DataGrid row selection
    public Action? RequestClearRowSelection { get; set; }

    // wired by FeatureTable so a cell still in edit mode is committed (and so tracked) before a command runs
    public Action? RequestCommitEdit { get; set; }

    private bool _isEditingCell;
    /// <summary>
    /// Set by the view while a cell is in edit mode. The typed value is tracked as a change only when the
    /// cell commits, so Save must be reachable meanwhile; it commits the cell first.
    /// </summary>
    public bool IsEditingCell
    {
        get => _isEditingCell;
        set
        {
            if (_isEditingCell == value)
                return;

            _isEditingCell = value;
            RaisePropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    // wired by FeatureTable so the view can scroll a row into sight (ShowAndSelect)
    public Action<Feature<Point>>? RequestScrollIntoView { get; set; }

    public Action<ILayer>? RequestRefreshLayer { get; set; }

    public Func<DomainException, Task>? RequestShowErrorMessageAsync { get; set; }

    /// <summary>Asked before a save that has changes to send; false cancels it (a versioned layer's submission).</summary>
    public Func<Task<bool>>? RequestConfirmSaveAsync { get; set; }

    /// <summary>Tells the user what a save did when that is not "done"; false when the usual message is right.</summary>
    public Func<Task<bool>>? RequestShowSaveNoteAsync { get; set; }

    #endregion


    public SelectedLayer(IDialogService dialogService, VectorLayer layer, List<Field>? fields)
    {
        _dialogService = dialogService;

        AssociatedLayer = layer;

        Fields = fields;

        // the field initializer bypasses the property setter, so subscribe here
        _highlightedFeatures.CollectionChanged += highlightedFeatures_CollectionChanged;

        // The buttons read the layer's IsBusy, which also changes when nobody touches the mouse or keyboard
        // (an edit, a save or a load ends): ask WPF to re-read them then. Weak, as the layer outlives the tab.
        if (layer is INotifyPropertyChanged notifyingLayer)
            PropertyChangedEventManager.AddHandler(notifyingLayer, OnLayerIsBusyChanged, nameof(ILayer.IsBusy));

        // The data source is the one holder of the features and their state; the table follows its changes
        // whoever made them (this table, the legend, Layer Settings, a topology fix). Weak, as the source
        // outlives the tab.
        _dispatcher = System.Windows.Threading.Dispatcher.FromThread(System.Threading.Thread.CurrentThread)
                      ?? System.Windows.Application.Current?.Dispatcher;

        if (layer?.DataSource is IEditableVectorDataSource editable)
            System.Windows.WeakEventManager<IEditableVectorDataSource, EventArgs>.AddHandler(editable, nameof(IEditableVectorDataSource.ChangesChanged), OnDataSourceChangesChanged);

        FilterManager = new FeatureTableFilterManager(fields, () => Features ?? Enumerable.Empty<Feature<Point>>());

        FilterManager.FilterChanged += OnFilterOrSortChanged;

        FilterManager.SortChanged += OnFilterOrSortChanged;
    }

    public FeatureTableFilterManager FilterManager { get; }

    private readonly System.Windows.Threading.Dispatcher? _dispatcher;

    private bool _changesRefreshPending;

    // Changes come in bursts (delete many, fix all) and possibly from another thread: one refresh per burst,
    // on the UI thread, after any DataGrid edit transaction in progress.
    private void OnDataSourceChangesChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            ApplyDataSourceChanges();
            return;
        }

        if (_changesRefreshPending)
            return;

        _changesRefreshPending = true;

        _dispatcher.BeginInvoke(new Action(() =>
        {
            _changesRefreshPending = false;
            ApplyDataSourceChanges();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void ApplyDataSourceChanges()
    {
        DropRowsTheSourceNoLongerHolds();

        // the last unsaved change was saved or undone: "unsaved only" has nothing left to list
        if (_showUnsavedChangesOnly && UnsavedChangesCount == 0)
        {
            SetShowUnsavedChangesOnly(false, refresh: false);

            if (IsServerPaged)
                _ = RequestServerPageAsync(includeCount: true);
        }

        // a page refresh already asked for (RefreshPageDeferred) runs right after this: no need for two
        if (!_pageRefreshPending)
            RefreshPagingView();

        NotifyAll();
    }

    /// <summary>
    /// A removed row the source no longer holds was deleted for good (its removal was saved, or a new feature
    /// was cancelled): it leaves the table. A removed row the source still holds is a pending deletion and stays.
    /// </summary>
    private void DropRowsTheSourceNoLongerHolds()
    {
        if (Features is null || AssociatedLayer?.DataSource is not IEditableVectorDataSource source)
            return;

        var gone = Features.Where(f => f.Status is FeatureStatus.Removed or FeatureStatus.CanceledNew && !source.Holds(f)).ToList();

        if (gone.Count == 0)
            return;

        foreach (var feature in gone)
        {
            Features.Remove(feature);

            _serverPage.Remove(feature);

            if (HighlightedFeatures?.Contains(feature) == true)
                HighlightedFeatures.Remove(feature);
        }

        if (AssociatedLayer is not null)
            AssociatedLayer.NumberOfSelectedFeatures = GetSelectedFeatures().Count();
    }

    private void OnLayerIsBusyChanged(object? sender, PropertyChangedEventArgs e) => CommandManager.InvalidateRequerySuggested();

    private void OnFilterOrSortChanged()
    {
        _currentPageIndex = 0;

        if (IsServerPaged && !ShowUnsavedChangesOnly)
            _ = RequestServerPageAsync(includeCount: true);
        else
            RefreshPageDeferred();
    }

    #region Server paging (Live layers)

    private IServerQueryableVectorDataSource? _server;

    private List<Feature<Point>> _serverPage = new();

    private int _serverTotalCount;

    private bool _hasServerCount;

    /// <summary>Only the latest request may change the table: answers to older ones are dropped.</summary>
    private int _serverRequestVersion;

    /// <summary>
    /// The table pages, filters, sorts and counts on the server (a Live layer): <see cref="Features"/> is the
    /// current page, and the totals are the server's. Unsaved edits are shown on the rows they belong to, and
    /// listed in full with <see cref="ShowUnsavedChangesOnly"/>; the server's totals do not include them.
    /// </summary>
    public bool IsServerPaged => _server is not null;

    private bool _isLoadingPage;
    public bool IsLoadingPage
    {
        get => _isLoadingPage;
        private set
        {
            if (_isLoadingPage == value)
                return;

            _isLoadingPage = value;
            RaisePropertyChanged();
        }
    }

    private bool _showUnsavedChangesOnly;
    /// <summary>Server-paged tables: list only the unsaved changes (from memory) instead of the server's pages.</summary>
    public bool ShowUnsavedChangesOnly
    {
        get => _showUnsavedChangesOnly;
        set => SetShowUnsavedChangesOnly(value, refresh: true);
    }

    private void SetShowUnsavedChangesOnly(bool value, bool refresh)
    {
        if (_showUnsavedChangesOnly == value)
            return;

        _showUnsavedChangesOnly = value;
        _currentPageIndex = 0;
        RaisePropertyChanged(nameof(ShowUnsavedChangesOnly));

        if (!refresh)
            return;

        if (!value && IsServerPaged)
            _ = RequestServerPageAsync(includeCount: true);
        else
            RefreshPagingView(preserveSelection: false);
    }

    /// <summary>
    /// How many unsaved changes the "unsaved only" switch would list: all of the layer's for a server-paged
    /// table, this table's own changed rows otherwise (a table of selected features has only some of them).
    /// </summary>
    public int UnsavedChangesCount => IsServerPaged
        ? (AssociatedLayer?.DataSource as IEditableVectorDataSource)?.GetCurrentChanges().Count ?? 0
        : Features?.Count(f => f.Status != FeatureStatus.Unchanged) ?? 0;

    /// <summary>The "unsaved only" switch and its count are shown while there is something unsaved to list.</summary>
    public bool ShowUnsavedChangesNote => UnsavedChangesCount > 0 || ShowUnsavedChangesOnly;

    // a server-paged table adds that the server's totals do not count the unsaved changes
    public string UnsavedChangesNote => string.Format(
        LocalizationManager.Instance[IsServerPaged ? "featureTable_unsavedChangesNote" : "featureTable_unsavedChangesCount"] ?? "{0}",
        UnsavedChangesCount);

    /// <summary>Switches the table to server paging and loads the first page with the count.</summary>
    public void EnableServerPaging(IServerQueryableVectorDataSource server)
    {
        _server = server;

        FilterManager.UseServerDistinctValues(async field => (await server.GetDistinctValuesAsync(field)).Values);

        RaisePropertyChanged(nameof(IsServerPaged));

        _ = RequestServerPageAsync(includeCount: true);
    }

    private async Task RequestServerPageAsync(bool includeCount)
    {
        if (_server is null || ShowUnsavedChangesOnly)
            return;

        var version = ++_serverRequestVersion;

        if (FilterManager.MatchesNothing)
        {
            ApplyServerPage(new List<Feature<Point>>(), 0);
            return;
        }

        var query = new FeatureQueryDto
        {
            Filters = FilterManager.ToServerFilters(),
            SortField = FilterManager.SortFieldName,
            SortDescending = FilterManager.SortDirection == ListSortDirection.Descending,
            PageIndex = _currentPageIndex,
            PageSize = SelectedPageSize,
            IncludeCount = includeCount || !_hasServerCount,
        };

        IsLoadingPage = true;

        try
        {
            var page = await _server.QueryPageAsync(query);

            if (version != _serverRequestVersion)
                return;

            ApplyServerPage(page.Features.ToList(), page.TotalCount);

            // the count shrank under the current page (e.g. rows deleted by others): go to the last page
            if (_serverPage.Count == 0 && _currentPageIndex > 0 && TotalPages > 0)
            {
                _currentPageIndex = TotalPages - 1;
                await RequestServerPageAsync(includeCount: false);
            }
        }
        catch (Exception ex)
        {
            if (version == _serverRequestVersion)
                await _dialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
        finally
        {
            if (version == _serverRequestVersion)
                IsLoadingPage = false;
        }
    }

    private void ApplyServerPage(List<Feature<Point>> features, int? totalCount)
    {
        if (totalCount is int total)
        {
            _serverTotalCount = total;
            _hasServerCount = true;
        }

        _serverPage = features;

        // Features is the page, so selection, zoom-to and show-on-map work on it; the setter rebinds the grid
        Features = new ObservableCollection<Feature<Point>>(features);
    }

    #endregion

    private async void highlightedFeatures_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        await RefreshHighlightedFeaturesOnMap(HighlightedFeatures);

        NotifyAll();
    }

    private void TryFlashPoint(IEnumerable<Feature<Point>> point)
    {
        if (point?.Count() == 1 && point.First().GeometryType/*TheGeometry.Type*/ == GeometryType.Point)
        {
            RequestFlashSinglePoint?.Invoke(point.First());
        }
    }


    public void UpdateSelectedFeatures(IEnumerable<Feature<Point>> items)
    {
        _currentPageIndex = 0;

        // a new selection is a new dataset; stale filters would silently blank the grid
        FilterManager.ClearAll(raiseEvent: false);
        FilterManager.ClearSort();

        Features = new ObservableCollection<Feature<Point>>(items);
    }

    public void UpdateHighlightedFeatures(IEnumerable<Feature<Point>> items)
    {
        HighlightedFeatures = new ObservableCollection<Feature<Point>>(items);
    }

    /// <summary>
    /// Brings the given features into this (client-side) table: a feature the table already lists (same
    /// object, or same non-zero Id) keeps the table's own row, so unsaved edits on it survive; any other one
    /// is appended to the rows. Column filters that would hide one of them are cleared, the table moves to
    /// the page of the first one, highlights those on that page and asks the view to scroll to it.
    /// Not for a server-paged table, whose rows are only the current server page.
    /// </summary>
    /// <returns>The table's rows standing for <paramref name="features"/>.</returns>
    public IReadOnlyList<Feature<Point>> ShowAndSelect(IEnumerable<Feature<Point>> features)
    {
        if (IsServerPaged)
            throw new InvalidOperationException("A server-paged table cannot list arbitrary features.");

        Features ??= new ObservableCollection<Feature<Point>>();

        var rows = new List<Feature<Point>>();

        // looked up in sets, not by walking the rows for each feature: thousands of features may come at once
        // (Feature has no Equals of its own, so the sets hold object references)
        var listed = new HashSet<Feature<Point>>(Features);

        var taken = new HashSet<Feature<Point>>();

        Dictionary<int, Feature<Point>>? rowOfId = null;

        foreach (var feature in features ?? Enumerable.Empty<Feature<Point>>())
        {
            if (feature is null)
                continue;

            Feature<Point>? row = null;

            if (listed.Contains(feature))
            {
                row = feature;
            }
            else if (feature.Id != 0)
            {
                if (rowOfId is null)
                {
                    rowOfId = new Dictionary<int, Feature<Point>>();

                    foreach (var existing in Features)
                    {
                        if (existing.Id != 0)
                            rowOfId.TryAdd(existing.Id, existing);
                    }
                }

                rowOfId.TryGetValue(feature.Id, out row);
            }

            if (row is null)
            {
                row = feature;

                Features.Add(row);

                listed.Add(row);

                if (row.Id != 0)
                    rowOfId?.TryAdd(row.Id, row);
            }

            if (taken.Add(row))
                rows.Add(row);
        }

        if (AssociatedLayer != null)
            AssociatedLayer.NumberOfSelectedFeatures = CountOfSelectedFeatures;

        if (rows.Count == 0)
            return rows;

        _viewFeatures = null;

        // a row hidden by the user's column filters could not be shown: drop the filters (the sort stays)
        if (FilterManager.HasActiveFilter && !rows.All(FilterManager.Matches))
        {
            FilterManager.ClearAll(raiseEvent: false);
            _viewFeatures = null;
        }

        var index = ViewFeatures.ToList().IndexOf(rows[0]);

        _currentPageIndex = index < 0 ? 0 : index / SelectedPageSize;

        RefreshPagingView(preserveSelection: false);

        var page = CurrentPageFeatures;

        var highlighted = rows.Where(page.Contains).ToList();

        UpdateHighlightedFeatures(highlighted);

        // The table view may not be bound to this tab yet (a new tab, or another tab on show). Binding the
        // grid then resets its row selection, so the view re-applies the highlight and scrolls when it
        // subscribes (TakePendingShow).
        if (RequestScrollIntoView is not null)
            RequestScrollIntoView(rows[0]);
        else
            _pendingShow = highlighted;

        return rows;
    }

    private List<Feature<Point>>? _pendingShow;

    /// <summary>
    /// Re-applies what <see cref="ShowAndSelect"/> did before a view was bound: highlights those rows again
    /// and returns the one to scroll to; null when nothing is pending. Called by the view once it is bound.
    /// </summary>
    public Feature<Point>? TakePendingShow()
    {
        var rows = _pendingShow;

        _pendingShow = null;

        if (rows is null || rows.Count == 0)
            return null;

        UpdateHighlightedFeatures(rows);

        return rows[0];
    }

    public async Task RefreshSelectedFeaturesOnMap(IEnumerable<Feature<Point>> enumerable, double? strokeThickness)
    {
        if (AssociatedLayer != null)
        {
            AssociatedLayer.NumberOfSelectedFeatures = enumerable.Count();
        }

        // a tab that does not show its rows on the map (the layer's full table) draws no selection:
        // otherwise a delete or an undo would paint every remaining row as selected
        if (!ShowSelectedOnMap || RequestFeaturesChangedAsync is null)
            return;

        await RequestFeaturesChangedAsync.Invoke(enumerable.Where(i => i.Status != FeatureStatus.Removed && i.Status != FeatureStatus.CanceledNew), strokeThickness);
    }

    public async Task RefreshHighlightedFeaturesOnMap(IEnumerable<Feature<Point>> enumerable)
    {
        if (RequestHighlightFeaturesChangedAsync is null)
            return;

        await RequestHighlightFeaturesChangedAsync.Invoke(enumerable, AssociatedLayer.DefaultSymbology?.StrokeThickness);
    }

    public void RefreshFeatureInView(Feature<Point> feature)
    {
        RefreshPageDeferred();
    }

    #region Data Grid Paging

    private ObservableCollection<int> _availablePageSizes = new ObservableCollection<int> { 50, 100, 200, 500 };
    public ObservableCollection<int> AvailablePageSizes
    {
        get => _availablePageSizes;
        set
        {
            _availablePageSizes = value ?? new ObservableCollection<int> { 50, 100, 200, 500 };
            RaisePropertyChanged();
        }
    }

    private int _selectedPageSize = 100;
    public int SelectedPageSize
    {
        get => _selectedPageSize;
        set
        {
            if (value < 1)
                return;

            _selectedPageSize = value;
            RaisePropertyChanged();

            if (IsServerPaged && !ShowUnsavedChangesOnly)
            {
                _currentPageIndex = 0;
                _ = RequestServerPageAsync(includeCount: false);
            }
            else
                RefreshPagingView();
        }
    }

    private int _currentPageIndex = 0;
    public int CurrentPageIndex
    {
        get => _currentPageIndex;
        set
        {
            if (value < 0 || (TotalPages > 0 && value >= TotalPages))
                return;

            if (_currentPageIndex == value)
                return;

            _currentPageIndex = value;

            // navigating to another page drops the row selection so that
            // delete/edit never target rows that are no longer visible
            RefreshPagingView(preserveSelection: false);

            if (IsServerPaged && !ShowUnsavedChangesOnly)
                _ = RequestServerPageAsync(includeCount: false);
        }
    }

    public int CurrentPageNumber => TotalPages == 0 ? 0 : CurrentPageIndex + 1;

    public int TotalPages => IsServerPaged && !ShowUnsavedChangesOnly
                                ? (_serverTotalCount == 0 ? 0 : (int)Math.Ceiling(_serverTotalCount / (double)SelectedPageSize))
                                : ViewFeatures.Count == 0
                                    ? 0
                                    : (int)Math.Ceiling(ViewFeatures.Count / (double)SelectedPageSize);

    private IReadOnlyList<Feature<Point>>? _viewFeatures;

    /// <summary>Features after applying the column filters and sort; the paging source.</summary>
    public IReadOnlyList<Feature<Point>> ViewFeatures => _viewFeatures ??= ComputeViewFeatures();

    private IReadOnlyList<Feature<Point>> ComputeViewFeatures()
    {
        // server-paged: the page as the server sent it (already filtered and sorted there)
        if (IsServerPaged && !ShowUnsavedChangesOnly)
            return _serverPage;

        // unsaved only: a server-paged table lists the source's changes (they are on no server page), any
        // other table its own rows that have one
        var source = IsServerPaged
            ? (AssociatedLayer?.DataSource as IEditableVectorDataSource)?.GetCurrentChanges() ?? new List<Feature<Point>>()
            : ShowUnsavedChangesOnly
                ? Features?.Where(f => f.Status != FeatureStatus.Unchanged).ToList()
                : (IList<Feature<Point>>?)Features;

        if (source is null || source.Count == 0)
            return Array.Empty<Feature<Point>>();

        IEnumerable<Feature<Point>> result = source;

        if (FilterManager.HasActiveFilter)
            result = result.Where(FilterManager.Matches);

        result = FilterManager.ApplySort(result);

        return ReferenceEquals(result, source) && source is IReadOnlyList<Feature<Point>> list ? list : result.ToList();
    }

    public int CountOfFilteredFeatures => IsServerPaged && !ShowUnsavedChangesOnly ? _serverTotalCount : ViewFeatures.Count;

    public ObservableCollection<Feature<Point>> CurrentPageFeatures
    {
        get
        {
            if (ViewFeatures.Count == 0)
                return new ObservableCollection<Feature<Point>>();

            // a server page is already the page
            if (IsServerPaged && !ShowUnsavedChangesOnly)
                return new ObservableCollection<Feature<Point>>(ViewFeatures);

            return new ObservableCollection<Feature<Point>>(ViewFeatures.Skip(CurrentPageIndex * SelectedPageSize).Take(SelectedPageSize));
        }
    }

    private readonly ObservableCollection<FeatureRow> _currentPageRows = new();

    /// <summary>
    /// The rows of the grid: one per feature of the current page. The collection is the same object for the
    /// tab's whole life and is changed as little as possible, so the grid keeps its selection and its scroll
    /// position when a row only changes state (deleted, undone, edited, saved).
    /// </summary>
    public ObservableCollection<FeatureRow> CurrentPageRows => _currentPageRows;

    /// <summary>The grid row of a feature of the current page; null when it is not on this page.</summary>
    public FeatureRow? FindRow(Feature<Point>? feature)
    {
        if (feature is null)
            return null;

        foreach (var row in _currentPageRows)
        {
            if (ReferenceEquals(row.Feature, feature))
                return row;
        }

        return null;
    }

    /// <summary>
    /// Makes <see cref="CurrentPageRows"/> list <paramref name="page"/>. The same features: the rows are only
    /// refreshed. Some of them gone, or some added at the end (a saved deletion, a cancelled or an added
    /// feature): just those rows leave or join. Anything else (another page, a filter, a sort, another
    /// selection) is a new list.
    /// </summary>
    private void SyncPageRows(IList<Feature<Point>> page)
    {
        var rows = _currentPageRows;

        var common = Math.Min(rows.Count, page.Count);

        var samePrefix = true;

        for (int i = 0; i < common && samePrefix; i++)
            samePrefix = ReferenceEquals(rows[i].Feature, page[i]);

        // the same features, possibly with more at the end
        if (samePrefix && page.Count >= rows.Count)
        {
            foreach (var row in rows)
                row.Refresh();

            for (int i = rows.Count; i < page.Count; i++)
                rows.Add(new FeatureRow(page[i]));

            return;
        }

        // some rows gone, the others in the same order
        if (page.Count < rows.Count)
        {
            var kept = new HashSet<Feature<Point>>(page);

            if (rows.Where(r => kept.Contains(r.Feature)).Select(r => r.Feature).SequenceEqual(page))
            {
                for (int i = rows.Count - 1; i >= 0; i--)
                {
                    if (!kept.Contains(rows[i].Feature))
                        rows.RemoveAt(i);
                }

                foreach (var row in rows)
                    row.Refresh();

                return;
            }
        }

        // another list: a cell still open belongs to a row that is about to leave
        if (IsEditingCell)
            RequestCommitEdit?.Invoke();

        rows.Clear();

        foreach (var feature in page)
            rows.Add(new FeatureRow(feature));
    }

    private bool _pageRefreshPending;

    // Coalesces refresh requests and defers them past any in-progress DataGrid edit
    // transaction; rebinding the page mid-transaction throws InvalidOperationException.
    private void RefreshPageDeferred()
    {
        if (_pageRefreshPending)
            return;

        _pageRefreshPending = true;

        // the same dispatcher as the data source's changes use (OnDataSourceChangesChanged), so the two
        // deferred refreshes run in the order they were asked for
        var dispatcher = _dispatcher ?? System.Windows.Application.Current?.Dispatcher;

        if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            _pageRefreshPending = false;
            RefreshPagingView();
            return;
        }

        dispatcher.BeginInvoke(new Action(() =>
        {
            _pageRefreshPending = false;
            RefreshPagingView();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void RefreshPagingView(bool preserveSelection = true)
    {
        _viewFeatures = null;

        // snapshot before rebinding: replacing the grid's ItemsSource clears its
        // selection, which flows back into HighlightedFeatures
        var snapshot = preserveSelection ? HighlightedFeatures?.ToList() : null;

        if (TotalPages > 0 && _currentPageIndex >= TotalPages)
            _currentPageIndex = TotalPages - 1;

        if (_currentPageIndex < 0)
            _currentPageIndex = 0;

        RaisePropertyChanged(nameof(CurrentPageFeatures));
        RaisePropertyChanged(nameof(CurrentPageIndex));
        RaisePropertyChanged(nameof(CurrentPageNumber));
        RaisePropertyChanged(nameof(TotalPages));
        RaisePropertyChanged(nameof(CountOfSelectedFeatures));
        RaisePropertyChanged(nameof(CountOfFilteredFeatures));
        RaisePropertyChanged(nameof(UnsavedChangesCount));
        RaisePropertyChanged(nameof(ShowUnsavedChangesNote));
        RaisePropertyChanged(nameof(UnsavedChangesNote));

        var page = CurrentPageFeatures;

        // the grid's rows follow; when the list is another one, the grid drops its selection, which flows
        // back into HighlightedFeatures and is restored below
        SyncPageRows(page);

        var restored = snapshot?.Where(f => page.Contains(f)).ToList() ?? new List<Feature<Point>>();

        var current = HighlightedFeatures;

        var isSame = current != null && current.Count == restored.Count && restored.All(current.Contains);

        if (!isSame)
            UpdateHighlightedFeatures(restored);

        CommandManager.InvalidateRequerySuggested();
    }

    #endregion

    public IEnumerable<Feature<Point>> GetSelectedFeatures(bool includeRemoved = false)
    {
        return Features.Where(i => includeRemoved || i.Status != FeatureStatus.Removed && i.Status != FeatureStatus.CanceledNew);
    }

    public bool UpdateGeometry(Feature<Point> feature, Geometry<Point> newGeometry)
    {
        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null)
            return false;

        if (Features is null)
            return false;

        if (!dataSource.UpdateGeometry(feature, newGeometry))
            return false;

        // in order to update the RowHeader icon
        RefreshFeatureInView(feature);

        NotifyAll();

        return true;
    }

    /// <summary>
    /// Tracks an attribute edit the grid already wrote into <paramref name="feature"/>. False when it was not
    /// tracked (the layer cannot be edited, or the row is not one of the layer's own features): the caller
    /// then puts the old values back, as nothing would be saved.
    /// </summary>
    public bool UpdateAttributes(Feature<Point> feature, Dictionary<string, object> oldAttributes)
    {
        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null)
            return false;

        if (Features is null)
            return false;

        if (!dataSource.UpdateAttributes(feature, oldAttributes))
            return false;

        // in order to update the RowHeader icon
        RefreshFeatureInView(feature);

        NotifyAll();

        return true;
    }


    public async Task UndoAllChangesAsync()
    {
        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null || !dataSource.HasPendingChanges)
            return;

        var features = dataSource.GetCurrentChanges();

        foreach (var feature in features)
        {
            UndoFeatureChanges(dataSource, feature);
        }

        NotifyAll();

        RequestRefreshLayer?.Invoke(AssociatedLayer);

        await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), AssociatedLayer?.DefaultSymbology?.StrokeThickness);
    }

    private void UndoFeatureChanges(IEditableVectorDataSource dataSource, Feature<Point> feature)
    {
        if (feature is null)
            return;

        if (feature.Status == FeatureStatus.Updated && feature.OldVersion != null)
        {
            dataSource.UndoChanges(feature);
        }
        else if (feature.Status == FeatureStatus.Removed)
        {
            dataSource.UndoChanges(feature);
        }
        else if (feature.Status == FeatureStatus.New)
        {
            dataSource.Remove(feature);

            Features?.Remove(feature);

            HighlightedFeatures?.Remove(feature);
        }

        RefreshFeatureInView(feature);
    }

    private void NotifyAll()
    {
        RaisePropertyChanged(nameof(IsSingleValueHighlighted));
        RaisePropertyChanged(nameof(CountOfSelectedFeatures));
        RaisePropertyChanged(nameof(CanUndo));
        RaisePropertyChanged(nameof(CanViewChanges));
        RaisePropertyChanged(nameof(HasPendingChanges));
        RaisePropertyChanged(nameof(UnsavedChangesCount));
        RaisePropertyChanged(nameof(ShowUnsavedChangesNote));
        RaisePropertyChanged(nameof(UnsavedChangesNote));
        RaisePropertyChanged(nameof(AsksGeometryType));

        CommandManager.InvalidateRequerySuggested();
    }


    private bool CanExecuteAddFeature()
    {
        if (this.AssociatedLayer is null)
            return false;

        if (this.AssociatedLayer.IsBusy)
            return false;

        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null)
            return false;

        var vectorDataSource = AssociatedLayer?.DataSource as VectorDataSource;

        var geometryType = vectorDataSource?.GeometryType;

        return geometryType != null && geometryType != GeometryType.None;
    }

    private bool CanExecuteDeleteFeature()
    {
        if (this.AssociatedLayer is null)
            return false;

        if (this.AssociatedLayer.IsBusy)
            return false;

        return HighlightedFeatures?.Any(f => f.Status != FeatureStatus.Removed && f.Status != FeatureStatus.CanceledNew) == true;
    }

    private bool CanExecuteEditFeature()
    {
        if (this.AssociatedLayer is null)
            return false;

        if (this.AssociatedLayer.IsBusy)
            return false;

        if (AssociatedLayer.DataSource is not IEditableVectorDataSource)
            return false;

        // a removed row has no geometry to edit: the result would be thrown away
        return IsSingleValueHighlighted &&
               HighlightedFeatures!.First().Status is not (FeatureStatus.Removed or FeatureStatus.CanceledNew);
    }

    private bool CanExecuteUndoEditFeature()
    {
        if (this.AssociatedLayer is null)
            return false;

        if (this.AssociatedLayer.IsBusy)
            return false;

        return CanUndo;
    }

    private bool CanExecuteSaveChanges()
    {

        if (this.AssociatedLayer is null)
            return false;

        if (this.AssociatedLayer.IsBusy)
            return false;

        return HasPendingChanges || IsEditingCell;
    }


    /// <summary>
    /// True while the layer cannot say what kind of geometry it holds: it is empty and its definition does not
    /// say either. The table then asks the user (point, line or polygon) before the first feature is drawn.
    /// </summary>
    public bool AsksGeometryType =>
        AssociatedLayer?.DataSource is IEditableVectorDataSource && (AssociatedLayer.DataSource as VectorDataSource)?.GeometryType is null;

    /// <param name="chosenType">The kind the user picked, for a layer that does not know its own.</param>
    private async Task AddAsync(GeometryType? chosenType = null)
    {
        try
        {
            var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

            if (dataSource is null || RequestDrawAsync is null)
                return;

            var vectorDataSource = AssociatedLayer?.DataSource as VectorDataSource;

            // the layer's own kind wins; without it nothing is drawn until the user has picked one
            if ((vectorDataSource?.GeometryType ?? chosenType) is not GeometryType geometryType)
                return;

            RequestCommitEdit?.Invoke();
            //var srid = AssociatedLayer?.DataSource?.Srid ?? 0;

            // todo
            // this should be changed to draw geometry using the layers type
            //var emptyGeometry = Geometry<Point>.CreateEmpty(geometryType, srid);
            var geometry = await RequestDrawAsync(geometryType);

            if (geometry is null)
                return;

            this.AssociatedLayer!.IsBusy = true;

            var attributes = new Dictionary<string, object>();

            if (Fields != null)
            {
                foreach (var field in Fields)
                    attributes[field.Name] = field.GetDefaultValue();
            }

            AddNewFeature(dataSource, geometry, attributes);

            // server-paged: the new row is on no server page yet; it is in the unsaved changes
            if (IsServerPaged)
                SetShowUnsavedChangesOnly(true, refresh: false);

            // an active filter could hide the just-added row, and an active sort would not
            // place it on the last page; clear both so it is guaranteed visible
            if (FilterManager.HasActiveFilter)
                FilterManager.ClearAll(raiseEvent: false);

            FilterManager.ClearSort();

            // TotalPages below must see the added feature
            _viewFeatures = null;

            // make the new row visible: it is appended at the end, on the last page
            if (TotalPages > 0 && CurrentPageIndex != TotalPages - 1)
                CurrentPageIndex = TotalPages - 1;
            else
                RefreshPagingView();

            NotifyAll();

            await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), AssociatedLayer?.DefaultSymbology?.StrokeThickness);

            RequestRefreshLayer?.Invoke(AssociatedLayer);

            //RequestEdit?.Invoke(newFeature);
        }
        catch (DomainException ex)
        {
            await _dialogService.ShowErrorMessage(ex);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
        finally
        {
            if (this.AssociatedLayer != null)
                this.AssociatedLayer.IsBusy = false;
        }
        // IsBusy = false makes the buttons re-read their state (OnLayerIsBusyChanged)
    }

    /// <summary>A new feature of the layer with the next ID, tracked by the source as added and put in the table's rows.</summary>
    private Feature<Point> AddNewFeature(IEditableVectorDataSource dataSource, Geometry<Point> geometry, Dictionary<string, object> attributes)
    {
        var newFeature = new Feature<Point>(geometry, attributes)
        {
            Id = dataSource.GetNewId()
        };

        newFeature.MarkAsNew();

        dataSource.Add(newFeature);

        Features ??= new ObservableCollection<Feature<Point>>();

        Features.Add(newFeature);

        return newFeature;
    }

    /// <summary>
    /// Puts the pieces of a line that was split in an edit (<see cref="SplitPieces"/>) in place of
    /// <paramref name="feature"/>: the first piece becomes the feature's geometry, so the feature keeps its ID and
    /// its row; every other piece becomes a new feature with a new ID and a copy of the feature's attributes (a
    /// field that cannot be written gets its default, as in a newly added feature). They are tracked as one
    /// updated and so many added features, like an edit and an Add done by hand. False, with nothing changed, when
    /// the layer cannot be edited or the first piece is what the feature already has.
    /// </summary>
    public bool SplitFeature(Feature<Point> feature, IReadOnlyList<Geometry<Point>> pieces)
    {
        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null || Features is null || feature is null || pieces is null || pieces.Count == 0)
            return false;

        if (!UpdateGeometry(feature, pieces[0]))
            return false;

        if (pieces.Count == 1)
            return true;

        foreach (var piece in pieces.Skip(1))
        {
            var attributes = feature.Attributes is null
                ? new Dictionary<string, object>()
                : new Dictionary<string, object>(feature.Attributes);

            if (Fields != null)
            {
                foreach (var field in Fields.Where(f => !f.CanWrite))
                    attributes[field.Name] = field.GetDefaultValue();
            }

            AddNewFeature(dataSource, piece, attributes);
        }

        // server-paged: the new rows are on no server page yet; they are in the unsaved changes
        if (IsServerPaged)
            SetShowUnsavedChangesOnly(true, refresh: false);

        // the pages must see the added rows
        _viewFeatures = null;

        RefreshPagingView();

        NotifyAll();

        return true;
    }

    private async Task DeleteAsync()
    {
        try
        {
            RequestCommitEdit?.Invoke();

            var message = IRI.Maptor.Presentation.Core.Properties.Resources.dialog_msg_confirmDeleteFeatures;

            if (await _dialogService.ShowYesNoDialogAsync(message) == false)
                return;

            this.AssociatedLayer.IsBusy = true;

            var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

            if (dataSource is null || HighlightedFeatures is null || HighlightedFeatures.Count < 1)
                return;

            var toRemove = HighlightedFeatures.Where(f => f.Status != FeatureStatus.Removed && f.Status != FeatureStatus.CanceledNew).ToList();

            foreach (var feature in toRemove)
            {
                dataSource.Remove(feature);

                // deleting a not-yet-saved feature cancels it entirely; drop its row too
                if (feature.Status == FeatureStatus.CanceledNew)
                    Features?.Remove(feature);
            }

            if (RequestClearRowSelection != null)
                RequestClearRowSelection.Invoke();
            else
                HighlightedFeatures.Clear();

            RefreshPagingView();

            NotifyAll();

            RequestRefreshLayer?.Invoke(AssociatedLayer);

            await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), AssociatedLayer?.DefaultSymbology?.StrokeThickness);
        }
        catch (DomainException ex)
        {
            await _dialogService.ShowErrorMessage(ex);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
        finally
        {
            this.AssociatedLayer.IsBusy = false;
        }
    }

    private async Task EditAsync()
    {
        RequestCommitEdit?.Invoke();

        var feature = IsSingleValueHighlighted ? HighlightedFeatures!.First() : null;

        if (feature != null && RequestEditAsync != null)
            await RequestEditAsync.Invoke(feature);

        NotifyAll();
    }

    public async Task UndoCurrentRowChangesAsync()
    {
        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null || !CanUndo || dataSource.IsInitializing || dataSource.IsProcessing)
            return;

        var feature = IsSingleValueHighlighted ? HighlightedFeatures!.First() : null;

        UndoFeatureChanges(dataSource, feature);

        NotifyAll();

        RequestRefreshLayer?.Invoke(AssociatedLayer);

        await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), AssociatedLayer?.DefaultSymbology?.StrokeThickness);
    }

    private async Task UndoChangesAsync()
    {
        RequestCommitEdit?.Invoke();

        var message = IRI.Maptor.Presentation.Core.Properties.Resources.dialog_msg_discardPendingChanges;

        if (await _dialogService.ShowYesNoDialogAsync(message) == false)
            return;

        await UndoCurrentRowChangesAsync();
    }


    public async Task SaveChangesAsync()
    {
        try
        {
            var editableSource = AssociatedLayer.DataSource as IEditableVectorDataSource;

            if (editableSource is null)
                return;

            // a cell still in edit mode: its value becomes a tracked change now, so it is saved too
            RequestCommitEdit?.Invoke();

            // Save was pressed with only an open cell, and the cell held no change
            if (!editableSource.HasPendingChanges)
                return;

            // a versioned layer sends its changes to review instead of saving them: the user is asked first, as
            // from the legend
            if (RequestConfirmSaveAsync is not null && !await RequestConfirmSaveAsync())
                return;

            await editableSource.SaveChangesAsync();

            // Marshal grid refresh to UI thread; HTTP completion may have resumed on a background thread
            await DispatcherInvokeAsync(() =>
            {
                // only what was really saved: a removed row the source still holds stays (and stays red)
                DropRowsTheSourceNoLongerHolds();

                // rebind the visible page; features now have Status=Unchanged
                RefreshPagingView();

                NotifyAll();

                // server-paged: the saved rows are now the server's; reload the page and the count
                if (IsServerPaged)
                {
                    SetShowUnsavedChangesOnly(false, refresh: false);
                    _ = RequestServerPageAsync(includeCount: true);
                }
            });

            if (RequestShowSaveNoteAsync is null || !await RequestShowSaveNoteAsync())
                await this._dialogService?.ShowMessage_DoneSuccessfully();
        }
        catch (DomainException ex)
        {
            await RequestShowErrorMessageAsync(ex);
        }
        catch (Exception ex)
        {
            await RequestShowErrorMessageAsync(new MaptorUnknownException(ex.Message));
        }
    }


    #region Commands

    private RelayCommand? _addCommand;
    public RelayCommand AddCommand
    {
        get
        {
            if (_addCommand is null)
            {
                _addCommand = new RelayCommand(
                    async param => await this.AddAsync(param as GeometryType?),
                    param => this.CanExecuteAddFeature());
            }

            return _addCommand;
        }
    }


    private RelayCommand? _deleteCommand;
    public RelayCommand DeleteCommand
    {
        get
        {
            if (_deleteCommand is null)
            {
                _deleteCommand = new RelayCommand(async param => await this.DeleteAsync(), param => CanExecuteDeleteFeature());
            }

            return _deleteCommand;
        }
    }


    private RelayCommand? _editCommand;
    public RelayCommand EditCommand
    {
        get
        {
            if (_editCommand is null)
            {
                _editCommand = new RelayCommand(async param => await EditAsync(), param => CanExecuteEditFeature());
            }

            return _editCommand;
        }
    }


    private RelayCommand? _separatePartsCommand;

    /// <summary>Makes every part of the chosen multi-part feature a feature of its own (see <see cref="SeparateParts"/>).</summary>
    public RelayCommand SeparatePartsCommand
        => _separatePartsCommand ??= new RelayCommand(async param => await SeparatePartsAsync(), param => CanExecuteSeparateParts());

    // one row chosen, of a layer that can be edited, with a geometry of two or more parts
    private bool CanExecuteSeparateParts()
        => CanExecuteEditFeature() && SplitPieces.OfParts(HighlightedFeatures!.First().TheGeometry) is { Count: >= 2 };

    private async Task SeparatePartsAsync()
    {
        RequestCommitEdit?.Invoke();

        if (!CanExecuteSeparateParts())
            return;

        try
        {
            if (!SeparateParts(HighlightedFeatures!.First()))
                return;

            RequestRefreshLayer?.Invoke(AssociatedLayer);

            await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), AssociatedLayer?.DefaultSymbology?.StrokeThickness);
        }
        catch (DomainException ex)
        {
            await _dialogService.ShowErrorMessage(ex);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
    }

    /// <summary>
    /// Takes a multi-part feature apart: its biggest part stays the feature (same ID, same row), every other part
    /// becomes a new feature with a copy of its attributes (<see cref="SplitFeature"/>). False, with nothing
    /// changed, when the feature has fewer than two parts or the layer cannot be edited.
    /// </summary>
    public bool SeparateParts(Feature<Point> feature)
        => SplitPieces.OfParts(feature?.TheGeometry) is { Count: >= 2 } parts && SplitFeature(feature!, parts);

    private RelayCommand? _mergeCommand;

    /// <summary>Merges the chosen line features into the first one chosen (see <see cref="MergeFeatures"/>), after the user agrees.</summary>
    public RelayCommand MergeCommand
        => _mergeCommand ??= new RelayCommand(async param => await MergeAsync(), param => CanExecuteMerge());

    // two rows or more chosen, of a layer that can be edited, all lines and none deleted
    private bool CanExecuteMerge()
        => AssociatedLayer is { IsBusy: false, DataSource: IEditableVectorDataSource }
           && HighlightedFeatures is { Count: >= 2 } chosen
           && chosen.All(f => f.Status is not (FeatureStatus.Removed or FeatureStatus.CanceledNew) && IsLine(f.TheGeometry));

    private static bool IsLine(Geometry<Point>? geometry) => MergedLines.IsLine(geometry);

    private async Task MergeAsync()
    {
        RequestCommitEdit?.Invoke();

        if (!CanExecuteMerge())
            return;

        var chosen = HighlightedFeatures!.ToList();

        try
        {
            var message = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                IRI.Maptor.Presentation.Core.Properties.Resources.dialog_msg_confirmMergeFeatures, chosen.Count, chosen[0].Id);

            if (await _dialogService.ShowYesNoDialogAsync(message) == false)
                return;

            if (!MergeFeatures(chosen))
                return;

            RequestRefreshLayer?.Invoke(AssociatedLayer);

            await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), AssociatedLayer?.DefaultSymbology?.StrokeThickness);
        }
        catch (DomainException ex)
        {
            await _dialogService.ShowErrorMessage(ex);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
    }

    /// <summary>
    /// Merges line features into the first of <paramref name="features"/> (the row chosen first): it keeps its ID,
    /// its row and its attributes and gets the lines of all of them, joined where two ends are at exactly the same
    /// place (<see cref="IRI.Maptor.Core.Spatial.Analysis.LineMerge"/>); lines that do not touch become parts of a
    /// multi-line. The others are deleted with their attributes. Tracked as one updated and so many deleted
    /// features, as an edit and a Delete done by hand. False, with nothing changed, for fewer than two features, one
    /// that is not a line, or a layer that cannot be edited.
    /// </summary>
    public bool MergeFeatures(IReadOnlyList<Feature<Point>> features)
    {
        var dataSource = AssociatedLayer?.DataSource as IEditableVectorDataSource;

        if (dataSource is null || Features is null || features is null || features.Count < 2 || features.Any(f => f is null || !IsLine(f.TheGeometry)))
            return false;

        var first = features[0];

        if (MergedLines.Of(features.Select(f => f.TheGeometry).ToList()) is not { } merged)
            return false;

        if (!UpdateGeometry(first, merged))
            return false;

        foreach (var other in features.Skip(1))
        {
            dataSource.Remove(other);

            // a feature not saved yet is cancelled entirely: its row goes too
            if (other.Status == FeatureStatus.CanceledNew)
                Features.Remove(other);

            HighlightedFeatures?.Remove(other);
        }

        _viewFeatures = null;

        RefreshPagingView();

        NotifyAll();

        return true;
    }

    /// <summary>
    /// Asks the map to let the user click the neighbours of the given polygon that are to fit it, and gives back
    /// the picks; null when the user left without applying. Set by the map's view model; while it is not, "Align
    /// neighbours" is disabled.
    /// </summary>
    public Func<Feature<Point>, Task<AlignSession?>>? RequestPickNeighboursAsync { get; set; }

    private RelayCommand? _alignNeighboursCommand;

    /// <summary>
    /// Makes neighbours fit the chosen polygon: the user clicks them on the map, then each gives up what it shares
    /// with the chosen polygon and takes the pockets closed in between the two (see <see cref="AlignNeighbours"/>).
    /// The chosen polygon is not changed.
    /// </summary>
    public RelayCommand AlignNeighboursCommand
        => _alignNeighboursCommand ??= new RelayCommand(async param => await AlignNeighboursAsync(), param => CanExecuteAlignNeighbours());

    // one row chosen, of a layer that can be edited, a polygon
    private bool CanExecuteAlignNeighbours()
        => RequestPickNeighboursAsync is not null && CanExecuteEditFeature() && AlignSession.IsPolygon(HighlightedFeatures!.First().TheGeometry);

    private async Task AlignNeighboursAsync()
    {
        RequestCommitEdit?.Invoke();

        if (!CanExecuteAlignNeighbours())
            return;

        var layer = AssociatedLayer;

        layer.IsBusy = true;

        try
        {
            // the table's own selection is taken off the map while neighbours are picked, so only the chosen
            // polygon and the picks show; it comes back however the picking ends
            if (ShowSelectedOnMap && RequestFeaturesChangedAsync is not null)
                await RequestFeaturesChangedAsync.Invoke(Enumerable.Empty<Feature<Point>>(), null);

            try
            {
                var session = await RequestPickNeighboursAsync!.Invoke(HighlightedFeatures!.First());

                if (session is not null && AlignNeighbours(session) > 0)
                    RequestRefreshLayer?.Invoke(layer);
            }
            finally
            {
                await RefreshSelectedFeaturesOnMap(GetSelectedFeatures(), layer?.DefaultSymbology?.StrokeThickness);

                await RefreshHighlightedFeaturesOnMap(HighlightedFeatures);
            }
        }
        catch (DomainException ex)
        {
            await _dialogService.ShowErrorMessage(ex);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
        finally
        {
            layer.IsBusy = false;
        }
    }

    /// <summary>
    /// Gives every picked neighbour of <paramref name="session"/> its aligned shape, each tracked as an updated
    /// feature, as an edit done by hand; the reference is not touched. Returns how many were changed (0 for a layer
    /// that cannot be edited).
    /// </summary>
    public int AlignNeighbours(AlignSession session)
    {
        if (session is null || AssociatedLayer?.DataSource is not IEditableVectorDataSource)
            return 0;

        return session.Picked.Count(p => p.Alignment.Result is { } shape && UpdateGeometry(p.Feature, shape));
    }

    private RelayCommand? _undoChangesCommand;
    public RelayCommand UndoChangesCommand
    {
        get
        {
            if (_undoChangesCommand is null)
            {
                _undoChangesCommand = new RelayCommand(async param => await UndoChangesAsync(), param => CanExecuteUndoEditFeature());
            }

            return _undoChangesCommand;
        }
    }


    private RelayCommand? _saveChangesCommand;
    public RelayCommand SaveChangesCommand
    {
        get
        {
            if (_saveChangesCommand is null)
                _saveChangesCommand = new RelayCommand(async param => await SaveChangesAsync(), _ => CanExecuteSaveChanges());

            return _saveChangesCommand;
        }
    }


    private RelayCommand? _removeSelectedLayerCommand;
    public RelayCommand RemoveSelectedLayerCommand
    {
        get
        {
            if (_removeSelectedLayerCommand is null)
                _removeSelectedLayerCommand = new RelayCommand(param => RequestRemoveSelectedLayer?.Invoke());

            return _removeSelectedLayerCommand;
        }
    }


    private RelayCommand? _viewChangesCommand;
    public RelayCommand ViewChangesCommand
    {
        get
        {
            if (_viewChangesCommand is null)
            {
                _viewChangesCommand = new RelayCommand(param =>
                {
                    if (IsSingleValueHighlighted && HighlightedFeatures?.FirstOrDefault() is Feature<Point> feature)
                        RequestViewChanges?.Invoke(feature);
                }, param => CanViewChanges);
            }
            return _viewChangesCommand;
        }
    }


    private RelayCommand? _zoomToCommand;
    public RelayCommand ZoomToCommand
    {
        get
        {
            if (_zoomToCommand is null)
                _zoomToCommand = new RelayCommand(param => RequestZoomTo?.Invoke(HighlightedFeatures, () => { TryFlashPoint(HighlightedFeatures); }));

            return _zoomToCommand;
        }
    }


    private RelayCommand? _toggleUnsavedChangesCommand;
    public RelayCommand ToggleUnsavedChangesCommand =>
        _toggleUnsavedChangesCommand ??= new RelayCommand(param => ShowUnsavedChangesOnly = !ShowUnsavedChangesOnly);


    private RelayCommand? _goToNextPageCommand;
    public RelayCommand GoToNextPageCommand =>
        _goToNextPageCommand ??= new RelayCommand(
            param => CurrentPageIndex++,
            param => CurrentPageIndex < TotalPages - 1);


    private RelayCommand? _goToPreviousPageCommand;
    public RelayCommand GoToPreviousPageCommand =>
        _goToPreviousPageCommand ??= new RelayCommand(
            param => CurrentPageIndex--,
            param => CurrentPageIndex > 0);


    private RelayCommand? _goToFirstPageCommand;
    public RelayCommand GoToFirstPageCommand =>
        _goToFirstPageCommand ??= new RelayCommand(
            param => CurrentPageIndex = 0,
            param => CurrentPageIndex > 0);


    private RelayCommand? _goToLastPageCommand;
    public RelayCommand GoToLastPageCommand =>
        _goToLastPageCommand ??= new RelayCommand(
            param => CurrentPageIndex = TotalPages - 1,
            param => CurrentPageIndex < TotalPages - 1);


    #endregion

    /// <summary>
    /// Marshals the action to the UI thread. WPF requires collection/property updates on the UI thread.
    /// If no dispatcher is available (e.g. unit tests), runs the action directly.
    /// </summary>
    private static Task DispatcherInvokeAsync(Action action)
    {
        var app = System.Windows.Application.Current;

        // a dispatcher whose thread has ended never runs what it is given, and the caller would wait for ever
        // (unit tests: the application object outlives the thread of the test that made it)
        if (app?.Dispatcher == null || app.Dispatcher.HasShutdownStarted || app.Dispatcher.HasShutdownFinished || !app.Dispatcher.Thread.IsAlive)
        {
            action();
            return Task.CompletedTask;
        }
        if (app.Dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return app.Dispatcher.InvokeAsync(action).Task;
    }
}
