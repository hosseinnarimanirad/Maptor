using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A legend row is built again each time it scrolls into view or a filter changes, so it has to stay cheap: its
/// templates are shared by every row, and its pop-ups are empty until they open.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapLegendItemViewTest
{
    // not a real layer: the brush of a real layer's type bar is static, so it belongs to the thread of the first test
    // that draws one
    private sealed record Layer(string LayerName);

    private static MapLegendItemView CreateRow(bool isEditable = false)
        => new() { DataContext = new Layer("a layer"), IsEditable = isEditable };

    [Fact]
    public void RowsShareTheirTemplates()
    {
        LegendViewHost.Run(() => CreateRow(), row =>
            Assert.Same(row.FindResource("NormalLayerTemplate"), CreateRow().FindResource("NormalLayerTemplate")));
    }

    [Theory]
    [InlineData("pendingChangesPopup")]
    [InlineData("symbologyDetailsPopup")]
    public void APopupIsBuiltWhenItOpens(string name)
    {
        LegendViewHost.Run(() => CreateRow(), row =>
        {
            var popup = Descendants(row).OfType<Popup>().Single(p => p.Name == name);
            var content = Assert.IsType<ContentControl>(popup.Child);

            Assert.Empty(Descendants(content));
            Assert.Same(row.DataContext, content.Content);

            // what opening the pop-up does, without showing it on the screen
            content.Measure(new Size(400, 400));

            var body = Descendants(content).OfType<Border>().First();

            Assert.Same(row.DataContext, body.DataContext);
        });
    }

    /// <summary>The handlers of the shared templates are connected: Enter in the title box is taken.</summary>
    [Fact]
    public void EnterInTheTitleBoxIsHandled()
    {
        LegendViewHost.Run(() => CreateRow(isEditable: true), row =>
        {
            var box = Descendants(row).OfType<TextBox>().Single(t => t.Name == "layerTitle");

            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Enter)
            {
                RoutedEvent = UIElement.KeyDownEvent
            };

            box.RaiseEvent(args);

            Assert.True(args.Handled);
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            yield return child;

            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
