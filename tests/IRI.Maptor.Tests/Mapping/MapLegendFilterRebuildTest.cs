using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Windows.Data;
using System.Windows.Media;
using System;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The legend builds its rows again only when a filter changes which layers it lists, at the top level and inside
/// the groups. The groups stay collapsed: a layer's own row draws with a static brush, which belongs to the thread
/// of the first test that draws one.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapLegendFilterRebuildTest
{
    public sealed record Host(ObservableCollection<ILayer> Layers);

    [Fact]
    public void AFilterThatListsTheSameLayersKeepsTheRows()
    {
        Run((view, legend, transport, water) =>
        {
            Filter(legend, "roa");

            var rows = Rows(view);
            var rebuilt = CountRebuilds(transport);

            Assert.Single(rows);

            Filter(legend, "road");

            Assert.Equal(rows, Rows(view));
            Assert.Equal(0, rebuilt());
        });
    }

    [Fact]
    public void AFilterThatListsOtherLayersShowsThem()
    {
        Run((view, legend, transport, water) =>
        {
            Filter(legend, "road");

            Assert.Equal(["transport"], Names(view));
            Assert.Equal(["roads"], Names(transport));

            Filter(legend, "r");

            Assert.Equal(["transport", "water"], Names(view));
            Assert.Equal(["rails", "roads"], Names(transport));

            Filter(legend, "nothing");

            Assert.Empty(Names(view));

            Filter(legend, "");

            Assert.Equal(["transport", "water"], Names(view));
            Assert.Equal(["rails", "roads"], Names(transport));
        });
    }

    /// <summary>The top level lists the same groups, so only the group itself can show the difference.</summary>
    [Fact]
    public void ALayerTypeIsHiddenInsideAGroupThatStays()
    {
        Run((view, legend, transport, water) =>
        {
            var rows = Rows(view);
            var kml = legend.DataSourceKindFilterItems.Single(i => i.Kind == DataSourceKind.Kml);

            kml.IsSelected = false;
            LegendViewHost.Pump();

            Assert.Equal(rows, Rows(view));
            Assert.Equal(["roads"], Names(transport));

            legend.ClearFilterCommand.Execute(null);
            LegendViewHost.Pump();

            Assert.Equal(rows, Rows(view));
            Assert.Equal(["rails", "roads"], Names(transport));
        });
    }

    [Fact]
    public void ALayerAddedUnderAFilterIsFiltered()
    {
        Run((view, legend, transport, water) =>
        {
            Filter(legend, "road");

            transport.AddSubLayer(Layer("ferries", 3, DataSourceKind.GeoJson));
            transport.AddSubLayer(Layer("road signs", 4, DataSourceKind.GeoJson));
            LegendViewHost.Pump();

            Assert.Equal(["road signs", "roads"], Names(transport));
        });
    }

    /// <summary>What loading a project asks for.</summary>
    [Fact]
    public void ARequestedRefreshStillBuildsTheRowsAgain()
    {
        Run((view, legend, transport, water) =>
        {
            var rows = Rows(view);

            legend.RequestRefreshView!();
            LegendViewHost.Pump();

            Assert.Equal(["transport", "water"], Names(view));
            Assert.Empty(Rows(view).Intersect(rows));
        });
    }

    private static void Run(Action<MapLegendView, LegendViewModel, GroupLayer, GroupLayer> check)
    {
        var legend = new LegendViewModel();

        GroupLayer transport = null!, water = null!;

        LegendViewHost.Run(
            () =>
            {
                transport = Group("transport", 2, Layer("roads", 1, DataSourceKind.GeoJson), Layer("rails", 2, DataSourceKind.Kml));
                water = Group("water", 1, Layer("rivers", 1, DataSourceKind.GeoJson));

                return new MapLegendView { DataContext = new Host([transport, water]), LegendViewModel = legend };
            },
            view => check(view, legend, transport, water));
    }

    private static void Filter(LegendViewModel legend, string text)
    {
        legend.LayerNameFilterText = text;
        LegendViewHost.Pump();
    }

    private static GroupLayer Group(string name, int order, params ILayer[] children)
    {
        var group = new GroupLayer(name) { TocOrder = order };

        foreach (var child in children)
            group.AddSubLayer(child);

        return group;
    }

    private static VectorLayer Layer(string name, int order, DataSourceKind kind)
        => new(name,
               new MemoryDataSource(new List<Geometry<Point>> { Geometry<Point>.Create(0, 0, SridHelper.WebMercator) }, true, kind),
               VisualParameters.CreateNew(),
               LayerType.VectorLayer,
               RenderMode.Default,
               RasterizationMethod.GdiPlus,
               ScaleInterval.All)
        { TocOrder = order };

    private static List<MapLegendItemView> Rows(MapLegendView view) => Descendants(view).OfType<MapLegendItemView>().ToList();

    private static List<string> Names(MapLegendView view) => Rows(view).Select(r => ((ILayer)r.DataContext).LayerName).ToList();

    private static List<string> Names(GroupLayer group)
        => CollectionViewSource.GetDefaultView(group.SubLayers).Cast<ILayer>().Select(l => l.LayerName).ToList();

    private static Func<int> CountRebuilds(GroupLayer group)
    {
        var count = 0;

        CollectionViewSource.GetDefaultView(group.SubLayers).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
                count++;
        };

        return () => count;
    }

    private static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject parent)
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
