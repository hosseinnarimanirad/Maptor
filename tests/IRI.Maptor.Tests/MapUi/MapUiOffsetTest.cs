using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Properties;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// Offset on a real map with the real mouse (see <see cref="MapUiHost"/>): they run only when <c>MAPTOR_UI_TEST</c>
/// is 1. The shapes are a line and a square the checks make themselves.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiOffsetTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static Task<Response<Geometry<Point>>> StartEdit(MapUiHost host, Geometry<Point> geometry)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = false;

        EditMenuDefaults.Session.Clear();

        var editing = host.ViewModel.EditAsync(geometry, null, new GeometryEditSubject("shapes", null) { CanSplit = true });

        host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");

        host.Map.CurrentEditingLayer!.RequestConfirmSplit = null;

        host.Pump(300);

        return editing;
    }

    private static Geometry<Point> Line(MapUiHost host, params WpfPoint[] line)
        => Geometry<Point>.Create(line.Select(host.ToMap).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Square(MapUiHost host)
    {
        var ring = new[] { new WpfPoint(200, 150), new WpfPoint(600, 150), new WpfPoint(600, 400), new WpfPoint(200, 400) }.Select(host.ToMap).ToList();

        return Geometry<Point>.Create(new List<Geometry<Point>> { Geometry<Point>.CreatePolygonRing(ring, SridHelper.WebMercator) }, GeometryType.Polygon, SridHelper.WebMercator);
    }

    private static void CancelEdit(MapUiHost host, Task<Response<Geometry<Point>>> editing)
    {
        host.Map.CurrentEditingLayer?.CancelEditingCommand.Execute(null);

        host.Await(editing, "the edit was not cancelled");
    }

    private static EditableFeatureLayer Layer(MapUiHost host) => host.Map.CurrentEditingLayer!;

    // the area of the edited polygon, in square pixels of the map control
    private static double AreaInPixels(MapUiHost host)
    {
        var ring = Layer(host).GetLastGeometry().Geometries![0].Points;

        var area = Math.Abs(Enumerable.Range(0, ring.Count).Sum(i => ring[i].X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * ring[i].Y) / 2);

        var pixel = host.MapLength(1);

        return area / (pixel * pixel);
    }

    [Fact]
    public void ALineCopy_StartsUnderMore_FollowsThePointer_TakesADistanceTypedInItsBox_AndAClickPlacesItAsOneUndoStep()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, Line(host, new WpfPoint(200, 300), new WpfPoint(600, 300)));

            host.MoveTo(new WpfPoint(400, 303));
            host.RightClick();

            // used least: "Offset" is the last action (a button when the ring has room, else a line of the menu of
            // "More") and holds its three ways
            Assert.DoesNotContain(Resources.mapPanel_edit_offsetCopy, EditMenuCheck.Texts(host));
            Assert.Equal(3, EditMenuCheck.Item(host, Resources.mapPanel_currentPart_offset).Children.Count);

            EditMenuCheck.Reveal(host, EditMenuCheck.Item(host, Resources.mapPanel_edit_offsetCopy));
            host.Pump(400);

            host.Snapshot("offset-more");

            EditMenuCheck.Click(host, Resources.mapPanel_edit_offsetCopy);
            host.Pump(400);

            Assert.Equal(EditSketchKind.OffsetCopy, host.Map.EditSketchOnMap);
            Assert.Equal(0, host.Map.OffsetPartOnMap);
            Assert.True(host.Map.EditSketchNoteOnMap!.IsShown);

            // the copy follows the pointer: 50 px above the line
            host.MoveTo(new WpfPoint(420, 250));
            host.Pump(300);

            var marks = host.Map.ShapeChangeMarksOnMap!;

            Assert.True(marks.IsShown);

            var copy = Assert.Single(marks.Lines);

            Assert.Equal(2, copy.Count);
            Assert.All(copy, p => Assert.InRange(p.Y, 249, 251));
            Assert.InRange(copy[0].X, 199, 201);
            Assert.InRange(copy[1].X, 599, 601);

            // a copy takes nothing away
            Assert.Empty(marks.RemovedLines);

            // the box beside the place the offset was started at shows the pointer's distance, in ground metres
            var box = host.Map.OffsetBoxOnMap!;

            var metresOf100Pixels = WebMercatorGround.Length(host.ToMap(new WpfPoint(400, 300)), host.ToMap(new WpfPoint(400, 200)));

            Assert.False(box.HasTyped);
            Assert.InRange(double.Parse(box.ValueText, CultureInfo.InvariantCulture), metresOf100Pixels * 0.49, metresOf100Pixels * 0.51);

            host.Snapshot("offset-line-preview");

            // a digit on the map starts typing in the box; the typed distance (ground metres) is 100 px here, give or
            // take the rounding to a whole metre
            var typed = Math.Max(1, Math.Round(metresOf100Pixels)).ToString("0", CultureInfo.InvariantCulture);

            host.Press(Key.D0 + (typed[0] - '0'));
            host.Pump(200);

            Assert.True(box.HasTyped);
            Assert.True(box.IsKeyboardFocusWithin);
            Assert.Equal(typed.Substring(0, 1), box.ValueText);

            box.ValueText = typed;
            host.Pump(200);

            var expected = 300 - 100 * double.Parse(typed, CultureInfo.InvariantCulture) / metresOf100Pixels;

            Assert.All(Assert.Single(marks.Lines), p => Assert.InRange(p.Y, expected - 1.5, expected + 1.5));
            Assert.False(box.IsShownInvalid);

            host.Snapshot("offset-line-typed");

            // "other side": the copy goes below the line, until the pointer crosses the line
            box.ButtonPressed!.Invoke();
            host.Pump(200);

            Assert.All(Assert.Single(marks.Lines), p => Assert.InRange(p.Y, 600 - expected - 1.5, 600 - expected + 1.5));

            // the field emptied: the pointer gives the distance again, still on the other side
            box.ValueText = string.Empty;
            host.Pump(200);

            Assert.False(box.HasTyped);
            Assert.All(Assert.Single(marks.Lines), p => Assert.InRange(p.Y, 349, 351));

            // (away from the box, which sits below the place the offset was started at and takes the mouse)
            host.MoveTo(new WpfPoint(250, 330));
            host.Pump(300);

            Assert.All(Assert.Single(marks.Lines), p => Assert.InRange(p.Y, 329, 331));

            host.MoveTo(new WpfPoint(420, 250));
            host.Pump(300);

            Assert.Equal(EditSketchKind.OffsetCopy, host.Map.EditSketchOnMap);
            Assert.All(Assert.Single(marks.Lines), p => Assert.InRange(p.Y, 249, 251));

            // a click places the copy: a second part, 50 px above
            host.Click(new WpfPoint(420, 250));
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.False(marks.IsShown);
            Assert.Null(host.Map.OffsetBoxOnMap);

            var result = Layer(host).GetLastGeometry();

            Assert.Equal(GeometryType.MultiLineString, result.Type);
            Assert.Equal(2, result.Geometries!.Count);
            Assert.All(result.Geometries[1].Points.Select(host.OnMap), p => Assert.InRange(p.Y, 248.5, 251.5));

            host.Snapshot("offset-line-placed");

            // one step of undo
            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            Assert.Equal(GeometryType.LineString, Layer(host).GetLastGeometry().Type);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void APolygon_ShrinksToThePointerInside_GrowsOutside_WithNoRoomSaysSo_AndARightClickLeaves()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, Square(host));

            // a polygon has no copy: the offset itself is a line of the menu of "More", after rotate, with no ways to choose
            host.MoveTo(new WpfPoint(400, 153));
            host.RightClick();

            Assert.Equal(new[] { Resources.mapPanel_edit_rotate, Resources.mapPanel_edit_offset }, EditMenuCheck.UnderMore(host));
            Assert.False(EditMenuCheck.Item(host, Resources.mapPanel_edit_offset).HasChildren);

            host.Press(Key.Escape);
            host.Pump(200);

            // from the sketch bar: the only polygon is the one
            Layer(host).OffsetCommand.Execute(null);
            host.Pump(300);

            Assert.Equal(EditSketchKind.OffsetMove, host.Map.EditSketchOnMap);
            Assert.Equal(0, host.Map.OffsetPartOnMap);

            // the pointer in the middle: no room to shrink that far; a click changes nothing and the offset goes on
            host.MoveTo(new WpfPoint(400, 275));
            host.Pump(300);

            Assert.True(host.Map.ShapeChangeMarksOnMap!.IsShown);
            Assert.Empty(host.Map.ShapeChangeMarksOnMap.Lines);
            Assert.True(host.Map.OffsetBoxOnMap!.IsShownInvalid);
            Assert.Equal(0, host.Map.EditSketchMarksOnMap!.AreaCount);

            host.Click(new WpfPoint(400, 275));
            host.Pump(300);

            Assert.Equal(EditSketchKind.OffsetMove, host.Map.EditSketchOnMap);
            Assert.InRange(AreaInPixels(host), 400 * 250 - 600, 400 * 250 + 600);

            host.Snapshot("offset-no-room");

            // 30 px inside the top edge: the square shrinks by 30 on every side
            host.MoveTo(new WpfPoint(400, 180));
            host.Pump(300);

            var ring = Assert.Single(host.Map.ShapeChangeMarksOnMap.Lines);

            Assert.Equal(5, ring.Count);
            Assert.InRange(ring.Min(p => p.X), 229, 231);
            Assert.InRange(ring.Max(p => p.Y), 369, 371);

            // what it loses is tinted (red), and the field is fine again
            Assert.Equal(1, host.Map.EditSketchMarksOnMap!.AreaCount);
            Assert.False(host.Map.OffsetBoxOnMap!.IsShownInvalid);

            host.Snapshot("offset-polygon-preview");

            host.Click(new WpfPoint(400, 180));
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.InRange(AreaInPixels(host), 340 * 190 - 800, 340 * 190 + 800);

            // from the edge's menu, the pointer outside: it would grow; a right click leaves with no change
            host.MoveTo(new WpfPoint(400, 183));
            host.RightClick();

            EditMenuCheck.Click(host, Resources.mapPanel_edit_more);
            host.Pump(400);

            EditMenuCheck.Click(host, Resources.mapPanel_edit_offset);
            host.Pump(400);

            Assert.Equal(EditSketchKind.OffsetMove, host.Map.EditSketchOnMap);

            host.MoveTo(new WpfPoint(400, 140));
            host.Pump(300);

            ring = Assert.Single(host.Map.ShapeChangeMarksOnMap.Lines);

            Assert.InRange(ring.Min(p => p.Y), 139, 141);
            Assert.InRange(ring.Min(p => p.X), 189, 191);

            host.Snapshot("offset-polygon-grow");

            host.RightClick();
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.False(host.Map.ShapeChangeMarksOnMap.IsShown);
            Assert.Null(host.Map.OffsetBoxOnMap);
            Assert.InRange(AreaInPixels(host), 340 * 190 - 800, 340 * 190 + 800);

            CancelEdit(host, editing);
        }, Plain);
    }
}
