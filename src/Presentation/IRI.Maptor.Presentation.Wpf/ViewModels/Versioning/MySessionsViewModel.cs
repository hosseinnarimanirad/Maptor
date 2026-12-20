using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Versioning;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

public class MySessionsFunctions
{
    /// <summary>(from, UTC or null) → the editor's sessions, newest first.</summary>
    public Func<DateTime?, CancellationToken, Task<List<MySessionDto>>> LoadSessionsAsync { get; set; }

    public Func<long, CancellationToken, Task<List<MySessionProposalDto>>> LoadProposalsAsync { get; set; }

    /// <summary>The editor's proposals across all sessions; null = the application has no "all edits" list.</summary>
    public Func<MyEditsFilterDto, CancellationToken, Task<List<MySessionProposalDto>>>? LoadEditsAsync { get; set; }

    /// <summary>The layers of the "all edits" layer filter; null = no layer filter.</summary>
    public Func<CancellationToken, Task<List<VersionedLayerInfoDto>>>? LoadLayersAsync { get; set; }

    /// <summary>(proposal id) → that proposal of the editor next to the live feature; null = no compare, no "show on map".</summary>
    public Func<long, CancellationToken, Task<CompetitionCompareDto>>? LoadEditCompareAsync { get; set; }

    /// <summary>Wire to the map's two-way comparison (live as "old", the proposal as "new").</summary>
    public Action<Geometry<Point>?, Geometry<Point>?>? ShowGeometryComparison { get; set; }

    /// <summary>(layer key, feature id) → opens the feature's history; null = no history button.</summary>
    public Action<Guid, long>? OpenFeatureHistory { get; set; }

    /// <summary>(proposal id) → the editor takes back one proposal that still waits for the reviewer; null = no withdraw button.</summary>
    public Func<long, Task>? WithdrawProposalAsync { get; set; }

    /// <summary>(session id) → the editor takes back every waiting proposal of a session; null = no button on the sessions.</summary>
    public Func<long, Task>? WithdrawSessionAsync { get; set; }

    /// <summary>Asks the user a yes/no question before a withdraw; null = it is done without asking.</summary>
    public Func<string, Task<bool>>? ConfirmAsync { get; set; }

    public Action<string> ShowMessage { get; set; } = _ => { };

    /// <summary>Called after every refresh (a withdraw refreshes too), e.g. to count the waiting edits again.</summary>
    public Action? Changed { get; set; }
}

/// <summary>
/// The editor's history: the sessions they submitted in a period and, for the chosen one, what became
/// of each proposal (who decided and why, once that is final). "My pending" stays the working list;
/// this is the record, by session or as one filtered list of all edits. Manual refresh, as in the other
/// versioning views.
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

        Sessions.CollectionChanged += (_, _) =>
        {
            RaisePropertyChanged(nameof(IsEmpty));
            RaisePropertyChanged(nameof(ShowSessionsEmpty));
        };

        Edits = new MyEditsViewModel(functions);
        Edits.FilterChanged += (_, _) => _ = RefreshAsync();

        Actions = new MyEditActions(functions);
        Actions.Changed += (_, _) => _ = RefreshAsync();

        WithdrawSessionCommand = new RelayCommand(
            p => _ = WithdrawSessionAsync(p as MySessionRowViewModel),
            p => !IsBusy && CanWithdrawSession && p is MySessionRowViewModel row && row.Item.WaitingCount > 0);
    }

    /// <summary>The second tab: every edit of the period in one list, with filters.</summary>
    public MyEditsViewModel Edits { get; }

    /// <summary>What a row of either list offers: compare, show on map, feature history.</summary>
    public MyEditActions Actions { get; }

    private int _selectedTabIndex;
    /// <summary>0 = by session, 1 = all edits. The period is shared, so the tab shown is loaded again.</summary>
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (_selectedTabIndex == value)
                return;

            _selectedTabIndex = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsSessionsTabSelected));
            RaisePropertyChanged(nameof(IsEditsTabSelected));

            _ = RefreshAsync();
        }
    }

    /// <summary>The view switch in the toolbar (two segments); the same as <see cref="SelectedTabIndex"/> 0.</summary>
    public bool IsSessionsTabSelected
    {
        get => SelectedTabIndex == 0;
        set
        {
            if (value)
                SelectedTabIndex = 0;
        }
    }

    /// <summary>The view switch in the toolbar (two segments); the same as <see cref="SelectedTabIndex"/> 1.</summary>
    public bool IsEditsTabSelected
    {
        get => SelectedTabIndex == 1;
        set
        {
            if (value)
                SelectedTabIndex = 1;
        }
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

    private bool _sessionsLoadFailed;

    /// <summary>The "no sessions" text only after a load that worked: after a failure the message said why.</summary>
    public bool ShowSessionsEmpty => IsEmpty && !_sessionsLoadFailed;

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

    public bool CanWithdrawSession => _functions.WithdrawSessionAsync is not null;

    /// <summary>Takes back every waiting change of a session. The server refuses when one of them is already decided.</summary>
    public RelayCommand WithdrawSessionCommand { get; }

    private async Task WithdrawSessionAsync(MySessionRowViewModel? row)
    {
        if (row is null || _functions.WithdrawSessionAsync is null)
            return;

        var question = string.Format(LocalizationManager.Instance["versioning_sessions_withdrawSessionConfirm"], row.Item.WaitingCount);

        if (_functions.ConfirmAsync is not null && !await _functions.ConfirmAsync(question))
            return;

        IsBusy = true;

        try
        {
            await _functions.WithdrawSessionAsync(row.Item.SessionId);
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
    }

    /// <summary>The "All edits" view with only the edits that still wait (the application's My edits button).</summary>
    public async Task ShowWaitingEditsAsync()
    {
        if (!Edits.IsAvailable)
        {
            await RefreshAsync();
            return;
        }

        Edits.SelectWaitingQuietly();

        if (SelectedTabIndex == 1)
            await RefreshAsync();
        else
            SelectedTabIndex = 1;   // loads
    }

    public async Task RefreshAsync()
    {
        try
        {
            await RefreshCoreAsync();
        }
        finally
        {
            _functions.Changed?.Invoke();
        }
    }

    private async Task RefreshCoreAsync()
    {
        if (SelectedTabIndex == 1)
        {
            IsBusy = true;

            try
            {
                await Edits.LoadAsync(SelectedPeriod.FromUtc);

                LastRefreshedAt = DateTime.Now;
            }
            finally
            {
                IsBusy = false;
            }

            return;
        }

        IsBusy = true;
        _isRefreshing = true;
        _sessionsLoadFailed = false;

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
            Sessions.Clear();
            _sessionsLoadFailed = true;
            _functions.ShowMessage(ex.Message);
        }
        finally
        {
            _isRefreshing = false;
            IsBusy = false;
            RaisePropertyChanged(nameof(ShowSessionsEmpty));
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

    public string SubmittedAtLabel => Item.SubmittedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm");

    public string TargetLabel => Item.TargetFeatureId?.ToString() ?? "—";

    public string ChangeTypeLabel => VersioningLabels.ChangeType(Item.ChangeType);

    public string StatusLabel => VersioningLabels.EditorStatus(Item.Status, Item.CompetitorCount);

    public string FinalizedAtLabel => Item.FinalizedAt?.ToLocalTime().ToString("yyyy/MM/dd HH:mm") ?? "—";
}
