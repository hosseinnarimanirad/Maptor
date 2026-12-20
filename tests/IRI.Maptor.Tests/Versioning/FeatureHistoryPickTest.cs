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

/// <summary>Feature history without knowing the id: a pasted or Persian id is read, and "Pick on map" loads the clicked feature.</summary>
[Collection(WpfCollection.Name)]
public class FeatureHistoryPickTest
{
    [Theory]
    [InlineData("241158", 241158)]
    [InlineData(" ۲۴۱۱۵۸ ", 241158)]
    [InlineData("٢٤١١٥٨", 241158)]
    [InlineData("241,158", 241158)]
    [InlineData("۲۴۱٬۱۵۸", 241158)]
    [InlineData("Id\t241158\r\n", 241158)]
    [InlineData("PipeLine — 241158", 241158)]
    public void APastedOrPersianId_IsRead(string text, long expected)
    {
        Assert.True(FeatureIdText.TryParse(text, out var id));
        Assert.Equal(expected, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("12 34")]
    [InlineData("layer_1246 — 55")]
    [InlineData("12.5")]
    public void ATextThatIsNotOneId_IsNotAnId(string? text)
    {
        Assert.False(FeatureIdText.TryParse(text, out _));
    }

    private static readonly Guid Key = Guid.NewGuid();

    private static TimelineFunctions Functions(List<(Guid, long)> loaded, List<string> messages, Func<Task<(Guid, long)?>>? pick) => new()
    {
        LoadLayersAsync = _ => Task.FromResult(new List<VersionedLayerInfoDto> { new() { LayerKey = Key, EntityName = "lines" } }),
        LoadTimelineAsync = (key, id, _) =>
        {
            loaded.Add((key, id));
            return Task.FromResult(new FeatureTimelineDto { LayerKey = key, FeatureId = id, EntityName = "lines" });
        },
        ShowMessage = messages.Add,
        PickFeatureAsync = pick,
    };

    [Fact]
    public async Task PickOnMap_LoadsTheClickedFeature()
    {
        var loaded = new List<(Guid, long)>();
        var viewModel = new FeatureTimelineViewModel(Functions(loaded, new List<string>(), () => Task.FromResult<(Guid, long)?>((Key, 77))));
        await viewModel.InitializeAsync();

        Assert.True(viewModel.CanPick);
        viewModel.PickCommand.Execute(null);
        await Task.Delay(100);

        Assert.Equal(new[] { (Key, 77L) }, loaded);
        Assert.Equal("77", viewModel.FeatureIdText);
    }

    [Fact]
    public async Task PickOnMap_WhereNothingIs_SaysSo()
    {
        var loaded = new List<(Guid, long)>();
        var messages = new List<string>();
        var viewModel = new FeatureTimelineViewModel(Functions(loaded, messages, () => Task.FromResult<(Guid, long)?>(null)));
        await viewModel.InitializeAsync();

        viewModel.PickCommand.Execute(null);
        await Task.Delay(100);

        Assert.Empty(loaded);
        Assert.Single(messages);
    }

    [Fact]
    public async Task ATypedPersianId_Loads()
    {
        var loaded = new List<(Guid, long)>();
        var viewModel = new FeatureTimelineViewModel(Functions(loaded, new List<string>(), null));
        await viewModel.InitializeAsync();

        viewModel.SelectedLayer = viewModel.Layers[0];
        viewModel.FeatureIdText = "۴۲";
        await viewModel.LoadAsync();

        Assert.Equal(new[] { (Key, 42L) }, loaded);
    }

    [Fact]
    public void ThePickButton_ShowsOnlyWhenTheHostOffersIt()
    {
        VersioningUi.Run(async () =>
        {
            foreach (var offered in new[] { true, false })
            {
                var viewModel = new FeatureTimelineViewModel(Functions(new(), new(), offered ? () => Task.FromResult<(Guid, long)?>(null) : null));
                var window = await VersioningUi.ShowAsync(new FeatureTimelineView(), viewModel);
                await viewModel.InitializeAsync();
                await VersioningUi.SettleAsync();

                var pick = VersioningUi.Descendants<Button>(window).Single(b => b.Command == viewModel.PickCommand);
                Assert.Equal(offered, pick.IsVisible);

                window.Close();
            }
        });
    }
}
