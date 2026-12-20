using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Core.Versioning;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

public class VersioningReportFunctions
{
    /// <summary>The server answers within what the signed-in user may see (own / reviewed editors / everyone).</summary>
    public Func<VersioningReportFilterDto, CancellationToken, Task<VersioningReportDto>> LoadReportAsync { get; set; }

    public Func<CancellationToken, Task<List<VersionedLayerInfoDto>>> LoadLayersAsync { get; set; }

    /// <summary>Asks where to save the .xlsx (null = cancelled). Optional: without it there is no export button.</summary>
    public Func<Task<string?>>? AskSavePathAsync { get; set; }

    public Action<string> ShowMessage { get; set; } = _ => { };
}

/// <summary>One entry of the layer or the editor filter; both ids null = no filter ("all").</summary>
public sealed class VersioningReportChoice
{
    public VersioningReportChoice(string label, Guid? layerKey = null, int? editorUserId = null)
    {
        Label = label;
        LayerKey = layerKey;
        EditorUserId = editorUserId;
    }

    public string Label { get; }

    public Guid? LayerKey { get; }

    public int? EditorUserId { get; }
}

/// <summary>One figure of the totals: a label and a number; a zero is drawn faint so the figures that count stand out.</summary>
public sealed class VersioningReportFigure
{
    public VersioningReportFigure(string label, string value, bool isZero = false)
    {
        Label = label;
        Value = value;
        IsZero = isZero;
    }

    public string Label { get; }

    public string Value { get; }

    public bool IsZero { get; }
}

/// <summary>The figures of one column group (volume, change type, what changed, outcome, time), shown as one card.</summary>
public sealed class VersioningReportFigureGroup
{
    public VersioningReportFigureGroup(string title, IReadOnlyList<VersioningReportFigure> figures)
    {
        Title = title;
        Figures = figures;
    }

    public string Title { get; }

    public IReadOnlyList<VersioningReportFigure> Figures { get; }
}

public sealed class VersioningReportColumn
{
    public VersioningReportColumn(string header, string path, Func<VersioningReportRowDto, object?> value, string? group = null)
    {
        Header = header;
        Path = path;
        Value = value;
        Group = group;
    }

    public string Header { get; }

    /// <summary>The property of <see cref="VersioningReportRowDto"/> a grid column binds.</summary>
    public string Path { get; }

    public Func<VersioningReportRowDto, object?> Value { get; }

    /// <summary>The title of the column's group; null for the name column.</summary>
    public string? Group { get; }

    /// <summary>The number as the report shows it: hours to one decimal, "—" when there is none.</summary>
    public string Format(VersioningReportRowDto row) => Value(row) switch
    {
        null => "—",
        double hours => hours.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture),
        var other => Convert.ToString(other, System.Globalization.CultureInfo.CurrentCulture) ?? "—",
    };

    public bool IsZero(VersioningReportRowDto row) => Value(row) is int count && count == 0;
}

/// <summary>
/// One job: the columns of the versioning report, in one order, for the two grids, the totals strip
/// and the Excel sheet.
/// </summary>
public static class VersioningReportColumns
{
    /// <param name="nameHeaderKey">The header of the first column: what a row is (an editor, a layer).</param>
    public static List<VersioningReportColumn> For(string nameHeaderKey)
    {
        static string Text(string key) => LocalizationManager.Instance[key];

        var volume = Text("versioning_report_groupVolume");
        var changeType = Text("versioning_report_groupChangeType");
        var whatChanged = Text("versioning_report_groupWhatChanged");
        var outcome = Text("versioning_report_groupOutcome");
        var time = Text("versioning_report_groupTime");

        return new List<VersioningReportColumn>
        {
            new(Text(nameHeaderKey), nameof(VersioningReportRowDto.Name), r => r.Name),
            new(Text("versioning_report_colSessions"), nameof(VersioningReportRowDto.Sessions), r => r.Sessions, volume),
            new(Text("versioning_review_colCount"), nameof(VersioningReportRowDto.Proposals), r => r.Proposals, volume),
            new(Text("versioning_report_colFeatures"), nameof(VersioningReportRowDto.Features), r => r.Features, volume),
            new(Text("versioning_changeType_create"), nameof(VersioningReportRowDto.Creates), r => r.Creates, changeType),
            new(Text("versioning_changeType_update"), nameof(VersioningReportRowDto.Updates), r => r.Updates, changeType),
            new(Text("versioning_changeType_delete"), nameof(VersioningReportRowDto.Deletes), r => r.Deletes, changeType),
            new(Text("versioning_report_colAttributeOnly"), nameof(VersioningReportRowDto.AttributeOnly), r => r.AttributeOnly, whatChanged),
            new(Text("versioning_report_colGeometryOnly"), nameof(VersioningReportRowDto.GeometryOnly), r => r.GeometryOnly, whatChanged),
            new(Text("versioning_report_colBoth"), nameof(VersioningReportRowDto.AttributeAndGeometry), r => r.AttributeAndGeometry, whatChanged),
            new(Text("versioning_sessions_colWaiting"), nameof(VersioningReportRowDto.Waiting), r => r.Waiting, outcome),
            new(Text("versioning_status_committed"), nameof(VersioningReportRowDto.Committed), r => r.Committed, outcome),
            new(Text("versioning_status_rejected"), nameof(VersioningReportRowDto.Rejected), r => r.Rejected, outcome),
            new(Text("versioning_status_withdrawn"), nameof(VersioningReportRowDto.Withdrawn), r => r.Withdrawn, outcome),
            new(Text("versioning_report_colReturned"), nameof(VersioningReportRowDto.Returned), r => r.Returned, outcome),
            // rounded: 3.4666… hours reads as 3.5
            new(Text("versioning_report_colAverageWait"), nameof(VersioningReportRowDto.AverageWaitHours),
                r => r.AverageWaitHours is { } hours ? Math.Round(hours, 1) : null, time),
        };
    }
}

/// <summary>
/// The versioning report: counts of proposals in total, by editor and by layer, for a period, a layer
/// and an editor. The server limits the rows to what the user may see; this view model only filters,
/// shows and exports them.
/// </summary>
public class VersioningReportViewModel : Notifier
{
    private const string EditorHeaderKey = "versioning_report_editor";
    private const string LayerHeaderKey = "versioning_review_colLayer";

    private readonly VersioningReportFunctions _functions;

    private VersioningReportDto _report = new();

    // the filter lists are refilled from an answer: that must not ask again
    private bool _isUpdatingChoices;

    public VersioningReportViewModel(VersioningReportFunctions functions)
    {
        _functions = functions;

        RefreshCommand = new RelayCommand(_ => _ = RefreshAsync(), _ => !IsBusy);
        ExportCommand = new RelayCommand(_ => _ = ExportAsync(), _ => !IsBusy && CanExport && !IsEmpty);

        Layers.Add(new VersioningReportChoice(LocalizationManager.Instance["versioning_report_allLayers"]));
        Editors.Add(new VersioningReportChoice(LocalizationManager.Instance["versioning_report_allEditors"]));

        _selectedLayer = Layers[0];
        _selectedEditor = Editors[0];
    }

    public IReadOnlyList<VersioningPeriodOption> Periods => VersioningPeriodOption.All;

    private VersioningPeriodOption _selectedPeriod = VersioningPeriodOption.Default;
    public VersioningPeriodOption SelectedPeriod
    {
        get => _selectedPeriod;
        set { if (value is not null && !ReferenceEquals(_selectedPeriod, value)) { _selectedPeriod = value; RaisePropertyChanged(); OnFilterChanged(); } }
    }

    public ObservableCollection<VersioningReportChoice> Layers { get; } = new();

    private VersioningReportChoice _selectedLayer;
    public VersioningReportChoice SelectedLayer
    {
        get => _selectedLayer;
        set { if (value is not null && !ReferenceEquals(_selectedLayer, value)) { _selectedLayer = value; RaisePropertyChanged(); OnFilterChanged(); } }
    }

    public ObservableCollection<VersioningReportChoice> Editors { get; } = new();

    private VersioningReportChoice _selectedEditor;
    public VersioningReportChoice SelectedEditor
    {
        get => _selectedEditor;
        set { if (value is not null && !ReferenceEquals(_selectedEditor, value)) { _selectedEditor = value; RaisePropertyChanged(); OnFilterChanged(); } }
    }

    public ObservableCollection<VersioningReportRowDto> ByEditor { get; } = new();

    public ObservableCollection<VersioningReportRowDto> ByLayer { get; } = new();

    public ObservableCollection<VersioningReportFigure> Totals { get; } = new();

    /// <summary>The same figures as <see cref="Totals"/>, one card per column group.</summary>
    public ObservableCollection<VersioningReportFigureGroup> TotalGroups { get; } = new();

    public bool IsEmpty => _report.Total.Proposals == 0;

    private int _selectedTabIndex;
    /// <summary>0 = by editor, 1 = by layer; the export writes the grouping that is shown.</summary>
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            _selectedTabIndex = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsByEditorSelected));
            RaisePropertyChanged(nameof(IsByLayerSelected));
        }
    }

    /// <summary>The grouping switch in the toolbar (two segments); the same as <see cref="SelectedTabIndex"/> 0.</summary>
    public bool IsByEditorSelected
    {
        get => SelectedTabIndex == 0;
        set { if (value) SelectedTabIndex = 0; }
    }

    /// <summary>The grouping switch in the toolbar; the same as <see cref="SelectedTabIndex"/> 1.</summary>
    public bool IsByLayerSelected
    {
        get => SelectedTabIndex == 1;
        set { if (value) SelectedTabIndex = 1; }
    }

    public bool CanExport => _functions.AskSavePathAsync is not null;

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; RaisePropertyChanged(); }
    }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand ExportCommand { get; }

    /// <summary>Fills the layer filter (the versioned layers), then loads the report.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            var layers = await _functions.LoadLayersAsync(CancellationToken.None);

            _isUpdatingChoices = true;

            foreach (var layer in layers.Where(l => l.IsVersioningEnabled).OrderBy(l => l.DisplayName, StringComparer.CurrentCulture))
                Layers.Add(new VersioningReportChoice(string.IsNullOrWhiteSpace(layer.DisplayName) ? layer.EntityName : layer.DisplayName, layerKey: layer.LayerKey));
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);
        }
        finally
        {
            _isUpdatingChoices = false;
        }

        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        IsBusy = true;

        try
        {
            _report = await _functions.LoadReportAsync(
                new VersioningReportFilterDto
                {
                    FromUtc = SelectedPeriod.FromUtc,
                    LayerKey = SelectedLayer.LayerKey,
                    EditorUserId = SelectedEditor.EditorUserId,
                },
                CancellationToken.None);

            Fill(ByEditor, _report.ByEditor);
            Fill(ByLayer, _report.ByLayer);

            Totals.Clear();
            TotalGroups.Clear();

            foreach (var group in VersioningReportColumns.For(EditorHeaderKey).Skip(1).GroupBy(c => c.Group))
            {
                var figures = group.Select(c => new VersioningReportFigure(c.Header, c.Format(_report.Total), c.IsZero(_report.Total))).ToList();

                foreach (var figure in figures)
                    Totals.Add(figure);

                TotalGroups.Add(new VersioningReportFigureGroup(group.Key ?? string.Empty, figures));
            }

            UpdateEditorChoices();

            RaisePropertyChanged(nameof(IsEmpty));
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnFilterChanged()
    {
        if (!_isUpdatingChoices)
            _ = RefreshAsync();
    }

    private static void Fill(ObservableCollection<VersioningReportRowDto> target, List<VersioningReportRowDto> rows)
    {
        target.Clear();
        foreach (var row in rows)
            target.Add(row);
    }

    // the editors of the answer, with the chosen one kept (by id) even when the period no longer has them
    private void UpdateEditorChoices()
    {
        _isUpdatingChoices = true;

        try
        {
            var selected = SelectedEditor;

            while (Editors.Count > 1)
                Editors.RemoveAt(Editors.Count - 1);

            foreach (var editor in _report.Editors)
                Editors.Add(new VersioningReportChoice(editor.DisplayName, editorUserId: editor.UserId));

            if (selected.EditorUserId is not null)
            {
                var same = Editors.FirstOrDefault(e => e.EditorUserId == selected.EditorUserId);

                if (same is null)
                    Editors.Add(same = selected);

                _selectedEditor = same;
                RaisePropertyChanged(nameof(SelectedEditor));
            }
        }
        finally
        {
            _isUpdatingChoices = false;
        }
    }

    private async Task ExportAsync()
    {
        if (_functions.AskSavePathAsync is null)
            return;

        try
        {
            var path = await _functions.AskSavePathAsync();

            if (string.IsNullOrWhiteSpace(path))
                return;

            var byLayer = SelectedTabIndex == 1;

            var columns = VersioningReportColumns.For(byLayer ? LayerHeaderKey : EditorHeaderKey);

            var total = _report.Total;
            total.Name = LocalizationManager.Instance["versioning_report_total"];

            var rows = (byLayer ? _report.ByLayer : _report.ByEditor)
                .Append(total)
                // keyed by the property: two headers may read the same in some language
                .Select(row => columns.ToDictionary(c => c.Path, c => c.Value(row) ?? string.Empty))
                .ToList();

            ExcelHelper.WriteDictionary(rows, path!, "Versioning", null, columns.Select(c => c.Header).ToList());
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);
        }
    }
}
