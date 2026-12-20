using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.Controls.Versioning;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Tests.Common;
using IRI.Maptor.Tests.Versioning.Scenarios;

namespace IRI.Maptor.Tests.Versioning;

/// <summary>The report page: grouping switch in the toolbar, totals in group cards with zeros marked, grouped columns, export last.</summary>
[Collection(WpfCollection.Name)]
public class VersioningReportViewTest
{
    private static VersioningReportRowDto Row(string name, int proposals, double? wait = null) => new()
    {
        Name = name, Sessions = 1, Proposals = proposals, Features = proposals, Updates = proposals, Committed = proposals, AverageWaitHours = wait,
    };

    private static VersioningReportFunctions Functions() => new()
    {
        LoadLayersAsync = _ => Task.FromResult(new List<VersionedLayerInfoDto>()),
        LoadReportAsync = (_, _) => Task.FromResult(new VersioningReportDto
        {
            Total = Row("", 5, 3.46666),
            ByEditor = new() { Row("editor a", 3), Row("editor b", 2) },
            ByLayer = new() { Row("lines", 5) },
        }),
        AskSavePathAsync = () => Task.FromResult<string?>(null),
    };

    [Fact]
    public async Task Totals_AreGrouped_ZerosMarked_HoursRounded()
    {
        var viewModel = new VersioningReportViewModel(Functions());

        await viewModel.InitializeAsync();

        Assert.Equal(15, viewModel.Totals.Count);
        Assert.Equal(5, viewModel.TotalGroups.Count);
        Assert.Equal(new[] { 3, 3, 3, 5, 1 }, viewModel.TotalGroups.Select(g => g.Figures.Count));

        var changeType = viewModel.TotalGroups[1].Figures;
        Assert.False(changeType[1].IsZero);   // updates 5
        Assert.True(changeType[0].IsZero);    // creates 0
        Assert.True(changeType[2].IsZero);    // deletes 0

        var wait = viewModel.TotalGroups[4].Figures.Single();
        Assert.Equal(3.5.ToString("0.#"), wait.Value);
        Assert.False(wait.IsZero);
    }

    [Fact]
    public void TheView_HasTheSwitchInTheToolbar_GroupedHeaders_AndExportLast()
    {
        VersioningUi.Run(async () =>
        {
            var viewModel = new VersioningReportViewModel(Functions());
            var window = await VersioningUi.ShowAsync(new VersioningReportView(), viewModel);
            await viewModel.InitializeAsync();
            await VersioningUi.SettleAsync();

            Assert.Empty(VersioningUi.Descendants<TabControl>(window));

            var segments = VersioningUi.Descendants<RadioButton>(window).Where(r => r.IsVisible).ToList();
            Assert.Equal(2, segments.Count);

            var grids = VersioningUi.Descendants<DataGrid>(window).ToList();
            Assert.Equal(1, grids.Count(g => g.IsVisible));

            var byEditor = grids.Single(g => g.IsVisible);
            Assert.Equal(16, byEditor.Columns.Count);

            // five groups: each starts with a column whose header carries the group's title
            var groupTitles = byEditor.Columns
                .Select(c => ((StackPanel)c.Header).Children.OfType<TextBlock>().First())
                .Where(t => t.Opacity > 0)
                .Select(t => t.Text)
                .ToList();
            Assert.Equal(viewModel.TotalGroups.Select(g => g.Title), groupTitles);

            segments[1].IsChecked = true;
            await VersioningUi.SettleAsync();

            Assert.True(viewModel.IsByLayerSelected);
            Assert.NotSame(byEditor, grids.Single(g => g.IsVisible));

            // export is the last thing in the toolbar row: nothing to its end
            var export = VersioningUi.Descendants<Button>(window).Single(b => b.Command == viewModel.ExportCommand);
            var refresh = VersioningUi.Descendants<Button>(window).Single(b => b.Command == viewModel.RefreshCommand);
            var exportRight = export.TranslatePoint(new Point(export.ActualWidth, 0), window).X;
            var refreshRight = refresh.TranslatePoint(new Point(refresh.ActualWidth, 0), window).X;
            Assert.True(exportRight > refreshRight + 300, $"export ends at {exportRight}, refresh at {refreshRight}");
        });
    }
}
