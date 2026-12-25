using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

namespace IRI.Maptor.Tests.Versioning;

/// <summary>
/// "My edits": the button's count of the edits that still wait, the button opening the waiting edits, and the page icons
/// shared by the ribbon and the side list.
/// </summary>
public class MyEditsWaitingTest
{
    private static List<MyProposalDto> Mine(params EditorFacingStatus[] statuses)
        => statuses.Select((s, i) => new MyProposalDto { ProposalId = i + 1, Status = s }).ToList();

    [Theory]
    [InlineData(EditorFacingStatus.PendingReview, true)]
    [InlineData(EditorFacingStatus.InCompetition, true)]
    [InlineData(EditorFacingStatus.UnderReview, true)]
    [InlineData(EditorFacingStatus.Committed, false)]
    [InlineData(EditorFacingStatus.Rejected, false)]
    [InlineData(EditorFacingStatus.Withdrawn, false)]
    public void IsWaiting_IsTrueUntilTheEditIsDecided(EditorFacingStatus status, bool waiting)
        => Assert.Equal(waiting, status.IsWaiting());

    [Fact]
    public async Task TheCount_IsTheWaitingEdits_AndTheHeaderShowsItOnlyWhenNotZero()
    {
        var mine = Mine(EditorFacingStatus.PendingReview, EditorFacingStatus.Committed, EditorFacingStatus.UnderReview, EditorFacingStatus.Rejected);
        var count = new MyEditsWaitingCount("My edits", _ => Task.FromResult(mine));

        Assert.Equal("My edits", count.Header);

        await count.RefreshAsync();

        Assert.Equal(2, count.Count);
        Assert.StartsWith("My edits (", count.Header);

        count.Clear();
        Assert.Equal("My edits", count.Header);
    }

    [Fact]
    public async Task AFailedCount_KeepsTheLastOne()
    {
        var fail = false;
        var count = new MyEditsWaitingCount("My edits", _ => fail
            ? throw new InvalidOperationException("offline")
            : Task.FromResult(Mine(EditorFacingStatus.PendingReview)));

        await count.RefreshAsync();
        fail = true;
        await count.RefreshAsync();

        Assert.Equal(1, count.Count);
    }

    [Fact]
    public async Task ShowWaitingEdits_LoadsTheAllEditsView_FilteredToWaiting_Once()
    {
        var filters = new List<MyEditsFilterDto>();
        var changed = 0;
        var functions = new MySessionsFunctions
        {
            LoadSessionsAsync = (_, _) => Task.FromResult(new List<MySessionDto>()),
            LoadProposalsAsync = (_, _) => Task.FromResult(new List<MySessionProposalDto>()),
            LoadEditsAsync = (filter, _) =>
            {
                filters.Add(filter);
                return Task.FromResult(new List<MySessionProposalDto>());
            },
            LoadLayersAsync = _ => Task.FromResult(new List<VersionedLayerInfoDto>()),
            ShowMessage = _ => { },
            Changed = () => changed++,
        };

        var viewModel = new MySessionsViewModel(functions);

        await viewModel.ShowWaitingEditsAsync();
        await Task.Delay(100);

        Assert.Equal(1, viewModel.SelectedTabIndex);
        Assert.Equal(MyEditOutcome.Waiting, viewModel.Edits.SelectedOutcome.Outcome);
        Assert.Single(filters);
        Assert.Equal(MyEditOutcome.Waiting, filters[0].Outcome);
        Assert.True(changed >= 1);
    }

    [Fact]
    public void EveryPage_HasItsIcon_AndTheRibbonUsesTheSameOne()
    {
        foreach (var kind in Enum.GetValues<VersioningPageKind>())
            Assert.NotEqual(IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind.None, VersioningPageIcons.For(kind));

        Assert.Equal(IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind.MySessions, VersioningPageIcons.For(VersioningPageKind.MySessions));
        Assert.Equal(IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind.WorkspaceReview, VersioningPageIcons.For(VersioningPageKind.Review));
    }
}
