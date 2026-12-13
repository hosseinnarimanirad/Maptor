using System.Linq;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// "Merge with…" on a line drawing: the line drawing under the pointer is lit, a click merges it, a polygon is not
/// offered, and Esc ends. On a real map with the real mouse (see <see cref="MapUiHost"/>): only when
/// <c>MAPTOR_UI_TEST</c> is 1. The drawings are made up by the check.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiMergeDrawingsTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static Geometry<Point> Line(MapUiHost host, params WpfPoint[] onMap)
        => Geometry<Point>.Create(onMap.Select(host.ToMap).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    [Fact]
    public void ClickedLineDrawings_AreMergedIntoTheChosenOne_APolygonIsNot_AndEscEnds()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var vm = host.ViewModel;

            vm.AddDrawingItem(Line(host, new WpfPoint(150, 300), new WpfPoint(350, 280)), "Pipe");
            vm.AddDrawingItem(Line(host, new WpfPoint(350, 280), new WpfPoint(550, 270), new WpfPoint(550, 150)), "Pipe (2)");
            vm.AddDrawingItem(Line(host, new WpfPoint(600, 400), new WpfPoint(700, 420)), "Pipe (3)");

            var square = Geometry<Point>.CreatePolygon(new[] { new WpfPoint(200, 420), new WpfPoint(300, 420), new WpfPoint(300, 480), new WpfPoint(200, 480) }.Select(host.ToMap).ToList(), SridHelper.WebMercator);

            vm.AddDrawingItem(square, "Playground");

            host.Pump(300);

            var pipe = vm.DrawingItems.Single(d => d.LayerName == "Pipe");

            Assert.True(vm.CanMergeDrawingsInto(pipe));
            Assert.False(vm.CanMergeDrawingsInto(vm.DrawingItems.Single(d => d.LayerName == "Playground")));

            var picking = vm.RequestPickDrawingsToMerge!(pipe);

            host.Pump(200);

            Assert.Same(pipe, host.Map.MergeTarget);
            Assert.True(host.Map.DrawingPickMarksOnMap!.IsNoteShown);

            // over the polygon: nothing lit
            host.MoveTo(new WpfPoint(250, 450));
            host.MoveTo(new WpfPoint(252, 451));

            Assert.Null(host.Map.DrawingPickMarksOnMap.LitLabel);

            // over the second pipe: lit, with its name
            host.MoveTo(new WpfPoint(550, 200));
            host.MoveTo(new WpfPoint(551, 201));

            Assert.Contains("Pipe (2)", host.Map.DrawingPickMarksOnMap.LitLabel);

            host.Snapshot("merge-lit");

            host.Click(new WpfPoint(551, 201));

            Assert.Equal(3, vm.DrawingItems.Count);
            Assert.Equal(GeometryType.LineString, pipe.Geometry!.Type);
            Assert.Equal(4, pipe.Geometry.Points.Count);

            // still picking: the third pipe touches nothing, so it becomes a second part
            host.Click(new WpfPoint(650, 410));

            Assert.Equal(2, vm.DrawingItems.Count);
            Assert.Equal(GeometryType.MultiLineString, pipe.Geometry!.Type);

            host.Snapshot("merge-done");

            // no other line drawing is left: the picking ended by itself
            Assert.Null(host.Map.MergeTarget);
            Assert.True(picking.IsCompleted);
            Assert.False(host.Map.DrawingPickMarksOnMap.IsNoteShown);

            // a new session ends with Esc and merges nothing
            vm.AddDrawingItem(Line(host, new WpfPoint(600, 500), new WpfPoint(700, 520)), "Pipe (4)");
            host.Pump(200);

            var again = vm.RequestPickDrawingsToMerge!(pipe);

            host.Pump(100);
            host.Press(Key.Escape);

            Assert.True(again.IsCompleted);
            Assert.Null(host.Map.MergeTarget);
            Assert.Equal(3, vm.DrawingItems.Count);
        }, Plain);
    }
}
