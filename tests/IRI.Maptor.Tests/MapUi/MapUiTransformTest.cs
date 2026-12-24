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
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Resources = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// Move, copy and rotate on a real map with the real mouse (see <see cref="MapUiHost"/>): they run only when
/// <c>MAPTOR_UI_TEST</c> is 1. The shapes are a square and a line the checks make themselves.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiTransformTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static void WithCursorBox(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = true;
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

    // a square of the map control from (200, 150) to (600, 400); its middle is (400, 275)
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

    [Fact]
    public void InPersian_MoreIsTheLeftEnd_ItsMenuOpensAwayFromTheRing_AndKeepsItsPlaceWhenALineOpensItsLines()
    {
        if (!MapUiHost.IsEnabled)
            return;

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        var previous = localization.CurrentCulture;

        localization.SetCulture(CultureInfo.GetCultureInfo("fa-IR"));

        try
        {
            MapUiHost.Run(host =>
            {
                var editing = StartEdit(host, Square(host));

                host.MoveTo(new WpfPoint(600, 400));
                host.RightClick();

                var ring = EditMenuCheck.Ring(host);

                // mirrored: delete at the right end, "More" at the left end
                var centre = EditMenuCheck.Centre(host);
                var more = EditMenuCheck.CentreOf(host, ring.Menu.MoreText);
                var delete = EditMenuCheck.CentreOf(host, ring.Arrangement.Places[0].Item);

                Assert.True(more.X < centre.X - 30 && delete.X > centre.X + 30, $"More is at {more}, delete at {delete}, the ring at {centre}");

                host.Snapshot("rtl-ring");

                host.Click(more);
                host.WaitFor(() => ring.MoreList is not null, "the menu of More did not open");
                host.Pump(300);

                var list = ring.MoreList!;

                var line = list.RowOf(ById(host, "edit.move"))!;

                // on the map, from its left edge to its right one (a mirrored element has its own origin on the right)
                (double Left, double Right, double Top) On(System.Windows.FrameworkElement element)
                {
                    var a = element.TranslatePoint(new WpfPoint(0, 0), host.Map);
                    var b = element.TranslatePoint(new WpfPoint(element.ActualWidth, 0), host.Map);

                    return (Math.Min(a.X, b.X), Math.Max(a.X, b.X), a.Y);
                }

                // beside "More", on the side away from the ring
                var before = On(line);

                Assert.True(before.Right < more.X - 15, $"the menu is at {before.Left:0}..{before.Right:0}, More at {more.X:0}");

                host.Snapshot("rtl-more");

                // the line "Move" opens its lines further from the ring; the menu itself stays where it was
                EditMenuCheck.Reveal(host, ById(host, "edit.move.move"));
                host.Pump(300);

                var after = On(line);

                Assert.True(Math.Abs(after.Left - before.Left) <= 1 && Math.Abs(after.Top - before.Top) <= 1, $"the menu moved from {before} to {after} when its line opened");

                var childAt = On(list.RowOf(ById(host, "edit.move.move"))!);

                Assert.True(childAt.Left >= 0 && childAt.Right <= host.Map.ActualWidth, $"the opened lines are at {childAt.Left:0}..{childAt.Right:0}, off the map");
                Assert.True(childAt.Right <= after.Left + 1, $"the opened lines at {childAt.Left:0}..{childAt.Right:0} are not on the far side of the menu at {after.Left:0}..{after.Right:0}");

                host.Snapshot("rtl-more-lines");

                EditMenuCheck.Click(host, ById(host, "edit.move.move"));
                host.Pump(400);

                Assert.Equal(EditSketchKind.Move, host.Map.EditSketchOnMap);

                host.Press(Key.Escape);
                host.Pump(300);

                CancelEdit(host, editing);
            }, Plain);
        }
        finally
        {
            localization.SetCulture(previous);
        }
    }

    // an action of the ring by its id, also one a group holds
    private static EditMenuItem ById(MapUiHost host, string id)
    {
        var items = EditMenuCheck.Ring(host).Menu.Items;

        return items.Concat(items.SelectMany(i => i.Children)).Single(i => i.Id == id);
    }

    // the box round points, in pixels of the map control
    private static (double Left, double Top, double Right, double Bottom) Box(IEnumerable<WpfPoint> points)
    {
        var all = points.ToList();

        return (all.Min(p => p.X), all.Min(p => p.Y), all.Max(p => p.X), all.Max(p => p.Y));
    }

    private static void AssertBox((double Left, double Top, double Right, double Bottom) box, double left, double top, double right, double bottom, double pixels = 1.5)
        => Assert.True(
            Math.Abs(box.Left - left) <= pixels && Math.Abs(box.Top - top) <= pixels && Math.Abs(box.Right - right) <= pixels && Math.Abs(box.Bottom - bottom) <= pixels,
            $"expected ({left} {top} {right} {bottom}), was ({box.Left:0.0} {box.Top:0.0} {box.Right:0.0} {box.Bottom:0.0})");

    private static IEnumerable<WpfPoint> ShapeOnMap(MapUiHost host)
    {
        var geometry = Layer(host).GetLastGeometry();

        IEnumerable<Point> Of(Geometry<Point> g) => g.Points is { Count: > 0 } points ? points : g.Geometries!.SelectMany(Of);

        return Of(geometry).Select(host.OnMap);
    }

    [Fact]
    public void AMove_HoldsTheSquareAtItsCorner_ShowsOldAndNewPlace_AndAClickPutsItThereAsOneUndoStep()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, Square(host));

            host.MoveTo(new WpfPoint(600, 400));
            host.RightClick();

            // move and rotate are used less in GIS work: lines of the menu of "More", after reshape
            Assert.Equal(new[] { Resources.mapPanel_edit_reshape, Resources.mapPanel_edit_move, Resources.mapPanel_edit_rotate }, EditMenuCheck.UnderMore(host));

            // the line "Move" opens its ways beside it: the move itself, and the copies
            EditMenuCheck.Reveal(host, ById(host, "edit.move.move"));

            host.Snapshot("move-ring");

            EditMenuCheck.Click(host, ById(host, "edit.move.move"));
            host.Pump(400);

            Assert.Equal(EditSketchKind.Move, host.Map.EditSketchOnMap);
            Assert.Equal(0, host.Map.TransformPartOnMap);
            Assert.True(host.Map.EditSketchNoteOnMap!.IsShown);

            // the corner goes with the pointer: 50 to the right, 100 up
            host.MoveTo(new WpfPoint(650, 300));
            host.Pump(300);

            var marks = host.Map.ShapeChangeMarksOnMap!;

            Assert.True(marks.IsShown);

            AssertBox(Box(Assert.Single(marks.Lines)), 250, 50, 650, 300);

            // where it is, it leaves
            AssertBox(Box(Assert.Single(marks.RemovedLines)), 200, 150, 600, 400);

            host.Snapshot("move-preview");

            host.Click(new WpfPoint(650, 300));
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.False(marks.IsShown);

            AssertBox(Box(ShapeOnMap(host)), 250, 50, 650, 300);

            // one step of undo
            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            AssertBox(Box(ShapeOnMap(host)), 200, 150, 600, 400);

            // a copy that would lie on the square it came from is not made: a note, and the copy goes on
            host.MoveTo(new WpfPoint(600, 400));
            host.RightClick();

            EditMenuCheck.Ring(host).Choose(ById(host, "edit.move.copyFeature"));
            host.Pump(400);

            Assert.Equal(EditSketchKind.CopyIntoFeatures, host.Map.EditSketchOnMap);

            host.MoveTo(new WpfPoint(640, 420));
            host.Pump(300);

            // a copy takes nothing away
            Assert.Empty(marks.RemovedLines);

            host.Click(new WpfPoint(640, 420));
            host.Pump(300);

            Assert.Equal(EditSketchKind.CopyIntoFeatures, host.Map.EditSketchOnMap);
            Assert.Equal(GeometryType.Polygon, Layer(host).GetLastGeometry().Type);

            host.Snapshot("copy-on-polygon");

            // a right click leaves, with no change
            host.RightClick();
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ARotate_TurnsTheSquareRoundItsMiddle_TheAngleFollowsThePointerOrIsTyped_AndRoundACornerWhenAsked()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, Square(host));

            host.MoveTo(new WpfPoint(600, 400));
            host.RightClick();

            EditMenuCheck.Click(host, ById(host, "edit.rotate.middle"));
            host.Pump(400);

            Assert.Equal(EditSketchKind.Rotate, host.Map.EditSketchOnMap);

            var box = host.Map.AngleBoxOnMap!;

            // the corner taken is to the lower right of the middle (a bearing of 122°); the pointer straight below
            // the middle (180°): a turn of 58° clockwise
            host.MoveTo(new WpfPoint(400, 520));
            host.Pump(300);

            Assert.False(box.HasTyped);
            Assert.InRange(double.Parse(box.ValueText, CultureInfo.InvariantCulture), 57.5, 58.5);

            var marks = host.Map.ShapeChangeMarksOnMap!;

            Assert.Single(marks.Lines);
            Assert.Single(marks.RemovedLines);

            host.Snapshot("rotate-preview");

            // typed: a quarter turn; the square of 400 by 250 stands 250 by 400 round the same middle
            host.Press(Key.D9);
            host.Pump(200);

            Assert.True(box.HasTyped);
            Assert.True(box.IsKeyboardFocusWithin);

            box.ValueText = "90";
            host.Pump(200);

            AssertBox(Box(Assert.Single(marks.Lines)), 275, 75, 525, 475);

            host.Snapshot("rotate-typed");

            // Enter in the box
            Assert.True(box.Commit!.Invoke());
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.Null(host.Map.AngleBoxOnMap);

            AssertBox(Box(ShapeOnMap(host)), 275, 75, 525, 475);

            // the first corner (upper left) went clockwise to the upper right
            var first = host.OnMap(Layer(host).GetLastGeometry().Geometries![0].Points[0]);

            Assert.InRange(first.X, 523.5, 526.5);
            Assert.InRange(first.Y, 73.5, 76.5);

            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            AssertBox(Box(ShapeOnMap(host)), 200, 150, 600, 400);

            // round a corner: it stays, the rest turns; a minus turns the other way
            host.MoveTo(new WpfPoint(200, 400));
            host.RightClick();

            EditMenuCheck.Ring(host).Choose(ById(host, "edit.rotate.here"));
            host.Pump(400);

            Assert.Equal(EditSketchKind.RotateAround, host.Map.EditSketchOnMap);

            host.MoveTo(new WpfPoint(300, 480));
            host.Pump(300);

            host.Map.AngleBoxOnMap!.ValueText = "-90";
            host.Pump(200);

            // counterclockwise round the lower left corner: the square lies to its upper left
            AssertBox(Box(Assert.Single(marks.Lines)), -50, 0, 200, 400);

            Assert.True(host.Map.AngleBoxOnMap.Commit!.Invoke());
            host.Pump(300);

            AssertBox(Box(ShapeOnMap(host)), -50, 0, 200, 400);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ACopyOfALine_IsASecondPart_ATypedLengthMovesByThatManyMetres_AndTheSketchBarMovesTheWholeShape()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, Line(host, new WpfPoint(200, 300), new WpfPoint(400, 300)));

            // from an edge: held at the place on the edge
            host.MoveTo(new WpfPoint(300, 303));
            host.RightClick();

            EditMenuCheck.Ring(host).Choose(ById(host, "edit.move.copyPart"));
            host.Pump(400);

            Assert.Equal(EditSketchKind.Copy, host.Map.EditSketchOnMap);

            host.MoveTo(new WpfPoint(300, 200));
            host.Pump(300);

            var marks = host.Map.ShapeChangeMarksOnMap!;

            Assert.Empty(marks.RemovedLines);
            Assert.All(Assert.Single(marks.Lines), p => Assert.InRange(p.Y, 199, 201));

            host.Snapshot("copy-line-preview");

            host.Click(new WpfPoint(300, 200));
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);

            var result = Layer(host).GetLastGeometry();

            Assert.Equal(GeometryType.MultiLineString, result.Type);
            Assert.Equal(2, result.Geometries!.Count);
            Assert.All(result.Geometries[1].Points.Select(host.OnMap), p => Assert.InRange(p.Y, 198.5, 201.5));

            // the copy moved by a typed length: held at its right end, the pointer to the east, L and whole metres
            // that are 100 px here, give or take the rounding
            host.MoveTo(new WpfPoint(400, 200));
            host.RightClick();

            EditMenuCheck.Ring(host).Choose(ById(host, "edit.move.move"));
            host.Pump(400);

            Assert.Equal(EditSketchKind.Move, host.Map.EditSketchOnMap);
            Assert.Equal(1, host.Map.TransformPartOnMap);

            host.MoveTo(new WpfPoint(470, 200));
            host.Pump(300);

            var metresOf100Pixels = WebMercatorGround.Length(host.ToMap(new WpfPoint(400, 200)), host.ToMap(new WpfPoint(500, 200)));

            var typed = Math.Max(1, Math.Round(metresOf100Pixels)).ToString("0", CultureInfo.InvariantCulture);

            host.Press(Key.L);

            foreach (var digit in typed)
                host.Press(Key.D0 + (digit - '0'));

            host.Pump(200);

            host.Snapshot("move-typed-length");

            host.Press(Key.Enter);
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);

            var expected = 100 * double.Parse(typed, CultureInfo.InvariantCulture) / metresOf100Pixels;

            var moved = Layer(host).GetLastGeometry().Geometries![1].Points.Select(host.OnMap).ToList();

            Assert.InRange(moved[0].X, 200 + expected - 2, 200 + expected + 2);
            Assert.InRange(moved[1].X, 400 + expected - 2, 400 + expected + 2);
            Assert.All(moved, p => Assert.InRange(p.Y, 198.5, 201.5));

            // the first line stayed
            Assert.All(Layer(host).GetLastGeometry().Geometries![0].Points.Select(host.OnMap), p => Assert.InRange(p.Y, 298.5, 301.5));

            // from the sketch bar: the whole shape; the first click holds it, Backspace lets it go, Esc leaves
            Layer(host).MoveCommand.Execute(null);
            host.Pump(300);

            Assert.Equal(EditSketchKind.Move, host.Map.EditSketchOnMap);
            Assert.Equal(EditableFeatureLayer.WholeShape, host.Map.TransformPartOnMap);

            host.MoveTo(new WpfPoint(250, 350));
            host.Pump(200);

            Assert.False(marks.IsShown);

            host.Click(new WpfPoint(250, 350));

            host.MoveTo(new WpfPoint(280, 380));
            host.Pump(300);

            Assert.Equal(2, marks.Lines.Count);
            Assert.Equal(2, marks.RemovedLines.Count);

            host.Press(Key.Back);
            host.Pump(200);

            Assert.False(marks.IsShown);
            Assert.Equal(EditSketchKind.Move, host.Map.EditSketchOnMap);

            host.Press(Key.Escape);
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.Equal(2, Layer(host).GetLastGeometry().Geometries!.Count);

            CancelEdit(host, editing);
        }, WithCursorBox);
    }
}
