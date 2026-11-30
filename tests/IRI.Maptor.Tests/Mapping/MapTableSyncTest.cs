using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What the map is asked to draw for the attribute-table tabs, on made-up layers: a real map view model with
/// its draw requests recorded instead of a map control. The map shows the selection of the current tab only,
/// a layer's full table draws none, and every tab lists the layer's own features.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapTableSyncTest
{
    private sealed class TestMap : MapViewModelBase { }

    private static Feature<Point> CreateFeature(int id)
    {
        var feature = Geometry<Point>.Create(id, id, SridHelper.WebMercator).AsFeature();

        feature.Id = id;

        return feature;
    }

    private static VectorLayer CreateLayer(string name, params Feature<Point>[] features) =>
        new VectorLayer(name, new MemoryDataSource(features, resetIds: false), VisualParameters.CreateNew(1),
                        LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                        IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

    private static SelectedLayer CreateTab(VectorLayer layer, IEnumerable<Feature<Point>> rows, bool showSelectedOnMap) =>
        new SelectedLayer(null!, layer, new List<Field>())
        {
            ShowSelectedOnMap = showSelectedOnMap,
            Features = new ObservableCollection<Feature<Point>>(rows),
        };

    /// <summary>The map view model with every draw request written to a log: "clear-selection", "clear", "select:n", "highlight:n", "flash:n".</summary>
    private static void WithMap(Action<TestMap, List<string>> body)
    {
        WpfTestHost.Run(() =>
        {
            var map = new TestMap();

            var log = new List<string>();

            // the selection layer is the one these checks are about; other clears (highlight, flash) are "clear"
            map.RequestClearLayerByTag = (isCleared, _, _, _) =>
                log.Add(isCleared(new LayerTag(1) { LayerType = LayerType.Selection }) ? "clear-selection" : "clear");
            map.RequestClearLayerByCriteria = (_, _, _, _) => log.Add("clear");
            map.RequestSelectGeometries = (_, geometries, _) => { log.Add($"select:{geometries.Count}"); return Task.CompletedTask; };
            map.RequestHighlightGeometries = (_, geometries, _) => { log.Add($"highlight:{geometries.Count}"); return Task.CompletedTask; };
            map.RequestFlashPoints = points => log.Add($"flash:{points.Count}");

            body(map, log);
        });
    }

    private static bool DrewSelection(List<string> log) => log.Any(e => e.StartsWith("select:"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoOfARow_DrawsASelection_OnlyForATabThatShowsItsRows(bool showSelectedOnMap)
    {
        WithMap((map, log) =>
        {
            var first = CreateFeature(1);
            var second = CreateFeature(2);
            var layer = CreateLayer("layer", first, second);

            var tab = CreateTab(layer, [first, second], showSelectedOnMap);

            map.AddSelectedLayer(tab).GetAwaiter().GetResult();

            ((IEditableVectorDataSource)layer.DataSource).Remove(first);

            tab.UpdateHighlightedFeatures([first]);

            log.Clear();

            tab.UndoCurrentRowChangesAsync().GetAwaiter().GetResult();

            Assert.Equal(showSelectedOnMap, DrewSelection(log));

            if (showSelectedOnMap)
                Assert.Contains("select:2", log);
        });
    }

    [Fact]
    public void SwitchingTabs_ShowsTheSelectionOfTheCurrentTabOnly()
    {
        WithMap((map, log) =>
        {
            var first = CreateFeature(1);
            var second = CreateFeature(2);

            var selection = CreateTab(CreateLayer("selected", first, second), [first, second], showSelectedOnMap: true);

            var other = CreateFeature(3);

            var fullTable = CreateTab(CreateLayer("full", other), [other], showSelectedOnMap: false);

            map.AddSelectedLayer(selection).GetAwaiter().GetResult();
            map.AddSelectedLayer(fullTable).GetAwaiter().GetResult();

            log.Clear();

            map.CurrentLayer = selection;

            Assert.Contains("select:2", log);

            log.Clear();

            // the full table draws no selection, and what the other tab drew is removed
            map.CurrentLayer = fullTable;

            Assert.Contains("clear-selection", log);
            Assert.False(DrewSelection(log));
        });
    }

    [Fact]
    public void ClosingATab_ChangesTheMap_OnlyWhenItIsTheCurrentOne()
    {
        WithMap((map, log) =>
        {
            var first = CreateFeature(1);
            var second = CreateFeature(2);

            var selectionLayer = CreateLayer("selected", first, second);
            var selection = CreateTab(selectionLayer, [first, second], showSelectedOnMap: true);

            var other = CreateFeature(3);

            var fullLayer = CreateLayer("full", other);
            var fullTable = CreateTab(fullLayer, [other], showSelectedOnMap: false);

            var third = CreateFeature(4);

            var thirdLayer = CreateLayer("third", third);
            var thirdTab = CreateTab(thirdLayer, [third], showSelectedOnMap: true);

            map.AddSelectedLayer(fullTable).GetAwaiter().GetResult();
            map.AddSelectedLayer(thirdTab).GetAwaiter().GetResult();
            map.AddSelectedLayer(selection).GetAwaiter().GetResult();

            Assert.Same(selection, map.CurrentLayer);

            log.Clear();

            // not the current tab: the current tab's selection stays on the map
            map.RemoveSelectedLayer(fullLayer);

            Assert.Empty(log);
            Assert.Same(selection, map.CurrentLayer);

            // the current tab: its drawings go, then the tab that becomes current draws its own
            map.RemoveSelectedLayer(selectionLayer);

            Assert.Same(thirdTab, map.CurrentLayer);
            Assert.Equal("clear-selection", log.First());

            // the next tab's selection is the last word on the selection layer: nothing clears it afterwards
            Assert.Equal("select:1", log.Last(e => e.StartsWith("select:") || e == "clear-selection"));
        });
    }

    [Fact]
    public void TabBuiltFromCopies_ListsTheLayersOwnFeatures()
    {
        WithMap((map, _) =>
        {
            var first = CreateFeature(1);
            var second = CreateFeature(2);
            var layer = CreateLayer("layer", first, second);

            // what a server search hands over: new objects with the same ids
            var tab = CreateTab(layer, [CreateFeature(2), CreateFeature(1)], showSelectedOnMap: true);

            map.AddSelectedLayer(tab).GetAwaiter().GetResult();

            Assert.Same(second, tab.Features[0]);
            Assert.Same(first, tab.Features[1]);

            // so a delete in the table is a tracked change of the layer
            ((IEditableVectorDataSource)layer.DataSource).Remove(tab.Features[0]);

            Assert.True(layer.HasPendingChanges);
            Assert.Equal(1, layer.NumberOfDeletedFeatures);
        });
    }
}
