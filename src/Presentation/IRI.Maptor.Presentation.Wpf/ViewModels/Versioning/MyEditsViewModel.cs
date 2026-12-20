using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Core.Versioning;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>One entry of the status or the change-type filter; both values null = no filter ("all").</summary>
public sealed class MyEditsChoice
{
    public MyEditsChoice(string label, MyEditOutcome? outcome = null, ProposalChangeType? changeType = null)
    {
        Label = label;
        Outcome = outcome;
        ChangeType = changeType;
    }

    public string Label { get; }

    public MyEditOutcome? Outcome { get; }

    public ProposalChangeType? ChangeType { get; }
}

/// <summary>
/// One job: the editor's own proposals of a period as one list, narrowed by layer, status, change type
/// and feature id, so an edit is found without remembering its session. The period belongs to the
/// window that hosts the list; the server does the filtering.
/// </summary>
public class MyEditsViewModel : Notifier
{
    private readonly MySessionsFunctions _functions;

    private bool _layersLoaded;

    // the layer list is filled once; choosing its first entry then must not ask for a reload
    private bool _isUpdatingChoices;

    public MyEditsViewModel(MySessionsFunctions functions)
    {
        _functions = functions;

        static string Text(string key) => LocalizationManager.Instance[key];

        Layers.Add(new VersioningReportChoice(Text("versioning_report_allLayers")));
        _selectedLayer = Layers[0];

        Outcomes = new[]
        {
            new MyEditsChoice(Text("versioning_sessions_allStatuses")),
            new MyEditsChoice(Text("versioning_sessions_colWaiting"), outcome: MyEditOutcome.Waiting),
            new MyEditsChoice(Text("versioning_status_committed"), outcome: MyEditOutcome.Committed),
            new MyEditsChoice(Text("versioning_status_rejected"), outcome: MyEditOutcome.Rejected),
            new MyEditsChoice(Text("versioning_status_withdrawn"), outcome: MyEditOutcome.Withdrawn),
        };
        _selectedOutcome = Outcomes[0];

        ChangeTypes = new[]
        {
            new MyEditsChoice(Text("versioning_sessions_allTypes")),
            new MyEditsChoice(VersioningLabels.ChangeType(ProposalChangeType.Create), changeType: ProposalChangeType.Create),
            new MyEditsChoice(VersioningLabels.ChangeType(ProposalChangeType.Update), changeType: ProposalChangeType.Update),
            new MyEditsChoice(VersioningLabels.ChangeType(ProposalChangeType.Delete), changeType: ProposalChangeType.Delete),
        };
        _selectedChangeType = ChangeTypes[0];

        Edits.CollectionChanged += (_, _) =>
        {
            RaisePropertyChanged(nameof(IsEmpty));
            RaisePropertyChanged(nameof(ShowEmpty));
        };
    }

    /// <summary>False when the application gave no way to load the list: the tab is hidden.</summary>
    public bool IsAvailable => _functions.LoadEditsAsync is not null;

    /// <summary>A filter was chosen; the host loads the list again (it owns the period and the busy state).</summary>
    public event EventHandler? FilterChanged;

    public ObservableCollection<VersioningReportChoice> Layers { get; } = new();

    private VersioningReportChoice _selectedLayer;
    public VersioningReportChoice SelectedLayer
    {
        get => _selectedLayer;
        set => SetFilter(ref _selectedLayer, value, nameof(SelectedLayer));
    }

    public IReadOnlyList<MyEditsChoice> Outcomes { get; }

    private MyEditsChoice _selectedOutcome;
    public MyEditsChoice SelectedOutcome
    {
        get => _selectedOutcome;
        set => SetFilter(ref _selectedOutcome, value, nameof(SelectedOutcome));
    }

    public IReadOnlyList<MyEditsChoice> ChangeTypes { get; }

    private MyEditsChoice _selectedChangeType;
    public MyEditsChoice SelectedChangeType
    {
        get => _selectedChangeType;
        set => SetFilter(ref _selectedChangeType, value, nameof(SelectedChangeType));
    }

    private string? _featureIdText;
    /// <summary>Typed, so it is applied by Refresh (or Enter), not on every key.</summary>
    public string? FeatureIdText
    {
        get => _featureIdText;
        set { _featureIdText = value; RaisePropertyChanged(); }
    }

    public ObservableCollection<MySessionProposalRowViewModel> Edits { get; } = new();

    public bool IsEmpty => Edits.Count == 0;

    private bool _loadFailed;

    /// <summary>"No edits match these filters" only after a load that worked: after a failure the message said why.</summary>
    public bool ShowEmpty => IsEmpty && !_loadFailed;

    private void SetLoadFailed(bool value)
    {
        _loadFailed = value;
        RaisePropertyChanged(nameof(ShowEmpty));
    }

    /// <summary>Selects the "waiting" status filter without loading; the caller loads.</summary>
    internal void SelectWaitingQuietly()
    {
        var waiting = Outcomes.FirstOrDefault(o => o.Outcome == MyEditOutcome.Waiting);

        if (waiting is null || ReferenceEquals(_selectedOutcome, waiting))
            return;

        _selectedOutcome = waiting;
        RaisePropertyChanged(nameof(SelectedOutcome));
    }

    private void SetFilter<T>(ref T field, T value, string propertyName) where T : class
    {
        if (value is null || ReferenceEquals(field, value))
            return;

        field = value;
        RaisePropertyChanged(propertyName);

        if (!_isUpdatingChoices)
            FilterChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Loads the list for the period that starts at <paramref name="fromUtc"/> (null = all time).</summary>
    public async Task LoadAsync(DateTime? fromUtc)
    {
        if (_functions.LoadEditsAsync is null)
            return;

        SetLoadFailed(false);

        try
        {
            await LoadLayersOnceAsync();

            long? featureId = null;

            if (!string.IsNullOrWhiteSpace(FeatureIdText))
            {
                // something that is not an id matches no feature
                if (!Versioning.FeatureIdText.TryParse(FeatureIdText, out var typed))
                {
                    Edits.Clear();
                    return;
                }

                featureId = typed;
            }

            var items = await _functions.LoadEditsAsync(new MyEditsFilterDto
            {
                FromUtc = fromUtc,
                LayerKey = SelectedLayer.LayerKey,
                Outcome = SelectedOutcome.Outcome,
                ChangeType = SelectedChangeType.ChangeType,
                FeatureId = featureId,
            }, CancellationToken.None);

            Edits.Clear();
            foreach (var item in items)
                Edits.Add(new MySessionProposalRowViewModel(item));
        }
        catch (Exception ex)
        {
            Edits.Clear();
            SetLoadFailed(true);
            _functions.ShowMessage(ex.Message);
        }
    }

    private async Task LoadLayersOnceAsync()
    {
        if (_layersLoaded || _functions.LoadLayersAsync is null)
            return;

        var layers = await _functions.LoadLayersAsync(CancellationToken.None);

        _layersLoaded = true;
        _isUpdatingChoices = true;

        try
        {
            foreach (var layer in layers.Where(l => l.IsVersioningEnabled).OrderBy(l => l.DisplayName, StringComparer.CurrentCulture))
                Layers.Add(new VersioningReportChoice(string.IsNullOrWhiteSpace(layer.DisplayName) ? layer.EntityName : layer.DisplayName, layerKey: layer.LayerKey));
        }
        finally
        {
            _isUpdatingChoices = false;
        }
    }
}
