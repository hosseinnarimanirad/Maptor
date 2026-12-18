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

/// <summary>One entry of a filter of the single proposals; no test = no filter ("all").</summary>
public sealed class ReviewQueueChoice
{
    public ReviewQueueChoice(string label, Func<ReviewQueueRowViewModel, bool>? matches = null)
    {
        Label = label;
        Matches = matches;
    }

    public string Label { get; }

    public Func<ReviewQueueRowViewModel, bool>? Matches { get; }
}

/// <summary>
/// Reviewer queue (doc 05 §4): competitions on top, singleton proposals in a bulk-accept
/// section below. Manual refresh only (D37). Opening a row navigates to the compare view
/// (master-detail inside one window via <see cref="CurrentCompare"/>). The single proposals can be
/// narrowed to a layer, an editor or one session, ticked all at once, and accepted or rejected together.
/// </summary>
public class ReviewQueueViewModel : Notifier
{
    private readonly ReviewFunctions _functions;

    public ReviewQueueViewModel(ReviewFunctions functions)
    {
        _functions = functions;

        RefreshCommand = new RelayCommand(_ => _ = RefreshAsync(), _ => !IsBusy);
        OpenCompareCommand = new RelayCommand(p => _ = OpenCompareAsync(p as ReviewQueueRowViewModel), _ => !IsBusy);
        BulkAcceptSelectedCommand = new RelayCommand(_ => _ = BulkAcceptSelectedAsync(), _ => !IsBusy && Singles.Any(s => s.IsSelected));
        GroupSelectedCommand = new RelayCommand(_ => _ = GroupSelectedAsync(), _ => !IsBusy && Singles.Count(s => s.IsSelected && s.Item.TargetFeatureId is null) >= 2);
        BulkRejectSelectedCommand = new RelayCommand(
            _ => _ = BulkRejectSelectedAsync(),
            _ => !IsBusy && CanRejectSelected && !string.IsNullOrWhiteSpace(RejectReason) && Singles.Any(s => s.IsSelected));

        ResetChoices(Layers, "versioning_report_allLayers");
        ResetChoices(Editors, "versioning_report_allEditors");
        ResetChoices(Sessions, "versioning_review_allSessions");

        _selectedLayer = Layers[0];
        _selectedEditor = Editors[0];
        _selectedSession = Sessions[0];

        Competitions.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(IsCompetitionsEmpty));
        Singles.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(IsSinglesEmpty));
    }

    public ObservableCollection<ReviewQueueRowViewModel> Competitions { get; } = new();

    /// <summary>The single proposals the filters let through; the bulk commands work on these.</summary>
    public ObservableCollection<ReviewQueueRowViewModel> Singles { get; } = new();

    private readonly List<ReviewQueueRowViewModel> _allSingles = new();

    // ---------------------------------------------------------------- filters

    public ObservableCollection<ReviewQueueChoice> Layers { get; } = new();

    public ObservableCollection<ReviewQueueChoice> Editors { get; } = new();

    public ObservableCollection<ReviewQueueChoice> Sessions { get; } = new();

    private ReviewQueueChoice _selectedLayer;
    public ReviewQueueChoice SelectedLayer
    {
        get => _selectedLayer;
        set => SetFilter(ref _selectedLayer, value, nameof(SelectedLayer));
    }

    private ReviewQueueChoice _selectedEditor;
    public ReviewQueueChoice SelectedEditor
    {
        get => _selectedEditor;
        set => SetFilter(ref _selectedEditor, value, nameof(SelectedEditor));
    }

    private ReviewQueueChoice _selectedSession;
    public ReviewQueueChoice SelectedSession
    {
        get => _selectedSession;
        set => SetFilter(ref _selectedSession, value, nameof(SelectedSession));
    }

    // the lists are refilled on every refresh; that must not filter half-way
    private bool _isUpdatingChoices;

    private void SetFilter(ref ReviewQueueChoice field, ReviewQueueChoice value, string propertyName)
    {
        if (value is null || ReferenceEquals(field, value))
            return;

        field = value;
        RaisePropertyChanged(propertyName);

        if (!_isUpdatingChoices)
            ApplyFilters();
    }

    private static void ResetChoices(ObservableCollection<ReviewQueueChoice> choices, string allKey)
    {
        choices.Clear();
        choices.Add(new ReviewQueueChoice(LocalizationManager.Instance[allKey]));
    }

    /// <summary>The choices the loaded proposals offer; a choice that is still there stays chosen.</summary>
    private void FillChoices()
    {
        _isUpdatingChoices = true;

        try
        {
            SelectedLayer = Fill(Layers, "versioning_report_allLayers", _selectedLayer, _allSingles
                .GroupBy(s => s.Item.LayerKey)
                .Select(g => new ReviewQueueChoice(g.First().Item.EntityName, row => row.Item.LayerKey == g.Key)));

            SelectedEditor = Fill(Editors, "versioning_report_allEditors", _selectedEditor, _allSingles
                .GroupBy(s => s.AuthorsLabel)
                .Select(g => new ReviewQueueChoice(g.Key, row => row.AuthorsLabel == g.Key)));

            SelectedSession = Fill(Sessions, "versioning_review_allSessions", _selectedSession, _allSingles
                .Where(s => s.Item.SingleSessionId is not null)
                .GroupBy(s => s.Item.SingleSessionId!.Value)
                .OrderByDescending(g => g.Key)
                .Select(g => new ReviewQueueChoice(g.First().SessionLabel, row => row.Item.SingleSessionId == g.Key)));
        }
        finally
        {
            _isUpdatingChoices = false;
        }
    }

    private static ReviewQueueChoice Fill(
        ObservableCollection<ReviewQueueChoice> choices, string allKey, ReviewQueueChoice selected, IEnumerable<ReviewQueueChoice> found)
    {
        ResetChoices(choices, allKey);

        foreach (var choice in found.OrderBy(c => c.Label, StringComparer.CurrentCulture))
            choices.Add(choice);

        return (selected.Matches is null ? null : choices.FirstOrDefault(c => c.Matches is not null && c.Label == selected.Label)) ?? choices[0];
    }

    private void ApplyFilters()
    {
        var tests = new[] { SelectedLayer.Matches, SelectedEditor.Matches, SelectedSession.Matches };

        Singles.Clear();

        foreach (var row in _allSingles)
        {
            if (tests.All(test => test is null || test(row)))
                Singles.Add(row);
            else
                row.IsSelected = false;   // what is not shown is never part of a bulk action
        }

        RaiseSelectionChanged();
    }

    // -------------------------------------------------------------- selection

    /// <summary>The tick above the list: sets every shown row.</summary>
    public bool IsAllSelected
    {
        get => Singles.Count > 0 && Singles.All(s => s.IsSelected);
        set
        {
            foreach (var row in Singles)
                row.IsSelected = value;

            RaiseSelectionChanged();
        }
    }

    public string SelectionLabel => string.Format(
        LocalizationManager.Instance["versioning_review_selectedCount"], Singles.Count(s => s.IsSelected), Singles.Count);

    private void RaiseSelectionChanged()
    {
        RaisePropertyChanged(nameof(IsAllSelected));
        RaisePropertyChanged(nameof(SelectionLabel));
    }

    /// <summary>False when the application gave no way to reject in bulk: the reason box and the button are hidden.</summary>
    public bool CanRejectSelected => _functions.BulkRejectAsync is not null;

    private string? _rejectReason;
    /// <summary>One reason for every proposal rejected by "reject selected".</summary>
    public string? RejectReason
    {
        get => _rejectReason;
        set { _rejectReason = value; RaisePropertyChanged(); }
    }

    /// <summary>Drive the per-section empty-state captions; an empty grid alone reads as broken.</summary>
    public bool IsCompetitionsEmpty => Competitions.Count == 0;

    public bool IsSinglesEmpty => Singles.Count == 0;

    private CompetitionCompareViewModel? _currentCompare;
    /// <summary>Non-null while the compare detail is shown instead of the queue.</summary>
    public CompetitionCompareViewModel? CurrentCompare
    {
        get => _currentCompare;
        private set { _currentCompare = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(IsQueueVisible)); }
    }

    public bool IsQueueVisible => CurrentCompare is null;

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; RaisePropertyChanged(); }
    }

    private DateTime? _lastRefreshedAt;
    public DateTime? LastRefreshedAt
    {
        get => _lastRefreshedAt;
        private set { _lastRefreshedAt = value; RaisePropertyChanged(); }
    }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand OpenCompareCommand { get; }

    public RelayCommand BulkAcceptSelectedCommand { get; }

    public RelayCommand GroupSelectedCommand { get; }

    public RelayCommand BulkRejectSelectedCommand { get; }

    public async Task RefreshAsync()
    {
        IsBusy = true;

        try
        {
            var items = await _functions.LoadQueueAsync(CancellationToken.None);

            Competitions.Clear();
            _allSingles.Clear();

            foreach (var item in items)
            {
                var row = new ReviewQueueRowViewModel(item);

                if (item.ProposalCount > 1)
                {
                    Competitions.Add(row);
                    continue;
                }

                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(ReviewQueueRowViewModel.IsSelected))
                        RaiseSelectionChanged();
                };

                _allSingles.Add(row);
            }

            FillChoices();
            ApplyFilters();

            LastRefreshedAt = DateTime.Now;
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

    private async Task OpenCompareAsync(ReviewQueueRowViewModel? row)
    {
        if (row is null)
            return;

        IsBusy = true;

        try
        {
            var compare = new CompetitionCompareViewModel(_functions)
            {
                RequestShowGeometryComparison = _functions.ShowGeometryComparison,
            };

            await compare.LoadAsync(row.Item.CompetitionId);

            compare.CloseRequested += async (_, decisionMade) =>
            {
                CurrentCompare = null;

                if (decisionMade)
                    await RefreshAsync();
            };

            CurrentCompare = compare;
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

    private async Task BulkAcceptSelectedAsync()
    {
        var selected = Singles.Where(s => s.IsSelected).ToList();

        if (selected.Count == 0)
            return;

        IsBusy = true;

        try
        {
            var request = new BulkAcceptRequestDto
            {
                Items = selected.Select(s => new BulkAcceptItemDto
                {
                    CompetitionId = s.Item.CompetitionId,
                    CompetitionRowVersion = s.Item.CompetitionRowVersion,
                }).ToList(),
            };

            var results = await _functions.BulkAcceptAsync(request);

            var failed = results.Where(r => !r.Succeeded).ToList();

            if (failed.Count > 0)
                _functions.ShowMessage(string.Join(Environment.NewLine, failed.Select(f => f.Error)));

            await RefreshAsync();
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

    private async Task BulkRejectSelectedAsync()
    {
        var selected = Singles.Where(s => s.IsSelected).ToList();

        if (selected.Count == 0 || _functions.BulkRejectAsync is null || string.IsNullOrWhiteSpace(RejectReason))
            return;

        IsBusy = true;

        try
        {
            var results = await _functions.BulkRejectAsync(new BulkRejectRequestDto
            {
                Reason = RejectReason!.Trim(),
                Items = selected.Select(s => new BulkAcceptItemDto
                {
                    CompetitionId = s.Item.CompetitionId,
                    CompetitionRowVersion = s.Item.CompetitionRowVersion,
                }).ToList(),
            });

            var failed = results.Where(r => !r.Succeeded).ToList();

            if (failed.Count > 0)
                _functions.ShowMessage(string.Join(Environment.NewLine, failed.Select(f => f.Error)));
            else
                RejectReason = null;

            await RefreshAsync();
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

    private async Task GroupSelectedAsync()
    {
        var creates = Singles
            .Where(s => s.IsSelected && s.Item.TargetFeatureId is null && s.Item.SingleProposalId is not null)
            .Select(s => s.Item.SingleProposalId!.Value)
            .ToList();

        if (creates.Count < 2)
            return;

        IsBusy = true;

        try
        {
            await _functions.GroupProposalsAsync(new GroupProposalsRequestDto { ProposalIds = creates });
            await RefreshAsync();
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
}

public class ReviewQueueRowViewModel : Notifier
{
    public ReviewQueueRowViewModel(ReviewQueueItemDto item)
    {
        Item = item;
    }

    public ReviewQueueItemDto Item { get; }

    public string TargetLabel => Item.TargetFeatureId?.ToString() ?? "—";

    public string AuthorsLabel => string.Join("، ", Item.AuthorDisplayNames);

    /// <summary>The session of a single proposal: its title when it has one, and its number.</summary>
    public string SessionLabel => Item.SingleSessionId is null
        ? "—"
        : string.IsNullOrWhiteSpace(Item.SingleSessionTitle) ? $"#{Item.SingleSessionId}" : $"{Item.SingleSessionTitle} · #{Item.SingleSessionId}";

    public string AgeLabel
    {
        get
        {
            var age = DateTime.UtcNow - Item.OldestSubmittedAt;

            // localized units: a bare "3d" reads as a stray Latin token in a Persian column
            if (age.TotalDays >= 1)
                return string.Format(LocalizationManager.Instance["versioning_review_ageDays"], (int)age.TotalDays);

            if (age.TotalHours >= 1)
                return string.Format(LocalizationManager.Instance["versioning_review_ageHours"], (int)age.TotalHours);

            return string.Format(LocalizationManager.Instance["versioning_review_ageMinutes"], Math.Max(1, (int)age.TotalMinutes));
        }
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; RaisePropertyChanged(); }
    }
}
