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

/// <summary>
/// One job: what an editor can do with one of their own proposals, from whichever list shows it: open
/// it next to the live feature (the review's compare page, read-only, with that one proposal), show it
/// on the map, open the history of its feature, and take it back while the reviewer has not decided it.
/// Each is offered only when the application wired it.
/// </summary>
public class MyEditActions : Notifier
{
    private readonly MySessionsFunctions _functions;

    public MyEditActions(MySessionsFunctions functions)
    {
        _functions = functions;

        OpenCompareCommand = new RelayCommand(
            p => _ = OpenCompareAsync(p as MySessionProposalRowViewModel),
            p => !IsBusy && CanCompare && p is MySessionProposalRowViewModel);

        // a committed delete has neither a proposed shape nor a live feature left to show
        ShowOnMapCommand = new RelayCommand(
            p => _ = ShowOnMapAsync(p as MySessionProposalRowViewModel),
            p => !IsBusy && CanShowOnMap && p is MySessionProposalRowViewModel row
                && !(row.Item.ChangeType == ProposalChangeType.Delete && row.Item.Status == EditorFacingStatus.Committed));

        // a new feature has an id, and so a history, only once it is committed
        ShowHistoryCommand = new RelayCommand(
            p => ShowHistory(p as MySessionProposalRowViewModel),
            p => CanShowHistory && p is MySessionProposalRowViewModel row && row.Item.TargetFeatureId is not null);

        // "under review" is decided already (either way), so only what still waits for the reviewer
        WithdrawCommand = new RelayCommand(
            p => _ = WithdrawAsync(p as MySessionProposalRowViewModel),
            p => !IsBusy && CanWithdraw && p is MySessionProposalRowViewModel row
                && row.Item.Status is EditorFacingStatus.PendingReview or EditorFacingStatus.InCompetition);
    }

    public bool CanCompare => _functions.LoadEditCompareAsync is not null;

    public bool CanShowOnMap => CanCompare && _functions.ShowGeometryComparison is not null;

    public bool CanShowHistory => _functions.OpenFeatureHistory is not null;

    public bool CanWithdraw => _functions.WithdrawProposalAsync is not null;

    /// <summary>A proposal was withdrawn: the lists that show it are out of date.</summary>
    public event EventHandler? Changed;

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; RaisePropertyChanged(); }
    }

    private CompetitionCompareViewModel? _currentCompare;
    /// <summary>Non-null while the compare page is shown instead of the lists.</summary>
    public CompetitionCompareViewModel? CurrentCompare
    {
        get => _currentCompare;
        private set { _currentCompare = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(IsListVisible)); }
    }

    public bool IsListVisible => CurrentCompare is null;

    public RelayCommand OpenCompareCommand { get; }

    public RelayCommand ShowOnMapCommand { get; }

    public RelayCommand ShowHistoryCommand { get; }

    public RelayCommand WithdrawCommand { get; }

    private async Task OpenCompareAsync(MySessionProposalRowViewModel? row)
    {
        if (await LoadCompareAsync(row) is not { } compare)
            return;

        compare.CloseRequested += (_, _) => CurrentCompare = null;

        CurrentCompare = compare;
    }

    private async Task ShowOnMapAsync(MySessionProposalRowViewModel? row)
    {
        if (await LoadCompareAsync(row) is not { } compare)
            return;

        // the compare page's own "show on map": live as the old shape, the proposal as the new one
        compare.ShowOnMapCommand.Execute(compare.Proposals.FirstOrDefault());
    }

    private void ShowHistory(MySessionProposalRowViewModel? row)
    {
        if (row?.Item.TargetFeatureId is { } featureId)
            _functions.OpenFeatureHistory?.Invoke(row.Item.LayerKey, featureId);
    }

    private async Task WithdrawAsync(MySessionProposalRowViewModel? row)
    {
        if (row is null || _functions.WithdrawProposalAsync is null)
            return;

        if (_functions.ConfirmAsync is not null
            && !await _functions.ConfirmAsync(LocalizationManager.Instance["versioning_sessions_withdrawConfirm"]))
            return;

        IsBusy = true;

        try
        {
            await _functions.WithdrawProposalAsync(row.Item.ProposalId);
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }

        // also after a refusal: the row was out of date
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task<CompetitionCompareViewModel?> LoadCompareAsync(MySessionProposalRowViewModel? row)
    {
        if (row is null || _functions.LoadEditCompareAsync is null)
            return null;

        IsBusy = true;

        try
        {
            var proposalId = row.Item.ProposalId;

            var compare = new CompetitionCompareViewModel(
                new ReviewFunctions
                {
                    LoadCompareAsync = (_, cancellationToken) => _functions.LoadEditCompareAsync(proposalId, cancellationToken),
                    ShowMessage = _functions.ShowMessage,
                },
                isReadOnly: true)
            {
                RequestShowGeometryComparison = _functions.ShowGeometryComparison,
            };

            await compare.LoadAsync(proposalId);

            return compare;
        }
        catch (Exception ex)
        {
            _functions.ShowMessage(ex.Message);

            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
