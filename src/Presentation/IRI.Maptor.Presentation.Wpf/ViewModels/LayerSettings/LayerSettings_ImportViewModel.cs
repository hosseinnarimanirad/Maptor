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
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Topology.Importing;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>A layer of the map the import can take its rows from.</summary>
public class ImportSourceOption
{
    public ImportSourceOption(VectorLayer layer) => Layer = layer;

    public VectorLayer Layer { get; }

    public string Title => Layer.LayerName;

    public override string ToString() => Title;
}

/// <summary>A choice in a mapping row's list: a column of the source, or none.</summary>
public class ImportSourceColumn
{
    public ImportSourceColumn(string? name, string display)
    {
        Name = name;
        Display = display;
    }

    /// <summary>The source column's name; null for "none".</summary>
    public string? Name { get; }

    public string Display { get; }

    public override string ToString() => Display;
}

/// <summary>One row of the mapping grid: a field of the layer and the source column it takes its values from.</summary>
public class ImportMappingRow : Notifier
{
    private readonly Action<ImportMappingRow> _changed;

    private ImportSourceColumn _selectedSource;

    private bool _useDomain;

    public ImportMappingRow(ImportField field, IReadOnlyList<ImportSourceColumn> sourceOptions, string? sourceName, Action<ImportMappingRow> changed)
    {
        Field = field;
        SourceOptions = sourceOptions;
        _changed = changed;
        _selectedSource = sourceOptions.FirstOrDefault(o => o.Name is not null && string.Equals(o.Name, sourceName, StringComparison.OrdinalIgnoreCase)) ?? sourceOptions[0];
        _useDomain = HasDomain;
    }

    public ImportField Field { get; }

    /// <summary>The field as the user knows it: its alias, with the name when they differ.</summary>
    public string Title => string.IsNullOrWhiteSpace(Field.Alias) || Field.Alias == Field.Name ? Field.Name : $"{Field.Alias} ({Field.Name})";

    public string TypeText => Field.Length > 0 ? $"{Field.DataType} ({Field.Length})" : Field.DataType.ToString();

    /// <summary>Without a source column no row of the file would fit: the field cannot be empty and has no default.</summary>
    public bool IsRequired => Field.IsRequired && Field.DefaultValue is null;

    /// <summary>The field has a list of allowed values that the import can hold the source to (text and numbers only).</summary>
    public bool HasDomain => Field.Domain is not null
        && Field.DataType is FieldDataType.Text or FieldDataType.Integer or FieldDataType.Long or FieldDataType.Double or FieldDataType.Decimal;

    /// <summary>The first item is "none"; the list is made once per source and never replaced (a combo box whose list is replaced drops its choice).</summary>
    public IReadOnlyList<ImportSourceColumn> SourceOptions { get; }

    public ImportSourceColumn SelectedSource
    {
        get => _selectedSource;
        set
        {
            value ??= SourceOptions[0];

            if (ReferenceEquals(_selectedSource, value))
                return;

            _selectedSource = value;

            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsMissing));

            _changed(this);
        }
    }

    public string? SourceName => _selectedSource.Name;

    /// <summary>Values and codes of the field's allowed values only; off takes the source value as it is.</summary>
    public bool UseDomain
    {
        get => _useDomain && HasDomain;
        set
        {
            if (_useDomain == value)
                return;

            _useDomain = value;

            RaisePropertyChanged();
        }
    }

    /// <summary>A required field with no source column.</summary>
    public bool IsMissing => IsRequired && SourceName is null;

    public ImportFieldMapping ToMapping() => new(Field, SourceName, UseDomain ? Field.Domain : null);
}

/// <summary>
/// Layer Settings › Import: which layer of the map the new features come from and which of its columns fills each
/// field of this layer (first stage), then the check that turns the source's rows into the preview
/// (<see cref="ImportPreviewViewModel"/>, second stage). The source is any vector layer of the map, so a file is
/// opened with the map's own "add data from file" (every format, its coordinate-system dialog, the geodatabase's
/// dataset list) and nothing is read here. Nothing is added to the layer in these stages. Third stage: the ticked
/// rows are added to the layer as new, unsaved features, like features added by hand, and saved the way every other
/// edit of the layer is saved (so a versioned layer submits them for review).
/// </summary>
public class LayerSettings_ImportViewModel : ViewModelBase
{
    private readonly VectorLayer _target;

    private readonly Func<IReadOnlyList<VectorLayer>> _getLayers;

    private readonly List<ImportField> _fields;

    private ImportSourceOption? _selectedSource;

    private ObservableCollection<ImportMappingRow> _rows = new();

    private bool _isAdding;

    // a row gives up its column while another row's choice is being applied
    private bool _isSettling;

    private ImportPreviewViewModel? _preview;

    private string? _errorMessage;

    private string? _statusMessage;

    private readonly Dispatcher? _dispatcher;

    private bool _sourceChangePending;

    // the features this tab added that are still unsaved
    private List<Feature<Point>> _added = new();

    /// <param name="target">The layer the features are added to; its data source is editable.</param>
    /// <param name="getLayers">The vector layers of the map, asked each time the list of sources is refreshed.</param>
    public LayerSettings_ImportViewModel(VectorLayer target, Func<IReadOnlyList<VectorLayer>> getLayers)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _getLayers = getLayers ?? throw new ArgumentNullException(nameof(getLayers));

        _fields = LayerImportFields.FromFields(target.GetFields() ?? new List<Field>());

        AddFileCommand = new RelayCommand(async _ => await AddAsync(RequestAddFileAsync), _ => !_isAdding && RequestAddFileAsync is not null);

        AddFolderCommand = new RelayCommand(async _ => await AddAsync(RequestAddFolderAsync), _ => !_isAdding && RequestAddFolderAsync is not null);

        MatchByNameCommand = new RelayCommand(_ => MatchByName(), _ => HasSource && HasFields && !IsBusy);

        CheckCommand = new RelayCommand(async _ => await CheckAsync(), _ => IsReady && !IsBusy);

        BackCommand = new RelayCommand(_ => Back(), _ => HasPreview && !IsBusy && !HasAdded);

        AddToLayerCommand = new RelayCommand(async _ => await AddToLayerAsync(), _ => !IsBusy && !HasAdded && _preview?.AcceptedCount > 0);

        SaveCommand = new RelayCommand(async _ => await SaveAsync(), _ => !IsBusy && HasAdded);

        UndoImportCommand = new RelayCommand(_ => UndoImport(), _ => !IsBusy && HasAdded);

        _dispatcher = Dispatcher.FromThread(Thread.CurrentThread);

        // weak: the source outlives the dialog
        if (target.DataSource is IEditableVectorDataSource editable)
            WeakEventManager<IEditableVectorDataSource, EventArgs>.AddHandler(editable, nameof(IEditableVectorDataSource.ChangesChanged), OnSourceChanged);

        IsLiveLayer = target.DataSource is IServerQueryableVectorDataSource { CanQueryServer: true };

        Busy.ActiveChanged += () =>
        {
            RaisePropertyChanged(nameof(IsBusy));
            RaiseStateChanged();
        };

        RefreshSources();
    }

    #region Callbacks (wired by the dialog's owner)

    /// <summary>The map's "add data from file": asks for a file and adds it to the map as a layer.</summary>
    public Func<Task>? RequestAddFileAsync { get; set; }

    /// <summary>The map's "add file geodatabase": asks for a folder and adds its chosen datasets as layers.</summary>
    public Func<Task>? RequestAddFolderAsync { get; set; }

    /// <summary>Zoom to the feature and highlight it on the map.</summary>
    public Func<Feature<Point>, Task>? RequestShowOnMap { get; set; }

    /// <summary>Zoom to several features together.</summary>
    public Func<IReadOnlyList<Feature<Point>>, Task>? RequestShowManyOnMap { get; set; }

    public Action? RequestClearHighlight { get; set; }

    /// <summary>Redraw the map after features were added or taken out again.</summary>
    public Action? RequestRefreshMap { get; set; }

    /// <summary>Save the layer's pending edits (through its attribute table when one is open).</summary>
    public Func<Task>? RequestSaveAsync { get; set; }

    #endregion

    public ObservableCollection<ImportSourceOption> Sources { get; } = new();

    public ImportSourceOption? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (ReferenceEquals(_selectedSource, value))
                return;

            _selectedSource = value;

            RaisePropertyChanged();

            // the preview was of the source before
            if (HasPreview)
                Back();

            MatchByName();
        }
    }

    /// <summary>One row per field of the layer an import can fill. Replaced, never changed, when the source changes.</summary>
    public ObservableCollection<ImportMappingRow> Rows
    {
        get => _rows;
        private set
        {
            _rows = value;

            RaisePropertyChanged();
        }
    }

    /// <summary>The layer has fields an import can fill.</summary>
    public bool HasFields => _fields.Count > 0;

    public bool HasSource => _selectedSource is not null;

    public bool ShowsMapping => HasSource && HasFields && _preview is null;

    /// <summary>"n of m fields have a source column".</summary>
    public string? MappedText => ShowsMapping
        ? string.Format(L("layerSettings_import_mappedCount"), FormatCount(Rows.Count(r => r.SourceName is not null)), FormatCount(Rows.Count))
        : null;

    /// <summary>What stops every row: required fields without a source column, a source of another kind of shape.</summary>
    public string? ProblemText
    {
        get
        {
            if (!HasFields)
                return L("layerSettings_import_noFields");

            if (!HasSource)
                return null;

            if (HasGeometryMismatch)
                return L("layerSettings_import_geometryMismatch");

            var missing = Rows.Count(r => r.IsMissing);

            return missing == 0 ? null : string.Format(L("layerSettings_import_requiredMissing"), FormatCount(missing));
        }
    }

    /// <summary>A source is chosen and nothing stops every row: the rows can be converted and checked.</summary>
    public bool IsReady => ShowsMapping && ProblemText is null;

    public RelayCommand AddFileCommand { get; }

    public RelayCommand AddFolderCommand { get; }

    public RelayCommand MatchByNameCommand { get; }

    /// <summary>Converts and checks the source's rows and opens the preview.</summary>
    public RelayCommand CheckCommand { get; }

    /// <summary>Leaves the preview for the mapping.</summary>
    public RelayCommand BackCommand { get; }

    /// <summary>Adds the ticked rows of the preview to the layer as new, unsaved features.</summary>
    public RelayCommand AddToLayerCommand { get; }

    /// <summary>Saves the layer's pending edits, the added features among them.</summary>
    public RelayCommand SaveCommand { get; }

    /// <summary>Takes the features this tab added out of the layer again.</summary>
    public RelayCommand UndoImportCommand { get; }

    /// <summary>The features this tab added are in the layer and not saved yet.</summary>
    public bool HasAdded => _added.Count > 0;

    /// <summary>"n features were added to the layer and are not saved yet."</summary>
    public string? AddedText => HasAdded ? string.Format(L("layerSettings_import_addedNote"), FormatCount(_added.Count)) : null;

    /// <summary>What Save does, and where else the added features are listed (the Pending Changes tab, by its title).</summary>
    public string AddedHint => string.Format(L("layerSettings_import_addedHint"), L("layerSettings_trackChanges_title"));

    /// <summary>The preview's list and counts; hidden while added features wait for a save.</summary>
    public bool IsPreviewShown => HasPreview && !HasAdded;

    /// <summary>What the last add, save or undo came to.</summary>
    public string? StatusMessage
    {
        get => _statusMessage;
        private set
        {
            _statusMessage = value;

            RaisePropertyChanged();
        }
    }

    /// <summary>The running check: its text with the count, a bar, Cancel.</summary>
    public LayerSettingsBusyState Busy { get; } = new();

    public bool IsBusy => Busy.IsActive;

    /// <summary>The layer holds only the features loaded so far, so duplicates are compared with those only.</summary>
    public bool IsLiveLayer { get; }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            _errorMessage = value;

            RaisePropertyChanged();
        }
    }

    /// <summary>The rows of the source as the layer would take them; null until they were checked, and after going back.</summary>
    public ImportPreviewViewModel? Preview
    {
        get => _preview;
        private set
        {
            _preview = value;

            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasPreview));
            RaisePropertyChanged(nameof(IsPreviewShown));
            RaisePropertyChanged(nameof(IsMappingShown));
            RaisePropertyChanged(nameof(ShowsMapping));
            RaiseStateChanged();
        }
    }

    public bool HasPreview => _preview is not null;

    public bool IsMappingShown => _preview is null && !HasAdded;

    /// <summary>True while a row of the preview is highlighted on the map.</summary>
    public bool HasHighlight => _preview?.HasHighlight == true;

    /// <summary>
    /// Reads the map's layers again: every vector layer but this one, files before server layers. The chosen source
    /// stays while its layer is on the map.
    /// </summary>
    public void RefreshSources()
    {
        var layers = _getLayers()
            .Where(l => !ReferenceEquals(l, _target) && l.DataSource is VectorDataSource)
            .OrderBy(l => l.DataSource.DataSourceKind.GetCategory() == DataSourceCategory.Service ? 1 : 0)
            .ToList();

        if (layers.SequenceEqual(Sources.Select(s => s.Layer)))
            return;

        var chosen = _selectedSource?.Layer;

        Sources.Clear();

        foreach (var layer in layers)
            Sources.Add(new ImportSourceOption(layer));

        SelectedSource = Sources.FirstOrDefault(s => ReferenceEquals(s.Layer, chosen));
    }

    /// <summary>Runs the map's own "add" command, then takes the layer it added as the source.</summary>
    public async Task AddAsync(Func<Task>? request)
    {
        if (request is null || _isAdding)
            return;

        var before = _getLayers().ToList();

        _isAdding = true;

        RaiseStateChanged();

        try
        {
            await request();
        }
        finally
        {
            _isAdding = false;

            RaiseStateChanged();
        }

        RefreshSources();

        var added = Sources.FirstOrDefault(s => !before.Contains(s.Layer));

        if (added is not null)
            SelectedSource = added;
    }

    /// <summary>Proposes a source column for every field again (the same name, then the alias), dropping the user's choices.</summary>
    public void MatchByName()
    {
        var rows = new ObservableCollection<ImportMappingRow>();

        if (_selectedSource is not null && HasFields)
        {
            var columns = _selectedSource.Layer.GetFields() ?? new List<Field>();

            var options = new List<ImportSourceColumn> { new(null, L("layerSettings_import_noSourceColumn")) };

            options.AddRange(columns
                .Where(c => !string.IsNullOrWhiteSpace(c.Name))
                .Select(c => new ImportSourceColumn(c.Name, string.IsNullOrWhiteSpace(c.Alias) || c.Alias == c.Name ? c.Name : $"{c.Name} ({c.Alias})")));

            foreach (var mapping in ImportFieldMatcher.Match(_fields, columns))
                rows.Add(new ImportMappingRow(mapping.Target, options, mapping.SourceName, OnRowChanged));
        }

        Rows = rows;

        RaiseStateChanged();
    }

    /// <summary>The run that converts the source's rows with the mapping as it stands; null while something stops every row.</summary>
    public LayerImportRun? CreateRun()
    {
        if (!IsReady)
            return null;

        var options = new FeatureImportOptions { GeometryCategory = ImportCategory };

        return new LayerImportRun(Rows.Select(r => r.ToMapping()).ToList(), options, _target.DataSource.Srid);
    }

    /// <summary>
    /// Reads the source's rows, converts them with the mapping and looks for duplicates among them and in this layer
    /// (off the UI thread), then opens the preview. A cancelled or failed check leaves the mapping as it was.
    /// </summary>
    public async Task CheckAsync()
    {
        if (IsBusy || _selectedSource is null || CreateRun() is not { } run)
            return;

        ErrorMessage = null;
        StatusMessage = null;

        Busy.Begin(L("layerSettings_import_checking"), canCancel: true);

        var token = Busy.Token;

        try
        {
            var source = _selectedSource.Layer;

            // a lazy source (shapefile, file geodatabase) reads its file on first use
            if (!source.DataSource.IsLoaded)
                await source.DataSource.LoadAsync(token);

            var rows = (await source.GetFeaturesAsync())?.Features.ToList() ?? new List<Feature<Point>>();

            var layerFeatures = _target.DataSource is IServerQueryableVectorDataSource { CanQueryServer: true } server
                ? server.GetLoadedFeatures()?.Features.ToList() ?? new List<Feature<Point>>()
                : (await _target.GetFeaturesAsync())?.Features.ToList() ?? new List<Feature<Point>>();

            var category = ImportCategory;

            var srid = _target.DataSource.Srid;

            var progress = new CountProgress(done => Busy.Report(done, rows.Count));

            var result = await Task.Run(async () =>
            {
                var converted = run.Run(rows, token, progress);

                await new ImportDuplicateCheck().FindAsync(converted.Candidates, category, NearInWgs84(layerFeatures, converted.Candidates, srid), token);

                return converted;
            }, token);

            token.ThrowIfCancellationRequested();

            Preview = new ImportPreviewViewModel(result, Rows.Where(r => r.SourceName is not null).Select(r => r.Field).ToList())
            {
                RequestShowOnMap = RequestShowOnMap,
                RequestShowManyOnMap = RequestShowManyOnMap,
                RequestClearHighlight = RequestClearHighlight,
            };

            Preview.AcceptedChanged += () => AddToLayerCommand.RaiseCanExecuteChanged();
        }
        catch (OperationCanceledException)
        {
            // the mapping stays as it was
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{L("layerSettings_import_failed")} {ex.Message}";
        }
        finally
        {
            Busy.End();
        }
    }

    /// <summary>Leaves the preview: back to the mapping, with nothing of the preview left on the map.</summary>
    public void Back()
    {
        _preview?.ClearHighlight();

        Preview = null;
    }

    #region Add, save, undo

    /// <summary>
    /// Adds the ticked rows to the layer as new features with temporary ids, exactly as a feature added by hand:
    /// unsaved, listed under Pending Changes, drawn on the map. They go in together (one change of the source); when
    /// the source refuses one, those before it are taken out again, so the layer never holds half a file.
    /// </summary>
    public Task AddToLayerAsync()
    {
        if (IsBusy || HasAdded || _preview is null || _target.DataSource is not IEditableVectorDataSource editable)
            return Task.CompletedTask;

        var rows = _preview.Result.Candidates.Where(c => c.IsAccepted).ToList();

        if (rows.Count == 0)
            return Task.CompletedTask;

        ErrorMessage = null;
        StatusMessage = null;

        _preview.ClearHighlight();

        var added = new List<Feature<Point>>(rows.Count);

        // a job only so that the source's change is not followed before the tab knows what it added
        Busy.Begin(L("layerSettings_import_adding"), canCancel: false);

        try
        {
            foreach (var candidate in rows)
            {
                var feature = candidate.ToFeature();

                feature.Id = editable.GetNewId();

                added.Add(feature);
            }

            editable.Add(added);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{L("layerSettings_import_addFailed")} {ex.Message}";

            editable.UndoChanges(added);

            added.Clear();
        }
        finally
        {
            Busy.End();

            SetAdded(added);

            RequestRefreshMap?.Invoke();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Saves the layer's pending edits the way the other tabs do (the attribute table when it is open, the question
    /// of a versioned layer). Every pending edit of the layer is saved, not only the added features.
    /// </summary>
    public async Task SaveAsync()
    {
        if (IsBusy || !HasAdded || _target.DataSource is not IEditableVectorDataSource editable)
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
                await editable.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{L("layerSettings_trackChanges_failed")} {LayerSettingsSaveTexts.FailureReason(ex)}";
        }
        finally
        {
            Busy.End();

            // a save that was refused or cancelled leaves the features where they were
            FollowSource();
        }
    }

    /// <summary>Takes the features this tab added out of the layer; the preview is there again, with its ticks.</summary>
    public void UndoImport()
    {
        if (IsBusy || !HasAdded || _target.DataSource is not IEditableVectorDataSource editable)
            return;

        ErrorMessage = null;
        StatusMessage = null;

        editable.UndoChanges(_added);

        SetAdded(new List<Feature<Point>>());

        RequestRefreshMap?.Invoke();
    }

    private void SetAdded(List<Feature<Point>> added)
    {
        _added = added;

        RaisePropertyChanged(nameof(HasAdded));
        RaisePropertyChanged(nameof(AddedText));
        RaisePropertyChanged(nameof(IsPreviewShown));
        RaisePropertyChanged(nameof(IsMappingShown));
        RaiseStateChanged();
    }

    // the source's edits changed, here or elsewhere (Pending Changes, the attribute table); on the tab's thread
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

    // Drops the added features that are no longer unsaved additions of the layer: saved (here, from Pending Changes
    // or from the attribute table) or undone elsewhere. When a save left none, the import is done and the preview,
    // which was of rows that are in the layer now, goes. Nothing is looked at while a job of this tab runs: it ends
    // by looking itself.
    private void FollowSource()
    {
        if (IsBusy || !HasAdded || _target.DataSource is not IEditableVectorDataSource editable)
            return;

        // Feature has no Equals of its own, so this is a set of object references
        var pending = new HashSet<Feature<Point>>(editable.GetCurrentChanges());

        var left = _added.Where(pending.Contains).ToList();

        if (left.Count == _added.Count)
            return;

        var saved = _added.Any(f => !pending.Contains(f) && f.Status != FeatureStatus.CanceledNew);

        SetAdded(left);

        if (left.Count == 0 && saved)
        {
            StatusMessage = L("layerSettings_common_saved");

            Preview = null;
        }
    }

    #endregion

    // straight to the busy state (which goes to its own thread); Progress<T> would need a synchronization context
    private sealed class CountProgress : IProgress<int>
    {
        private readonly Action<int> _report;

        public CountProgress(Action<int> report) => _report = report;

        public void Report(int value) => _report(value);
    }

    // The layer's features around the candidates, in geodetic WGS84 as the duplicate rules need them (they refuse Web
    // Mercator). Only those near the file's extent: the rules compare every feature they are given.
    private static List<Feature<Point>> NearInWgs84(List<Feature<Point>> layerFeatures, IReadOnlyList<ImportCandidate> candidates, int srid)
    {
        var boxes = candidates.Where(c => c.Shape is not null).Select(c => c.Shape!.GetBoundingBox()).ToList();

        if (boxes.Count == 0 || layerFeatures.Count == 0)
            return new List<Feature<Point>>();

        // a metre (or a degree) around the file: far more than the rules' same-place distance
        var extent = new BoundingBox(boxes.Min(b => b.XMin) - 1, boxes.Min(b => b.YMin) - 1, boxes.Max(b => b.XMax) + 1, boxes.Max(b => b.YMax) + 1);

        Func<Point, Point>? toWgs84 = srid switch
        {
            SridHelper.GeodeticWGS84 => null,
            SridHelper.WebMercator or SridHelper.EsriWebMercator => MapProjects.WebMercatorToGeodeticWgs84,
            _ => SridHelper.AsSrsBase(srid) is { } srs ? p => srs.ToWgs84Geodetic(p) : throw new NotSupportedException($"The coordinate system {srid} is not known."),
        };

        var result = new List<Feature<Point>>();

        foreach (var feature in layerFeatures)
        {
            if (feature?.TheGeometry is not { } geometry || geometry.IsEmpty() || !extent.Intersects(geometry.GetBoundingBox()))
                continue;

            result.Add(new Feature<Point>(toWgs84 is null ? geometry : geometry.Transform(toWgs84, SridHelper.GeodeticWGS84)) { Id = feature.Id });
        }

        return result;
    }

    // what the layer holds; when it does not say, what the source holds
    private GeometryCategory ImportCategory => TargetCategory != GeometryCategory.None ? TargetCategory : SourceCategory;

    private GeometryCategory TargetCategory => CategoryOf(_target);

    private GeometryCategory SourceCategory => _selectedSource is null ? GeometryCategory.None : CategoryOf(_selectedSource.Layer);

    private bool HasGeometryMismatch
        => TargetCategory != GeometryCategory.None && SourceCategory != GeometryCategory.None && TargetCategory != SourceCategory;

    // None when the layer does not say what it holds (an empty layer whose server sent no type)
    private static GeometryCategory CategoryOf(VectorLayer layer)
        => (layer.DataSource as VectorDataSource)?.GeometryType is { } type && Enum.IsDefined(typeof(GeometryType), type) ? type.GetCategory() : GeometryCategory.None;

    // a source column is used once: the row that takes a column another row has leaves that row with none
    private void OnRowChanged(ImportMappingRow row)
    {
        if (_isSettling)
            return;

        _isSettling = true;

        try
        {
            if (row.SourceName is not null)
            {
                foreach (var other in Rows.Where(r => !ReferenceEquals(r, row) && string.Equals(r.SourceName, row.SourceName, StringComparison.OrdinalIgnoreCase)))
                    other.SelectedSource = other.SourceOptions[0];
            }
        }
        finally
        {
            _isSettling = false;
        }

        RaiseStateChanged();
    }

    private void RaiseStateChanged()
    {
        RaisePropertyChanged(nameof(HasSource));
        RaisePropertyChanged(nameof(ShowsMapping));
        RaisePropertyChanged(nameof(MappedText));
        RaisePropertyChanged(nameof(ProblemText));
        RaisePropertyChanged(nameof(IsReady));

        AddFileCommand?.RaiseCanExecuteChanged();
        AddFolderCommand?.RaiseCanExecuteChanged();
        MatchByNameCommand?.RaiseCanExecuteChanged();
        CheckCommand?.RaiseCanExecuteChanged();
        BackCommand?.RaiseCanExecuteChanged();
        AddToLayerCommand?.RaiseCanExecuteChanged();
        SaveCommand?.RaiseCanExecuteChanged();
        UndoImportCommand?.RaiseCanExecuteChanged();
    }

    private static string FormatCount(int count) => LayerSettingsBusyState.FormatCount(count);

    private static string L(string key) => LocalizationManager.Instance[key];
}
