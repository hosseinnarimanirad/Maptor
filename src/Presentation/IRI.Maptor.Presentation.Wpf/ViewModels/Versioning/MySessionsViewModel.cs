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

public class MySessionsFunctions
{
    /// <summary>(from, UTC or null) → the editor's sessions, newest first.</summary>
    public Func<DateTime?, CancellationToken, Task<List<MySessionDto>>> LoadSessionsAsync { get; set; }

    public Func<long, CancellationToken, Task<List<MySessionProposalDto>>> LoadProposalsAsync { get; set; }

    public Action<string> ShowMessage { get; set; } = _ => { };
}

/// <summary>
/// The editor's history: the sessions they submitted in a period and, for the chosen one, what became
/// of each proposal (who decided and why, once that is final). "My pending" stays the working list;
/// this is the record. Manual refresh, as in the other versioning views.
/// </summary>
public class MySessionsViewModel : Notifier
{
    private readonly MySessionsFunctions _functions;

    // while the list is being refilled the selection moves by itself; the proposals load once, at the end
    private bool _isRefreshing;

    public MySessionsViewModel(MySessionsFunctions functions)
    {
        _functions = functions;

        RefreshCommand = new RelayCommand(_ => _ = RefreshAsync(), _ => !IsBusy);

        Sessions.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(IsEmpty));
    }

    public IReadOnlyList<VersioningPeriodOption> Periods => VersioningPeriodOption.All;

    private VersioningPeriodOption _selectedPeriod = VersioningPeriodOption.Default;
    public VersioningPeriodOption SelectedPeriod
    {
        get => _selectedPeriod;
        set
        {
            if (value is null || ReferenceEquals(_selectedPeriod, value))
                return;

            _selectedPeriod = value;
            RaisePropertyChanged();

            _ = RefreshAsync();
        }
    }

    public ObservableCollection<MySessionRowViewModel> Sessions { get; } = new();

    public ObservableCollection<MySessionProposalRowViewModel> Proposals { get; } = new();

    public bool IsEmpty => Sessions.Count == 0;

    private MySessionRowViewModel? _selectedSession;
    public MySessionRowViewModel? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (ReferenceEquals(_selectedSession, value))
                return;

            _selectedSession = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasSelection));

            if (!_isRefreshing)
                _ = LoadProposalsAsync();
        }
    }

    public bool HasSelection => SelectedSession is not null;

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

    public async Task RefreshAsync()
    {
        IsBusy = true;
        _isRefreshing = true;

        try
        {
            var selectedId = SelectedSession?.Item.SessionId;

            var items = await _functions.LoadSessionsAsync(SelectedPeriod.FromUtc, CancellationToken.None);

            Sessions.Clear();
            foreach (var item in items)
                Sessions.Add(new MySessionRowViewModel(item));

            SelectedSession = Sessions.FirstOrDefault(s => s.Item.SessionId == selectedId);

            LastRefreshedAt = DateTime.Now;
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);
        }
        finally
        {
            _isRefreshing = false;
            IsBusy = false;
        }

        await LoadProposalsAsync();
    }

    private async Task LoadProposalsAsync()
    {
        var session = SelectedSession;

        Proposals.Clear();

        if (session is null)
            return;

        IsBusy = true;

        try
        {
            var items = await _functions.LoadProposalsAsync(session.Item.SessionId, CancellationToken.None);

            // another session was chosen while this one was loading
            if (!ReferenceEquals(session, SelectedSession))
                return;

            Proposals.Clear();
            foreach (var item in items)
                Proposals.Add(new MySessionProposalRowViewModel(item));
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

public class MySessionRowViewModel
{
    public MySessionRowViewModel(MySessionDto item)
    {
        Item = item;
    }

    public MySessionDto Item { get; }

    public string SubmittedAtLabel => Item.SubmittedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm");
}

public class MySessionProposalRowViewModel
{
    public MySessionProposalRowViewModel(MySessionProposalDto item)
    {
        Item = item;
    }

    public MySessionProposalDto Item { get; }

    public string TargetLabel => Item.TargetFeatureId?.ToString() ?? "—";

    public string ChangeTypeLabel => VersioningLabels.ChangeType(Item.ChangeType);

    public string StatusLabel => VersioningLabels.EditorStatus(Item.Status, Item.CompetitorCount);

    public string FinalizedAtLabel => Item.FinalizedAt?.ToLocalTime().ToString("yyyy/MM/dd HH:mm") ?? "—";
}
