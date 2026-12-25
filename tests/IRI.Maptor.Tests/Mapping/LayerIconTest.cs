using System.Windows;
using System.Windows.Controls;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Models.Legend;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

[Collection(WpfCollection.Name)]
public class LayerIconTest
{
    [Fact]
    public void BuiltInCommandsUseActionSpecificGlyphs()
    {
        Assert.Equal(MaptorIconKind.ZoomToExtent, LegendCommand.CreateZoomToExtentCommand(null!, null!).IconKind);
        Assert.Equal(MaptorIconKind.ZoomToExtent, FeatureTableCommands.CreateZoomToExtentCommand(null!).IconKind);
        Assert.Equal(MaptorIconKind.BufferZone, FeatureTableCommands.CreateBufferCommand(null!).IconKind);
        Assert.Equal(MaptorIconKind.ExportToExcel, FeatureTableCommands.CreateExportToExcelCommand(null!).IconKind);
    }

    [Fact]
    public void CustomGeometryRemainsAvailable()
    {
        const string data = "M0,0 L1,0 1,1 Z";
        var legend = LegendCommand.Create(null!, () => { }, data, "custom");
        var table = FeatureTableCommands.Create(() => { }, data, "custom");
        Assert.Equal((MaptorIconKind.None, data), (legend.IconKind, legend.PathMarkup));
        Assert.Equal((MaptorIconKind.None, data), (table.IconKind, table.PathMarkup));
    }

    [Fact]
    public void LabelToggleUsesBothSolidStates()
    {
        LegendViewHost.Run(() => new MapLegendItemView(), host =>
        {
            var template = (DataTemplate)host.Resources[new DataTemplateKey(typeof(LegendToggleCommand))];
            var button = (System.Windows.Controls.Primitives.ToggleButton)template.LoadContent();
            var state = new LegendToggleCommand
            {
                IconKind = MaptorIconKind.LayerLabels,
                NotSelectedIconKind = MaptorIconKind.LayerLabelsOff,
            };
            button.DataContext = state;
            Window.GetWindow(host).Content = button;
            LegendViewHost.Pump();
            var icon = Assert.IsType<MaptorIcon>(((Grid)button.Content).Children[0]);
            Assert.Equal(MaptorIconKind.LayerLabelsOff, icon.Kind);
            state.IsSelected = true;
            LegendViewHost.Pump();
            Assert.Equal(MaptorIconKind.LayerLabels, icon.Kind);
        });
    }
}
