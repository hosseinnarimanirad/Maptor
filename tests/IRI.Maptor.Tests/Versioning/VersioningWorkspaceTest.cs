using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.Controls.Versioning;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Tests.Common;
using IRI.Maptor.Tests.Versioning.Scenarios;
using IRI.Maptor.Presentation.Wpf.Controls;

namespace IRI.Maptor.Tests.Versioning;

/// <summary>The one versioning window: every page's view loads, a page loads once, and the history of a feature opens its page.</summary>
[Collection(WpfCollection.Name)]
public class VersioningWorkspaceTest
{
    private sealed class Counter
    {
        public int Count;

        public Task Load()
        {
            Count++;
            return Task.CompletedTask;
        }
    }

    private static (VersioningWorkspaceViewModel Workspace, Dictionary<VersioningPageKind, Counter> Loads) Create()
    {
        var loads = new Dictionary<VersioningPageKind, Counter>();

        VersioningPageViewModel Page(VersioningPageKind kind, object content)
        {
            var counter = loads[kind] = new Counter();
            return new VersioningPageViewModel(kind, kind.ToString(), content, counter.Load);
        }

        var workspace = new VersioningWorkspaceViewModel(new[]
        {
            Page(VersioningPageKind.Inbox, new InboxViewModel(new InboxFunctions())),
            Page(VersioningPageKind.MyPending, new MyPendingViewModel(new MyPendingFunctions())),
            Page(VersioningPageKind.MySessions, new MySessionsViewModel(new MySessionsFunctions())),
            Page(VersioningPageKind.Review, new ReviewQueueViewModel(new ReviewFunctions())),
            Page(VersioningPageKind.Approval, new ApprovalQueueViewModel(new ApprovalFunctions())),
            Page(VersioningPageKind.History, new FeatureTimelineViewModel(new TimelineFunctions())),
            Page(VersioningPageKind.Reports, new VersioningReportViewModel(new VersioningReportFunctions())),
        });

        return (workspace, loads);
    }

    [Fact]
    public void EveryPageHasItsViewAndIcon_AndShowsOneAtATime()
    {
        VersioningUi.Run(async () =>
        {
            var (workspace, _) = Create();

            var window = await VersioningUi.ShowAsync(new VersioningWorkspaceView(), workspace);

            // one icon per page, none left at the placeholder
            var icons = VersioningUi.Descendants<MaptorIcon>(window)
                .Where(i => i.TemplatedParent is ContentPresenter { Content: VersioningPageViewModel })
                .ToList();
            Assert.Equal(7, icons.Count);
            Assert.Equal(new[]
            {
                MaptorIconKind.Notifications, MaptorIconKind.MyPendingProposals, MaptorIconKind.MySessions,
                MaptorIconKind.WorkspaceReview, MaptorIconKind.ApproveAndCommit, MaptorIconKind.History,
                MaptorIconKind.VersioningReports
            }, icons.Select(i => i.Kind));

            // a page's view is built the first time the page is shown
            Assert.False(VersioningUi.Descendants<ReviewQueueView>(window).Any());

            async Task ShowsItsView<TView>(VersioningPageKind kind) where TView : UserControl
            {
                workspace.Show(kind);
                await VersioningUi.SettleAsync();

                Assert.Single(workspace.Pages, p => p.IsSelected);
                Assert.Equal(kind, workspace.SelectedPage!.Kind);
                Assert.Contains(VersioningUi.Descendants<TView>(window), v => v.IsVisible);
            }

            await ShowsItsView<InboxView>(VersioningPageKind.Inbox);
            await ShowsItsView<MyPendingView>(VersioningPageKind.MyPending);
            await ShowsItsView<MySessionsView>(VersioningPageKind.MySessions);
            await ShowsItsView<ReviewQueueView>(VersioningPageKind.Review);
            await ShowsItsView<ApprovalQueueView>(VersioningPageKind.Approval);
            await ShowsItsView<FeatureTimelineView>(VersioningPageKind.History);
            await ShowsItsView<VersioningReportView>(VersioningPageKind.Reports);

            // the views shown before stay alive (hidden), so going back keeps their state
            Assert.Single(VersioningUi.Descendants<ReviewQueueView>(window));
            Assert.DoesNotContain(VersioningUi.Descendants<ReviewQueueView>(window), v => v.IsVisible);
        });
    }

    /// <summary>The withdraw buttons of "My sessions" were cut to a sliver until the window was resized.</summary>
    [Fact]
    public void TheRowButtonsOfAPage_AreNotCut()
    {
        VersioningUi.Run(async () =>
        {
            var functions = new MySessionsFunctions
            {
                LoadSessionsAsync = async (_, _) =>
                {
                    await Task.Delay(100);
                    return Enumerable.Range(1, 4)
                        .Select(i => new MySessionDto { SessionId = i, Title = $"session {i}", SubmittedAt = System.DateTime.UtcNow, ProposalCount = 1, WaitingCount = 1 })
                        .ToList();
                },
                LoadEditsAsync = (_, _) => Task.FromResult(new List<MySessionProposalDto>()),
                LoadLayersAsync = _ => Task.FromResult(new List<VersionedLayerInfoDto>()),
                WithdrawSessionAsync = _ => Task.CompletedTask,
            };

            var workspace = new VersioningWorkspaceViewModel(new[]
            {
                VersioningPageViewModel.Inbox("inbox", new InboxFunctions()),
                VersioningPageViewModel.MySessions("sessions", functions),
            });

            // as the applications open it: the page is chosen, then the window is shown
            var window = new VersioningWorkspaceWindow(workspace, "versioning")
            {
                Left = -20000,
                Top = -20000,
                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                ShowActivated = false,
            };

            try
            {
                window.ShowPage(VersioningPageKind.MySessions);

                await Task.Delay(500);
                await VersioningUi.SettleAsync();

                var grid = VersioningUi.Descendants<DataGrid>(window).First(g => g.IsVisible);
                var buttons = VersioningUi.Descendants<Button>(grid).Where(b => b.IsVisible).ToList();

                Assert.Equal(4, buttons.Count);
                Assert.All(buttons, b => Assert.True(b.DesiredSize.Width >= 24, $"button {b.DesiredSize.Width}"));
                Assert.True(grid.Columns.Last().ActualWidth >= buttons[0].DesiredSize.Width);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void APageLoadsTheFirstTimeItIsShown_Only()
    {
        var (workspace, loads) = Create();

        workspace.Show(VersioningPageKind.Inbox);
        workspace.Show(VersioningPageKind.Review);
        workspace.Show(VersioningPageKind.Inbox);

        Assert.Equal(1, loads[VersioningPageKind.Inbox].Count);
        Assert.Equal(1, loads[VersioningPageKind.Review].Count);
        Assert.Equal(0, loads[VersioningPageKind.Reports].Count);
    }

    [Fact]
    public void AMissingPageIsNotShown()
    {
        var workspace = new VersioningWorkspaceViewModel(new[]
        {
            new VersioningPageViewModel(VersioningPageKind.Inbox, "Inbox", new object(), () => Task.CompletedTask),
        });

        Assert.False(workspace.Show(VersioningPageKind.Approval));
        Assert.Null(workspace.SelectedPage);
    }

    [Fact]
    public async Task TheHistoryOfAFeature_OpensTheHistoryPage_WithoutItsOwnFirstLoad()
    {
        var (workspace, loads) = Create();

        await workspace.ShowFeatureHistoryAsync(System.Guid.NewGuid(), 42);

        Assert.Equal(VersioningPageKind.History, workspace.SelectedPage!.Kind);
        Assert.Equal(0, loads[VersioningPageKind.History].Count);
        Assert.Equal("42", ((FeatureTimelineViewModel)workspace.SelectedPage.Content).FeatureIdText);
    }
}
