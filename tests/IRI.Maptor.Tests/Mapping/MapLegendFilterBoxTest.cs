using System;
using System.Windows.Controls;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The legend's layer-name box: typing waits for the binding's delay, clearing does not.</summary>
[Collection(WpfCollection.Name)]
public class MapLegendFilterBoxTest
{
    [Fact]
    public void ClearingTheBoxClearsTheFilterAtOnce()
    {
        Run((box, legend) =>
        {
            legend.LayerNameFilterText = "match";
            LegendViewHost.Pump();

            Assert.Equal("match", box.Text);

            box.Clear();

            Assert.Equal(string.Empty, legend.LayerNameFilterText);
        });
    }

    [Fact]
    public void TypingStillWaits()
    {
        Run((box, legend) =>
        {
            box.Text = "match";

            Assert.Equal(string.Empty, legend.LayerNameFilterText);
        });
    }

    private static void Run(Action<TextBox, LegendViewModel> check)
    {
        var legend = new LegendViewModel();

        LegendViewHost.Run(
            () => new MapLegendView { LegendViewModel = legend },
            view => check(Assert.IsType<TextBox>(view.FindName("layerNameFilterBox")), legend));
    }
}
