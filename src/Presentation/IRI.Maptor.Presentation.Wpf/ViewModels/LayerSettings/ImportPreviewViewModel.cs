using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

/// <summary>Whether a row of the file can be added to the layer.</summary>
public enum ImportRowState
{
    /// <summary>Fits, and no check has anything to say.</summary>
    Ready,

    /// <summary>Fits, with a warning (a repaired shape, a duplicate).</summary>
    Warning,

    /// <summary>Cannot be added: it does not fit the layer's fields, or its shape is invalid.</summary>
    Blocked,
}

/// <summary>One row of the preview list: a candidate, what was found in it, and the user's tick to add it.</summary>
public class ImportCandidateRow : Notifier
{
    private readonly Action _acceptedChanged;

    private Feature<Point>? _mapFeature;

    public ImportCandidateRow(ImportCandidate candidate, Action acceptedChanged)
    {
        Candidate = candidate;
        _acceptedChanged = acceptedChanged;

        State = candidate.IsBlocked ? ImportRowState.Blocked : candidate.HasWarnings ? ImportRowState.Warning : ImportRowState.Ready;
        Notes = ImportTexts.CandidateText(candidate);
    }

    public ImportCandidate Candidate { get; }

    public int RowNumber => Candidate.RowNumber;

    public ImportRowState State { get; }

    /// <summary>What was found in the row, one finding per line.</summary>
    public string Notes { get; }

    public bool CanAccept => State != ImportRowState.Blocked;

    /// <summary>The user's tick: add this row to the layer. A blocked row stays unticked.</summary>
    public bool IsAccepted
    {
        get => Candidate.IsAccepted;
        set
        {
            if (!CanAccept || Candidate.IsAccepted == value)
                return;

            Candidate.IsAccepted = value;

            RaisePropertyChanged();

            _acceptedChanged();
        }
    }

    /// <summary>The value the layer's field would get; null for a row that does not fit.</summary>
    public object? this[string field] => Candidate.Result.Values.TryGetValue(field, out var value) ? value : null;

    /// <summary>What to show on the map for the row: its shape as the layer would get it, else the file's own shape.</summary>
    public Feature<Point>? MapFeature
    {
        get
        {
            if (_mapFeature is not null)
                return _mapFeature;

            if (Candidate.Shape is { } shape)
                _mapFeature = new Feature<Point>(shape);
            else if (Candidate.Source?.TheGeometry is { } source && !source.IsEmpty())
                _mapFeature = Candidate.Source;

            return _mapFeature;
        }
    }
}

/// <summary>
/// Layer Settings › Import, second stage: the rows of the source as the layer would take them. Counts of rows that
/// are ready, have a warning or cannot be added (each count an on/off filter of the list), the user's ticks, and the
/// selected rows shown on the map. It adds nothing to the layer.
/// </summary>
public class ImportPreviewViewModel : Notifier
{
    private readonly List<ImportCandidateRow> _all;

    private IReadOnlyList<ImportCandidateRow> _selectedRows = Array.Empty<ImportCandidateRow>();

    private bool _showReady = true, _showWarnings = true, _showBlocked = true;

    private bool _hasHighlight;

    /// <param name="result">The converted and checked rows.</param>
    /// <param name="fields">The layer's fields shown as columns of the list.</param>
    public ImportPreviewViewModel(LayerImportResult result, IReadOnlyList<ImportField> fields)
    {
        Result = result ?? throw new ArgumentNullException(nameof(result));
        Fields = fields ?? throw new ArgumentNullException(nameof(fields));

        _all = result.Candidates.Select(c => new ImportCandidateRow(c, OnAcceptedChanged)).ToList();

        Rows = new ObservableCollection<ImportCandidateRow>(_all);
    }

    #region Callbacks (wired by the tab)

    /// <summary>Zoom to the feature and highlight it on the map.</summary>
    public Func<Feature<Point>, Task>? RequestShowOnMap { get; set; }

    /// <summary>Zoom to several features together; without it several selected rows show nothing.</summary>
    public Func<IReadOnlyList<Feature<Point>>, Task>? RequestShowManyOnMap { get; set; }

    public Action? RequestClearHighlight { get; set; }

    #endregion

    public LayerImportResult Result { get; }

    public IReadOnlyList<ImportField> Fields { get; }

    /// <summary>The rows of the states shown. Replaced, not changed, when a filter changes.</summary>
    public ObservableCollection<ImportCandidateRow> Rows { get; private set; }

    public int RowCount => _all.Count;

    public int ReadyCount => _all.Count(r => r.State == ImportRowState.Ready);

    public int WarningCount => _all.Count(r => r.State == ImportRowState.Warning);

    public int BlockedCount => _all.Count(r => r.State == ImportRowState.Blocked);

    public int AcceptedCount => Result.AcceptedCount;

    /// <summary>"n of m rows will be added".</summary>
    public string AcceptedText => string.Format(LocalizationManager.Instance["layerSettings_import_acceptedCount"],
        LayerSettingsBusyState.FormatCount(AcceptedCount), LayerSettingsBusyState.FormatCount(RowCount));

    /// <summary>The source has no rows at all.</summary>
    public bool IsEmpty => _all.Count == 0;

    /// <summary>Rows, but none of the states switched on.</summary>
    public bool IsFilterEmpty => _all.Count > 0 && Rows.Count == 0;

    public bool ShowReady
    {
        get => _showReady;
        set { if (_showReady != value) { _showReady = value; RaisePropertyChanged(); ShowRows(); } }
    }

    public bool ShowWarnings
    {
        get => _showWarnings;
        set { if (_showWarnings != value) { _showWarnings = value; RaisePropertyChanged(); ShowRows(); } }
    }

    public bool ShowBlocked
    {
        get => _showBlocked;
        set { if (_showBlocked != value) { _showBlocked = value; RaisePropertyChanged(); ShowRows(); } }
    }

    /// <summary>True while a row of this list is highlighted on the map.</summary>
    public bool HasHighlight => _hasHighlight;

    /// <summary>The rows selected in the list (set by the view); they are shown on the map.</summary>
    public IReadOnlyList<ImportCandidateRow> SelectedRows
    {
        get => _selectedRows;
        set
        {
            var rows = value ?? Array.Empty<ImportCandidateRow>();

            var before = _selectedRows;

            _selectedRows = rows;

            RaisePropertyChanged();

            if (before.Count == rows.Count && before.SequenceEqual(rows))
                return;

            var features = rows.Select(r => r.MapFeature).Where(f => f is not null).Select(f => f!).ToList();

            if (features.Count == 1)
            {
                _hasHighlight = true;

                _ = RequestShowOnMap?.Invoke(features[0]);
            }
            else if (features.Count > 1 && RequestShowManyOnMap is not null)
            {
                _hasHighlight = true;

                _ = RequestShowManyOnMap.Invoke(features);
            }
            else
            {
                ClearHighlight();
            }
        }
    }

    /// <summary>Takes this list's highlight off the map (the tab calls it when the preview is left).</summary>
    public void ClearHighlight()
    {
        if (!_hasHighlight)
            return;

        _hasHighlight = false;

        RequestClearHighlight?.Invoke();
    }

    private void ShowRows()
    {
        var wanted = _all.Where(r => r.State switch
        {
            ImportRowState.Ready => _showReady,
            ImportRowState.Warning => _showWarnings,
            _ => _showBlocked,
        }).ToList();

        var listed = new HashSet<ImportCandidateRow>(wanted);

        Rows = new ObservableCollection<ImportCandidateRow>(wanted);

        RaisePropertyChanged(nameof(Rows));
        RaisePropertyChanged(nameof(IsFilterEmpty));

        // a row that left the list is not selected any more
        if (_selectedRows.Any(r => !listed.Contains(r)))
            SelectedRows = _selectedRows.Where(listed.Contains).ToList();
    }

    private void OnAcceptedChanged()
    {
        RaisePropertyChanged(nameof(AcceptedCount));
        RaisePropertyChanged(nameof(AcceptedText));

        AcceptedChanged?.Invoke();
    }

    /// <summary>A tick was set or cleared.</summary>
    public event Action? AcceptedChanged;
}
