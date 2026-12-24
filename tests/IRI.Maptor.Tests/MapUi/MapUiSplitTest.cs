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
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Resources = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// "Split here" in the right-click options of an edited line and the position box of a vertex on its line, on a
/// real map with the real mouse (see <see cref="MapUiHost"/>): they run only when <c>MAPTOR_UI_TEST</c> is 1.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiSplitTest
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

    private static Point[][] Parts(MapUiHost host)
    {
        var geometry = host.Map.CurrentEditingLayer!.GetLastGeometry();

        var parts = geometry.Points is not null ? new[] { geometry } : geometry.Geometries.ToArray();

        return parts.Select(g => g.Points.Select(p => new Point(p.X, p.Y)).ToArray()).ToArray();
    }

    private static Task<Response<Geometry<Point>>> StartEdit(MapUiHost host, bool canSplit, params WpfPoint[] line)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = false;

        // every check starts from the first default of each group of the ring ("split here": into parts)
        var editing = host.ViewModel.EditAsync(Line(host, line), null, canSplit ? new GeometryEditSubject("lines", null) { CanSplit = true } : null);

        host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");

        // a split is asked about with a dialog first: the checks split without it (one answers the question itself)
        host.Map.CurrentEditingLayer!.RequestConfirmSplit = null;

        host.Pump(300);

        return editing;
    }

    private static void CancelEdit(MapUiHost host, Task<Response<Geometry<Point>>> editing)
    {
        host.Map.CurrentEditingLayer?.CancelEditingCommand.Execute(null);

        host.Await(editing, "the edit was not cancelled");
    }

    private static void AssertPercent(double expected, PositionBox box)
        => Assert.Equal(expected, double.Parse(box.PercentText, System.Globalization.CultureInfo.InvariantCulture), 1);

    // the piece the position box measures, drawn on the overlay
    private static bool IsMeasuredPieceShown(MapUiHost host) => host.Map.MeasuredPieceOnMap?.IsShown == true;

    [Fact]
    public void ARightClickWhereTwoPartsMeet_OffersJoinHereUnderMore_AndAClickJoinsThem()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, canSplit: true, new WpfPoint(200, 300), new WpfPoint(400, 250), new WpfPoint(600, 300));

            var layer = host.Map.CurrentEditingLayer!;

            // cut at the corner, into parts
            Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));
            host.Pump(300);

            Assert.Equal(2, layer.PartCount);

            host.MoveTo(new WpfPoint(400, 250));
            host.RightClick();

            // it changes the parts of the line and is used less: a line of the menu of "More"
            Assert.DoesNotContain(Resources.mapPanel_edit_joinHere, EditMenuCheck.Texts(host));
            Assert.Contains(Resources.mapPanel_edit_more, EditMenuCheck.Texts(host));

            EditMenuCheck.Click(host, Resources.mapPanel_edit_more);
            host.Pump(300);

            host.Snapshot("join-ring");

            EditMenuCheck.Click(host, Resources.mapPanel_edit_joinHere);
            host.Pump(400);

            Assert.Equal(1, layer.PartCount);
            Assert.Equal(3, Parts(host)[0].Length);

            host.Snapshot("join-done");

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ARightClickBesideAnEdge_OffersSplit_OnlyInAnEditThatMaySplit_AndCtrlZTakesItBack()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // an edit that may not split: "add point" only
            var editing = StartEdit(host, canSplit: false, new WpfPoint(200, 300), new WpfPoint(600, 300));

            host.MoveTo(new WpfPoint(440, 304));
            host.RightClick();

            // an edit that may not split: add point and reshape (a new stretch of the line), then what every edge
            // has: move, rotate and the offsets. Five actions, a button each, no "More". No split.
            Assert.Equal(
                new[] { Resources.map_draw_addPoint, Resources.mapPanel_edit_reshape, Resources.mapPanel_edit_move, Resources.mapPanel_edit_rotate, Resources.mapPanel_currentPart_offset },
                EditMenuCheck.Texts(host));

            Assert.DoesNotContain(Resources.mapPanel_edit_split, EditMenuCheck.Texts(host));

            host.Click(new WpfPoint(150, 450));

            CancelEdit(host, editing);

            host.Pump(300);

            // one that may: "split here" as well
            editing = StartEdit(host, canSplit: true, new WpfPoint(200, 300), new WpfPoint(600, 300));

            host.MoveTo(new WpfPoint(440, 304));
            host.RightClick();

            // the ring: no Finish and Cancel; it stands on the point of the edge, which it marks
            var ring = EditMenuCheck.Ring(host);

            // six actions for five buttons: add point, split, reshape and move keep theirs; rotate and the offsets,
            // used least, are in the menu of "More"
            var offered = EditMenuCheck.Texts(host);

            Assert.Equal(new[] { Resources.map_draw_addPoint, Resources.mapPanel_edit_split, Resources.mapPanel_edit_reshape, Resources.mapPanel_edit_move, Resources.mapPanel_edit_more }, offered);
            Assert.Equal(new[] { Resources.mapPanel_edit_rotate, Resources.mapPanel_currentPart_offset }, EditMenuCheck.UnderMore(host));
            Assert.True(ring.ShowsMarker);
            Assert.False(ring.Geometry.IsFan);

            var centre = EditMenuCheck.Centre(host);

            Assert.InRange(centre.X, 438, 442);
            Assert.InRange(centre.Y, 298, 302);

            host.Snapshot("split-options");

            // resting on "split here" shows its two ways in place of the other buttons: into parts or into features
            host.MoveTo(EditMenuCheck.CentreOf(host, Resources.mapPanel_edit_split));
            host.Pump(800);

            Assert.Equal(Resources.mapPanel_edit_split, ring.OpenGroup?.Text);
            Assert.Null(ring.ButtonOf(EditMenuCheck.Item(host, Resources.map_draw_addPoint)));
            // the button says what it is, not one of its ways
            Assert.Equal(Resources.mapPanel_edit_split, ring.PillText);

            host.Snapshot("split-kinds");

            // chosen with the real mouse
            EditMenuCheck.Click(host, Resources.mapPanel_edit_splitIntoFeatures);
            host.Pump(500);

            Assert.Null(host.Map.RingMenuOnMap);

            // into features: the two sides are told apart on the map
            Assert.Equal(2, host.Map.CurrentEditingLayer!.Pieces.Select(p => p.Feature).Distinct().Count());
            Assert.Equal(2, host.CountInMap<PieceTag>(_ => true));

            var parts = Parts(host);

            Assert.Equal(2, parts.Length);
            AssertNear(host, new WpfPoint(200, 300), parts[0][0], 0.2);
            AssertNear(host, new WpfPoint(440, 300), parts[0][1], 0.2);
            AssertNear(host, new WpfPoint(440, 300), parts[1][0], 0.2);
            AssertNear(host, new WpfPoint(600, 300), parts[1][1], 0.2);

            host.Snapshot("split-done");

            // one step of undo: the point and the cut together
            host.PressReal(Key.Z, control: true);
            host.Pump(400);

            parts = Parts(host);

            Assert.Single(parts);
            Assert.Equal(2, parts[0].Length);

            // a split is asked about first (the application asks with a dialog): "no" leaves the line as it was
            var asked = 0;
            var answer = false;

            host.Map.CurrentEditingLayer!.RequestConfirmSplit = () => { asked++; return Task.FromResult(answer); };

            host.MoveTo(new WpfPoint(300, 304));
            host.RightClick();

            // a click on "split here" cuts nothing, whatever was used before: it shows the two ways
            EditMenuCheck.Click(host, Resources.mapPanel_edit_split);
            host.Pump(500);

            ring = EditMenuCheck.Ring(host);

            Assert.Equal(0, asked);
            Assert.Same(EditMenuCheck.Item(host, Resources.mapPanel_edit_split), ring.OpenGroup);
            Assert.Single(Parts(host));

            // a second click on it leaves them shown
            host.Click(EditMenuCheck.CentreOf(host, Resources.mapPanel_edit_split));
            host.Pump(300);

            Assert.NotNull(ring.OpenGroup);

            EditMenuCheck.Click(host, Resources.mapPanel_edit_splitIntoParts);
            host.Pump(500);

            Assert.Equal(1, asked);
            Assert.Null(host.Map.RingMenuOnMap);
            Assert.Single(Parts(host));

            answer = true;

            // asked again, and "yes": cut into features
            host.MoveTo(new WpfPoint(300, 304));
            host.RightClick();

            EditMenuCheck.Click(host, Resources.mapPanel_edit_splitIntoFeatures);
            host.Pump(500);

            Assert.Null(host.Map.RingMenuOnMap);
            Assert.Equal(2, asked);
            Assert.Equal(2, host.Map.CurrentEditingLayer!.Pieces.Select(p => p.Feature).Distinct().Count());

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ARingAtAVertex_LeavesTheVertexInView_MoreOpensOnARestOrAClick_AndClosesWhenThePointerLeavesTheRing()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // a corner, so the vertex does not also have "position on line"
            var editing = StartEdit(host, canSplit: true, new WpfPoint(200, 300), new WpfPoint(400, 250), new WpfPoint(600, 300));

            host.MoveTo(new WpfPoint(402, 252));
            host.RightClick();

            // around the vertex itself, not where the pointer was, and with no circle: the vertex shows the place.
            // No Finish and Cancel; the buttons side by side over the vertex, delete at the left end, More at the right.
            var ring = EditMenuCheck.Ring(host);

            var centre = EditMenuCheck.Centre(host);

            Assert.InRange(centre.X, 399, 401);
            Assert.InRange(centre.Y, 249, 251);
            Assert.False(ring.ShowsMarker);

            var texts = EditMenuCheck.Texts(host);

            // the everyday ones have a button: delete, split here, show and copy coordinates; reshape, move and
            // rotate, used less, are lines of the menu of "More"
            Assert.Equal(
                new[] { Resources.mapPanel_currentPoint_delete, Resources.mapPanel_edit_split, Resources.mapPanel_currentPoint_displayCoordinate, Resources.mapPanel_currentPoint_copyCoordinate, Resources.mapPanel_edit_more },
                texts);
            Assert.Equal(new[] { Resources.mapPanel_edit_reshape, Resources.mapPanel_edit_move, Resources.mapPanel_edit_rotate }, EditMenuCheck.UnderMore(host));
            Assert.DoesNotContain(Resources.mapPanel_edit_finish, texts);

            // five buttons: the same on both sides of the vertex, the middle one straight over it
            var places = texts.Select(t => EditMenuCheck.CentreOf(host, t)).ToList();

            Assert.InRange(places[2].X, centre.X - 0.5, centre.X + 0.5);
            Assert.InRange(places[0].X + places[4].X, 2 * centre.X - 1, 2 * centre.X + 1);
            Assert.InRange(places[1].X + places[3].X, 2 * centre.X - 1, 2 * centre.X + 1);

            var xs = texts.Select(t => EditMenuCheck.CentreOf(host, t).X).ToList();

            Assert.InRange(EditMenuCheck.CentreOf(host, Resources.mapPanel_currentPoint_delete).X, xs.Min() - 0.5, xs.Min() + 0.5);
            Assert.InRange(EditMenuCheck.CentreOf(host, Resources.mapPanel_edit_more).X, xs.Max() - 0.5, xs.Max() + 0.5);

            host.Snapshot("ring-vertex");

            // passing over "split here" does not open it; resting on it does
            var onMore = EditMenuCheck.CentreOf(host, Resources.mapPanel_edit_split);

            host.MoveTo(onMore);
            host.Pump(100);

            Assert.Null(ring.OpenGroup);

            host.Pump(700);

            Assert.Equal(Resources.mapPanel_edit_split, ring.OpenGroup?.Text);
            Assert.NotNull(ring.ButtonOf(EditMenuCheck.Item(host, Resources.mapPanel_edit_splitIntoParts)));
            Assert.NotNull(ring.ButtonOf(EditMenuCheck.Item(host, Resources.mapPanel_edit_splitIntoFeatures)));

            host.Snapshot("ring-vertex-split");

            // the pointer leaves the ring: the group closes, the ring stays
            host.MoveTo(new WpfPoint(centre.X + 160, centre.Y + 160));
            host.Pump(800);

            Assert.Null(ring.OpenGroup);
            Assert.NotNull(host.Map.RingMenuOnMap);

            // Esc on an open group closes the group, a second Esc the ring, and the edit goes on
            host.MoveTo(onMore);
            host.Pump(800);

            Assert.NotNull(ring.OpenGroup);

            host.Press(Key.Escape);

            // longer than a rest: the pointer is still on the group, which must not open again by itself
            host.Pump(700);

            Assert.True(ring.OpenGroup is null,
                $"Esc did not close the group; focus on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"}, editing: {host.Map.CurrentEditingLayer is not null}");

            host.Press(Key.Escape);
            host.Pump(200);

            Assert.Null(host.Map.RingMenuOnMap);
            Assert.NotNull(host.Map.CurrentEditingLayer);

            // a click on "More" opens its menu of names beside the ring and runs nothing; Esc closes the menu first
            host.MoveTo(new WpfPoint(402, 252));
            host.RightClick();

            ring = EditMenuCheck.Ring(host);

            EditMenuCheck.Click(host, Resources.mapPanel_edit_more);
            host.Pump(300);

            Assert.NotNull(ring.MoreList);
            Assert.Null(ring.OpenGroup);
            Assert.Equal(new[] { Resources.mapPanel_edit_reshape, Resources.mapPanel_edit_move, Resources.mapPanel_edit_rotate }, ring.MoreList!.Menu.Items.Select(i => i.Text));
            Assert.Equal(1, host.Map.CurrentEditingLayer!.PartCount);

            host.Snapshot("ring-vertex-more");

            host.Press(Key.Escape);
            host.Pump(200);

            Assert.Null(ring.MoreList);
            Assert.NotNull(host.Map.RingMenuOnMap);

            // a line of the menu, with the real mouse: reshape starts its line
            EditMenuCheck.Click(host, Resources.mapPanel_edit_reshape);
            host.Pump(400);

            Assert.Null(host.Map.RingMenuOnMap);
            Assert.NotNull(host.Map.EditSketchOnMap);

            host.Press(Key.Escape);
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);

            // and "into features" from its group on the ring, with a click
            host.MoveTo(new WpfPoint(402, 252));
            host.RightClick();

            EditMenuCheck.Click(host, Resources.mapPanel_edit_splitIntoFeatures);
            host.Pump(400);

            Assert.Null(host.Map.RingMenuOnMap);
            Assert.Equal(2, host.Map.CurrentEditingLayer!.PartCount);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ARingAtAVertexNearTheEdgeOfTheMap_OpensAsAFanThatStaysOnTheMap()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, canSplit: true, new WpfPoint(12, 300), new WpfPoint(300, 300));

            host.MoveTo(new WpfPoint(12, 300));
            host.RightClick();

            var ring = EditMenuCheck.Ring(host);

            Assert.True(ring.Geometry.IsFan);

            foreach (var text in EditMenuCheck.Texts(host))
                Assert.True(EditMenuCheck.CentreOf(host, text).X > 12, $"\"{text}\" is off the map");

            host.Snapshot("ring-fan");

            host.Press(Key.Escape);
            host.Pump(200);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void AddPoint_OpensThePositionBox_ATypedPercentMovesThePointAlongItsEdge_AndSplitCutsThere()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, canSplit: true, new WpfPoint(200, 300), new WpfPoint(600, 300));

            host.MoveTo(new WpfPoint(300, 304));
            host.RightClick();

            // "add point": the point goes in where the menu was opened, and the box opens beside it
            EditMenuCheck.Run(host, Resources.map_draw_addPoint);

            host.Pump(400);

            var box = host.Map.PositionBoxOnMap;

            Assert.NotNull(box);
            Assert.NotNull(host.FindInMap<PositionBox>());

            // a quarter of the way along the edge, and what is measured is drawn
            AssertPercent(25, box!);
            Assert.False(box.HasTyped);
            Assert.True(IsMeasuredPieceShown(host));
            Assert.EndsWith(" m", host.Map.MeasuredPieceOnMap!.VisibleLength);

            // the keyboard is still the map's: nothing was typed, so the focus was not taken
            Assert.False(Keyboard.FocusedElement is System.Windows.Controls.TextBox);

            box.PercentText = "60";

            host.Pump(200);

            Assert.True(box.IsValid);
            Assert.True(box.HasTyped);

            // typing shows where the point would go; the line is not changed yet
            AssertNear(host, new WpfPoint(300, 300), Parts(host)[0][1], 0.2);

            host.Snapshot("position-box");

            Assert.True(box.SplitNow(intoFeatures: true));

            host.Pump(400);

            Assert.Null(host.Map.PositionBoxOnMap);
            Assert.False(IsMeasuredPieceShown(host));

            var parts = Parts(host);

            Assert.Equal(2, parts.Length);
            AssertNear(host, new WpfPoint(440, 300), parts[0][1], 0.5);
            AssertNear(host, new WpfPoint(440, 300), parts[1][0], 0.5);
            AssertNear(host, new WpfPoint(600, 300), parts[1][1], 0.2);

            host.Snapshot("position-split");

            // three steps back: the cut, the move, the added point
            foreach (var expectedParts in new[] { 1, 1, 1 })
            {
                host.PressReal(Key.Z, control: true);
                host.Pump(300);

                Assert.Equal(expectedParts, Parts(host).Length);
            }

            Assert.Equal(2, Parts(host)[0].Length);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ThePositionBox_MeasuresFromTheOtherEnd_AndAlongTheWholeLine_AndEnterKeepsThePlace()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // an edit that may not split: the box still places the point; it has no Split button
            var editing = StartEdit(host, canSplit: false, new WpfPoint(200, 300), new WpfPoint(600, 300), new WpfPoint(600, 100));

            host.MoveTo(new WpfPoint(300, 304));
            host.RightClick();

            EditMenuCheck.Run(host, Resources.map_draw_addPoint);

            host.Pump(400);

            var box = host.Map.PositionBoxOnMap;

            Assert.NotNull(box);
            Assert.False(box!.SplitNow());

            // from the other end of the edge the same place is three quarters away
            var fromStart = box.FromText;

            box.FromEnd = true;

            Assert.NotEqual(fromStart, box.FromText);

            AssertPercent(75, box);
            Assert.False(box.HasTyped);

            // along the whole line (600 px), from its end: 25% is 150 px back from the last point, on the second edge
            box.WholeLine = true;
            box.PercentText = "25";

            host.Pump(200);

            Assert.True(box.CommitNow());

            host.Pump(400);

            Assert.Null(host.Map.PositionBoxOnMap);

            var points = Parts(host).Single();

            Assert.Equal(4, points.Length);
            AssertNear(host, new WpfPoint(600, 300), points[1], 0.2);
            AssertNear(host, new WpfPoint(600, 250), points[2], 0.5);

            // one step back: the point is on the first edge again
            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            points = Parts(host).Single();

            AssertNear(host, new WpfPoint(300, 300), points[1], 0.2);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ADigitTypedWhileTheBoxIsOpen_GoesIntoTheBox_AndAnInvalidValueIsNotUsed()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, canSplit: true, new WpfPoint(200, 300), new WpfPoint(400, 300), new WpfPoint(600, 300));

            // the vertex in the middle lies on the straight line between its neighbours: "position on line" is
            // offered, as a line of the menu of "More"
            host.MoveTo(new WpfPoint(400, 300));
            host.RightClick();

            var texts = EditMenuCheck.Texts(host);

            // under "More"
            Assert.DoesNotContain(Resources.mapPanel_currentPoint_positionOnLine, texts);
            Assert.Contains(Resources.mapPanel_edit_more, texts);
            Assert.NotNull(EditMenuCheck.Item(host, Resources.mapPanel_currentPoint_positionOnLine));
            Assert.Contains(Resources.mapPanel_currentPoint_delete, texts);

            EditMenuCheck.Run(host, Resources.mapPanel_currentPoint_positionOnLine);

            host.Pump(400);

            var box = host.Map.PositionBoxOnMap;

            Assert.NotNull(box);
            AssertPercent(50, box!);

            // the wheel over the percent field changes it by one a notch, to whole numbers, and the map does not zoom
            var zoom = host.Map.MapScale;

            var percentBox = box.PercentField;

            host.MoveTo(percentBox.TranslatePoint(new WpfPoint(percentBox.ActualWidth / 2, percentBox.ActualHeight / 2), host.Map));
            host.Pump(200);

            host.TurnWheel(away: true);

            AssertPercent(51, box);

            host.TurnWheel(away: false);
            host.TurnWheel(away: false);

            AssertPercent(49, box);

            Assert.Equal(zoom, host.Map.MapScale);

            // only shown, like a typed value: the vertex has not moved
            AssertNear(host, new WpfPoint(400, 300), Parts(host).Single()[1], 0.2);

            // by code: ten at a time, and never onto or past an end of the edge
            box.StepBy(isPercent: true, steps: 1, step: 10);

            AssertPercent(50, box);

            box.StepBy(isPercent: true, steps: 5, step: 10);

            AssertPercent(50, box);

            // the distance goes to the next whole metre
            var before = double.Parse(box.DistanceText, System.Globalization.CultureInfo.InvariantCulture);

            box.StepBy(isPercent: false, steps: 1);

            Assert.Equal(Math.Floor(before + 1e-6) + 1, double.Parse(box.DistanceText, System.Globalization.CultureInfo.InvariantCulture), 6);

            box.Refresh();

            // a digit on the map's keyboard starts the distance
            host.Press(Key.D7);
            host.Pump(200);

            Assert.Equal("7", box.DistanceText);
            Assert.True(Keyboard.FocusedElement is System.Windows.Controls.TextBox);

            // beyond the edge: not a place on it, nothing is done with it
            box.PercentText = "140";

            Assert.False(box.IsValid);
            Assert.False(box.CommitNow());
            Assert.False(box.SplitNow());
            Assert.NotNull(host.Map.PositionBoxOnMap);

            AssertNear(host, new WpfPoint(400, 300), Parts(host).Single()[1], 0.2);

            // dragged by its background (the corner beside the hint) the box moves with the pointer and stays open
            var corner = box.TranslatePoint(new WpfPoint(box.ActualWidth - 5, box.ActualHeight - 4), host.Map);

            host.Drag(corner, new WpfPoint(corner.X + 60, corner.Y + 40));
            host.Pump(200);

            Assert.NotNull(host.Map.PositionBoxOnMap);
            Assert.InRange(box.DragOffset.X, 58, 62);
            Assert.InRange(box.DragOffset.Y, 38, 42);

            var moved = box.TranslatePoint(new WpfPoint(box.ActualWidth - 5, box.ActualHeight - 4), host.Map);

            Assert.InRange(moved.X - corner.X, 58, 62);

            // the map did not pan under the drag
            AssertNear(host, new WpfPoint(400, 300), Parts(host).Single()[1], 0.2);

            host.Snapshot("position-box-moved");

            // a click on the map takes the box away
            host.Click(new WpfPoint(150, 450));
            host.Pump(300);

            Assert.Null(host.Map.PositionBoxOnMap);

            CancelEdit(host, editing);
        }, Plain);
    }
}
