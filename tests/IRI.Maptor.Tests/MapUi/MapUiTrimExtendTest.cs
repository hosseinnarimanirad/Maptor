using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Shapes;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Resources = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// "Extend to edge" and "Trim to edge" in the right-click options of an edited line, on a real map with the real
/// mouse (see <see cref="MapUiHost"/>): they run only when <c>MAPTOR_UI_TEST</c> is 1. The edge is a drawing the
/// check makes itself.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiTrimExtendTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static Geometry<Point> Line(MapUiHost host, params WpfPoint[] onMap)
        => Geometry<Point>.Create(onMap.Select(host.ToMap).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static void AssertNear(MapUiHost host, WpfPoint expectedOnMap, Point actual, double pixels)
    {
        var expected = host.ToMap(expectedOnMap);
        var tolerance = host.MapLength(pixels);

        Assert.True(
            Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance,
            $"expected ({expected.X:0.00} {expected.Y:0.00}), was ({actual.X:0.00} {actual.Y:0.00}), tolerance {tolerance:0.00}");
    }

    private static Point[] Points(MapUiHost host)
        => host.Map.CurrentEditingLayer!.GetLastGeometry().Points.Select(p => new Point(p.X, p.Y)).ToArray();

    /// <summary>A road to meet (a drawing), then an edit of a line; the pointer is moved once so the edges are read.</summary>
    private static Task<Response<Geometry<Point>>> StartEditBesideRoad(MapUiHost host, bool snappingOn, WpfPoint[] road, WpfPoint[] line)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = snappingOn;
        host.ViewModel.SketchBar.Snapping.IsDrawingsChecked = true;

        host.ViewModel.AddDrawingItem(Line(host, road), "road");

        host.Pump(300);

        var editing = host.ViewModel.EditAsync(Line(host, line), null);

        host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");

        host.Pump(300);

        // the edges are read in the background from the first mouse move of the edit
        host.MoveTo(new WpfPoint(150, 150));
        host.Pump(200);
        host.MoveTo(new WpfPoint(160, 160));
        host.Pump(800);

        return editing;
    }

    private static void CancelEdit(MapUiHost host, Task<Response<Geometry<Point>>> editing)
    {
        host.Map.CurrentEditingLayer?.CancelEditingCommand.Execute(null);

        host.Await(editing, "the edit was not cancelled");
    }

    // the preview's line on the overlay: 3 px wide, shown
    private static int PreviewLines(MapUiHost host)
        => host.CountInMap<Polyline>(p => p.Visibility == Visibility.Visible && p.StrokeThickness == 3);

    [Fact]
    public void ARightClickOnALineEnd_OffersExtendToEdge_WhichMovesTheEndOntoTheEdge_AndCtrlZTakesItBack()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // a road straight down at x = 700; the line ends 200 px short of it and starts with nothing behind it
            var editing = StartEditBesideRoad(host, snappingOn: true,
                road: new[] { new WpfPoint(700, 100), new WpfPoint(700, 500) },
                line: new[] { new WpfPoint(200, 300), new WpfPoint(500, 300) });

            // the start: straight on (to the left) there is no edge, so four options as before
            host.MoveTo(new WpfPoint(200, 300));
            host.RightClick();

            Assert.NotNull(host.FindInMap<MapFourOptions>());
            Assert.Null(host.FindInMap<MapFiveOptions>());
            Assert.Equal(0, PreviewLines(host));

            // the end: straight on is the road
            host.MoveTo(new WpfPoint(500, 300));
            host.RightClick();

            var options = host.FindInMap<MapFiveOptions>();

            Assert.NotNull(options);

            var menu = (MapOptionsViewModel)options!.DataContext;

            Assert.Equal(Resources.mapPanel_currentPoint_extendToEdge, menu.MiddleToolTip);
            Assert.Equal(Resources.mapPanel_currentPoint_continueLine, menu.UpperRightToolTip);
            Assert.Equal(Resources.mapPanel_currentPoint_delete, menu.UpperLeftToolTip);

            Assert.Equal(1, PreviewLines(host));

            host.Snapshot("extend-preview");

            menu.MiddleCommand.Execute(null);

            host.Pump(300);

            var points = Points(host);

            Assert.Equal(2, points.Length);
            AssertNear(host, new WpfPoint(200, 300), points[0], 0.2);
            AssertNear(host, new WpfPoint(700, 300), points[1], 0.2);

            Assert.Null(host.FindInMap<MapFiveOptions>());
            Assert.Equal(0, PreviewLines(host));

            host.Snapshot("extend-done");

            // one step of undo
            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            points = Points(host);

            Assert.Equal(2, points.Length);
            AssertNear(host, new WpfPoint(500, 300), points[1], 0.2);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ARightClickOnAPieceBeyondAnEdge_OffersTrimToEdge_WithSnappingOff_AndCtrlZTakesItBack()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // a road straight down at x = 500; the line crosses it and sticks out 100 px beyond
            var editing = StartEditBesideRoad(host, snappingOn: false,
                road: new[] { new WpfPoint(500, 100), new WpfPoint(500, 500) },
                line: new[] { new WpfPoint(200, 300), new WpfPoint(400, 300), new WpfPoint(600, 300) });

            // 4 px beside the piece that sticks out
            host.MoveTo(new WpfPoint(560, 304));
            host.RightClick();

            var options = host.FindInMap<MapFourOptions>();

            Assert.NotNull(options);

            var menu = (MapOptionsViewModel)options!.DataContext;

            Assert.Equal(Resources.mapPanel_edit_trimToEdge, menu.UpperRightToolTip);
            Assert.Equal(Resources.map_draw_addPoint, menu.UpperLeftToolTip);
            Assert.Equal(Resources.mapPanel_edit_finish, menu.RightToolTip);
            Assert.Equal(Resources.mapPanel_edit_cancel, menu.LeftToolTip);

            Assert.Equal(1, PreviewLines(host));

            host.Snapshot("trim-preview");

            menu.UpperRightCommand.Execute(null);

            host.Pump(400);

            var points = Points(host);

            Assert.Equal(3, points.Length);
            AssertNear(host, new WpfPoint(200, 300), points[0], 0.2);
            AssertNear(host, new WpfPoint(400, 300), points[1], 0.2);
            AssertNear(host, new WpfPoint(500, 300), points[2], 0.2);

            Assert.Equal(0, PreviewLines(host));

            host.Snapshot("trim-done");

            // the line ends on the road now: nothing sticks out, so the three options as before
            host.MoveTo(new WpfPoint(450, 304));
            host.RightClick();

            Assert.Null(host.FindInMap<MapFourOptions>());

            var plain = host.FindInMap<MapThreeOptions>();

            Assert.NotNull(plain);
            Assert.Equal(Resources.map_draw_addPoint, ((MapOptionsViewModel)plain!.DataContext).MiddleToolTip);

            // away with the options, then one step of undo
            host.Click(new WpfPoint(150, 450));
            host.Pump(200);

            host.PressReal(Key.Z, control: true);
            host.Pump(400);

            points = Points(host);

            Assert.Equal(3, points.Length);
            AssertNear(host, new WpfPoint(600, 300), points[2], 0.2);

            CancelEdit(host, editing);
        }, Plain);
    }
}
