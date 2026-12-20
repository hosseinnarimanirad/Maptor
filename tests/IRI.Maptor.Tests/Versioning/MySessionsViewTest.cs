using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.Controls.Versioning;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Tests.Common;
using IRI.Maptor.Tests.Versioning.Scenarios;

namespace IRI.Maptor.Tests.Versioning;

/// <summary>"My sessions": the view switch sits in the toolbar row, and a failed load does not also say "nothing found".</summary>
[Collection(WpfCollection.Name)]
public class MySessionsViewTest
{
    private static MySessionsFunctions Functions(List<string> messages, bool fail = false) => new()
    {
        LoadSessionsAsync = (_, _) => fail
            ? throw new InvalidOperationException("server said no")
            : Task.FromResult(new List<MySessionDto> { new() { SessionId = 1, Title = "s", SubmittedAt = DateTime.UtcNow, ProposalCount = 1 } }),
        LoadProposalsAsync = (_, _) => Task.FromResult(new List<MySessionProposalDto>()),
        LoadEditsAsync = (_, _) => fail
            ? throw new InvalidOperationException("server said no")
            : Task.FromResult(new List<MySessionProposalDto>()),
        LoadLayersAsync = _ => Task.FromResult(new List<VersionedLayerInfoDto>()),
        ShowMessage = messages.Add,
    };

    [Fact]
    public void TheViewSwitch_IsInTheToolbar_AndThereIsNoTabStrip()
    {
        VersioningUi.Run(async () =>
        {
            var viewModel = new MySessionsViewModel(Functions(new List<string>()));
            var window = await VersioningUi.ShowAsync(new MySessionsView(), viewModel);
            await viewModel.RefreshAsync();
            await VersioningUi.SettleAsync();

            var segments = VersioningUi.Descendants<RadioButton>(window).Where(r => r.IsVisible).ToList();
            Assert.Equal(2, segments.Count);
            Assert.Empty(VersioningUi.Descendants<TabPanel>(window));

            // the toolbar's refresh button is in the same row as the switch
            var refresh = VersioningUi.Descendants<Button>(window).First(b => b.Command == viewModel.RefreshCommand);
            Assert.Same(ToolbarOf(segments[0]), ToolbarOf(refresh));

            segments[1].IsChecked = true;
            await VersioningUi.SettleAsync(() => viewModel.IsBusy);

            Assert.Equal(1, viewModel.SelectedTabIndex);
            Assert.True(viewModel.IsEditsTabSelected);
            Assert.False(viewModel.IsSessionsTabSelected);
        });
    }

    // the toolbar's row: the first horizontal StackPanel inside the toolbar border
    private static DependencyObject? ToolbarOf(DependencyObject element)
    {
        DependencyObject? current = element;

        while (current is not null && !(current is Border border && border.Style == border.TryFindResource("IRI.Maptor.Styles.Border.Toolbar")))
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);

        return current;
    }

    [Fact]
    public async Task AFailedLoad_ShowsTheMessage_ButNotTheEmptyText()
    {
        var messages = new List<string>();
        var viewModel = new MySessionsViewModel(Functions(messages, fail: true));

        await viewModel.RefreshAsync();

        Assert.True(viewModel.IsEmpty);
        Assert.False(viewModel.ShowSessionsEmpty);

        viewModel.SelectedTabIndex = 1;
        await Task.Delay(50);
        await viewModel.RefreshAsync();

        Assert.True(viewModel.Edits.IsEmpty);
        Assert.False(viewModel.Edits.ShowEmpty);
        Assert.Contains("server said no", messages);
    }

    [Fact]
    public async Task ALoadThatWorks_ShowsTheEmptyText()
    {
        var viewModel = new MySessionsViewModel(Functions(new List<string>()));

        viewModel.SelectedTabIndex = 1;
        await Task.Delay(50);
        await viewModel.RefreshAsync();

        Assert.True(viewModel.Edits.ShowEmpty);
    }
}
