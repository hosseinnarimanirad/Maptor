using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Resources = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// A line drawn in an edit (cut polygon, reshape, add hole) and the hole's own menu, on a real map with the real mouse
/// (see <see cref="MapUiHost"/>): they run only when <c>MAPTOR_UI_TEST</c> is 1. The polygon is a square of the map
/// control from (200, 150) to (600, 400).
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiShapesTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static Geometry<Point> Square(MapUiHost host)
    {
        var ring = new[] { new WpfPoint(200, 150), new WpfPoint(600, 150), new WpfPoint(600, 400), new WpfPoint(200, 400) }.Select(host.ToMap).ToList();

        return Geometry<Point>.Create(new System.Collections.Generic.List<Geometry<Point>> { Geometry<Point>.CreatePolygonRing(ring, SridHelper.WebMercator) }, GeometryType.Polygon, SridHelper.WebMercator);
    }

    private static Task<Response<Geometry<Point>>> StartEdit(MapUiHost host)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = false;

        EditMenuDefaults.Session.Clear();

        var editing = host.ViewModel.EditAsync(Square(host), null, new GeometryEditSubject("parcels", null) { CanSplit = true });

        host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");

        host.Map.CurrentEditingLayer!.RequestConfirmSplit = null;

        host.Pump(300);

        return editing;
    }

    private static Task<Response<Geometry<Point>>> StartLineEdit(MapUiHost host, params WpfPoint[] line)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = false;

        EditMenuDefaults.Session.Clear();

        var geometry = Geometry<Point>.Create(line.Select(host.ToMap).ToList(), GeometryType.LineString, SridHelper.WebMercator);

        var editing = host.ViewModel.EditAsync(geometry, null, new GeometryEditSubject("lines", null) { CanSplit = true });

        host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");

        host.Pump(300);

        return editing;
    }

    private static void CancelEdit(MapUiHost host, Task<Response<Geometry<Point>>> editing)
    {
        host.Map.CurrentEditingLayer?.CancelEditingCommand.Execute(null);

        host.Await(editing, "the edit was not cancelled");
    }

    private static EditableFeatureLayer Layer(MapUiHost host) => host.Map.CurrentEditingLayer!;

    // the area of the edited shape, in square pixels of the map control
    private static double AreaInPixels(MapUiHost host)
    {
        static double Ring(System.Collections.Generic.IReadOnlyList<Point> r)
            => System.Math.Abs(Enumerable.Range(0, r.Count).Sum(i => r[i].X * r[(i + 1) % r.Count].Y - r[(i + 1) % r.Count].X * r[i].Y) / 2);

        var geometry = Layer(host).GetLastGeometry();

        var polygons = geometry.Type == GeometryType.Polygon ? new[] { geometry } : geometry.Geometries!.ToArray();

        var area = polygons.Sum(p => Ring(p.Geometries![0].Points) - p.Geometries.Skip(1).Sum(h => Ring(h.Points)));

        var pixel = host.MapLength(1);

        return area / (pixel * pixel);
    }

    [Fact]
    public void ACutIntoFeatures_StartsOnTheEdge_IsTintedWhileDrawn_AndAClickOnTheOtherEdgeCutsThePolygon()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host);

            host.MoveTo(new WpfPoint(400, 154));
            host.RightClick();

            Assert.Contains(Resources.mapPanel_edit_cutPolygon, EditMenuCheck.Texts(host));
            Assert.NotNull(EditMenuCheck.Item(host, Resources.mapPanel_edit_reshape));

            // add point, cut polygon, reshape, move and "More": the cut is the second button, up and to the left
            Assert.Equal(
                new[] { Resources.map_draw_addPoint, Resources.mapPanel_edit_cutPolygon, Resources.mapPanel_edit_reshape, Resources.mapPanel_edit_move, Resources.mapPanel_edit_more },
                EditMenuCheck.Texts(host));

            var cut = EditMenuCheck.CentreOf(host, Resources.mapPanel_edit_cutPolygon);
            var centre = EditMenuCheck.Centre(host);

            Assert.True(cut.Y < centre.Y - 30 && cut.X < centre.X - 30, $"Cut polygon is at {cut}, the ring at {centre}");

            // resting on it shows its two ways
            host.MoveTo(cut);
            host.Pump(800);

            host.Snapshot("cut-kinds");

            EditMenuCheck.Click(host, Resources.mapPanel_edit_cutIntoFeatures);
            host.Pump(400);

            Assert.Null(host.Map.RingMenuOnMap);
            Assert.Equal(EditSketchKind.CutIntoFeatures, host.Map.EditSketchOnMap);
            Assert.Single(host.Map.EditSketchPoints);
            Assert.True(host.Map.EditSketchNoteOnMap?.IsShown);

            // a point inside: no cut yet, the drawing goes on
            host.Click(new WpfPoint(400, 275));
            host.Pump(200);

            Assert.Equal(2, host.Map.EditSketchPoints.Count);
            Assert.Equal(1, Layer(host).PartCount);

            // near the other edge: the two pieces it would make are tinted
            host.MoveTo(new WpfPoint(402, 397));
            host.Pump(300);

            Assert.Equal(2, host.Map.EditSketchMarksOnMap!.AreaCount);

            host.Snapshot("cut-drawn");

            host.Click(new WpfPoint(402, 397));
            host.Pump(400);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.False(host.Map.EditSketchNoteOnMap?.IsShown);
            Assert.Equal(0, host.Map.EditSketchMarksOnMap!.AreaCount);

            Assert.Equal(2, Layer(host).PartCount);
            Assert.Equal(2, Layer(host).Pieces.Select(p => p.Feature).Distinct().Count());
            Assert.Equal(2, host.CountInMap<PieceTag>(_ => true));

            host.Snapshot("cut-done");

            // Ctrl+Z: the square again
            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            Assert.Equal(1, Layer(host).PartCount);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void ACornerOfThePolygon_OffersCutAndReshape_AndACutFromCornerToCornerMakesTwoTriangles()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host);

            host.MoveTo(new WpfPoint(200, 150));
            host.RightClick();

            Assert.Contains(Resources.mapPanel_edit_cutPolygon, EditMenuCheck.Texts(host));
            Assert.NotNull(EditMenuCheck.Item(host, Resources.mapPanel_edit_reshape));

            host.Snapshot("corner-ring");

            EditMenuCheck.Run(host, Resources.mapPanel_edit_cutIntoParts);
            host.Pump(300);

            Assert.Equal(EditSketchKind.Cut, host.Map.EditSketchOnMap);
            Assert.Single(host.Map.EditSketchPoints);

            // straight to the opposite corner
            host.Click(new WpfPoint(598, 398));
            host.Pump(400);

            host.Snapshot("corner-cut");

            Assert.True(host.Map.EditSketchOnMap is null, $"still drawing, {host.Map.EditSketchPoints.Count} points: " +
                string.Join(" ", host.Map.EditSketchPoints.Select(p => host.OnMap(p).ToString())));
            Assert.Equal(2, Layer(host).PartCount);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void APolylineReshaped_ThenFinishInTheSketchBar_TakesTheNewWay_AndTheEditGoesOn()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartLineEdit(host, new WpfPoint(200, 300), new WpfPoint(400, 300), new WpfPoint(600, 300));

            host.MoveTo(new WpfPoint(300, 303));
            host.RightClick();

            EditMenuCheck.Click(host, Resources.mapPanel_edit_reshape);
            host.Pump(400);

            Assert.Equal(EditSketchKind.Reshape, host.Map.EditSketchOnMap);

            host.Click(new WpfPoint(350, 200));
            host.Click(new WpfPoint(500, 200));

            host.Snapshot("line-reshape-drawn");

            // Finish of the sketch bar, as the user pressed it
            Layer(host).FinishEditingCommand.Execute(null);
            host.Pump(400);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.NotNull(host.Map.CurrentEditingLayer);
            Assert.False(editing.IsCompleted);

            var points = Layer(host).GetLastGeometry().Points.Select(host.OnMap).ToList();

            Assert.Contains(points, p => System.Math.Abs(p.X - 500) < 2 && System.Math.Abs(p.Y - 200) < 2);

            host.Snapshot("line-reshape-done");

            // a second Finish ends the edit, with the new way
            Layer(host).FinishEditingCommand.Execute(null);

            var result = host.Await(editing, "the edit did not finish");

            Assert.Contains(result.Result!.Points.Select(host.OnMap), p => System.Math.Abs(p.X - 500) < 2 && System.Math.Abs(p.Y - 200) < 2);
        }, Plain);
    }

    [Fact]
    public void AnInnerVertexOfAPolyline_OffersReshapeInOneClick_AndTheNewWayEndsBackOnTheLine()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartLineEdit(host, new WpfPoint(200, 300), new WpfPoint(400, 300), new WpfPoint(600, 300));

            // an end of the line: no reshape there (continue line draws on)
            host.MoveTo(new WpfPoint(200, 300));
            host.RightClick();

            Assert.DoesNotContain(Resources.mapPanel_edit_reshape, EditMenuCheck.Texts(host));

            host.Press(Key.Escape);
            host.Pump(200);

            host.MoveTo(new WpfPoint(400, 300));
            host.RightClick();

            Assert.NotNull(EditMenuCheck.Item(host, Resources.mapPanel_edit_reshape));

            host.Snapshot("line-vertex-ring");

            EditMenuCheck.Click(host, Resources.mapPanel_edit_reshape);
            host.Pump(400);

            Assert.Equal(EditSketchKind.Reshape, host.Map.EditSketchOnMap);

            host.Click(new WpfPoint(450, 220));

            // back on the line: done
            host.Click(new WpfPoint(520, 302));
            host.Pump(400);

            Assert.Null(host.Map.EditSketchOnMap);

            var points = Layer(host).GetLastGeometry().Points.Select(host.OnMap).ToList();

            Assert.Contains(points, p => System.Math.Abs(p.X - 450) < 2 && System.Math.Abs(p.Y - 220) < 2);
            Assert.Equal(200, points[0].X, 1);
            Assert.Equal(600, points[^1].X, 1);

            host.Snapshot("line-vertex-reshape");

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void AReshape_AddsTheNewWay_ShowingWhatItAddsWhileDrawn_AndCtrlZTakesItBack()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host);

            var before = AreaInPixels(host);

            host.MoveTo(new WpfPoint(300, 154));
            host.RightClick();

            EditMenuCheck.Click(host, Resources.mapPanel_edit_reshape);
            host.Pump(400);

            Assert.Equal(EditSketchKind.Reshape, host.Map.EditSketchOnMap);

            host.Click(new WpfPoint(300, 80));
            host.Click(new WpfPoint(500, 80));

            host.MoveTo(new WpfPoint(500, 152));
            host.Pump(300);

            // green: what it adds
            Assert.True(host.Map.EditSketchMarksOnMap!.AreaCount >= 1);

            host.Snapshot("reshape-drawn");

            host.Click(new WpfPoint(500, 152));
            host.Pump(400);

            Assert.Null(host.Map.EditSketchOnMap);

            // 200 × 70 pixels more
            Assert.InRange(AreaInPixels(host) - before, 13000, 15000);

            host.Snapshot("reshape-done");

            host.PressReal(Key.Z, control: true);
            host.Pump(300);

            Assert.InRange(AreaInPixels(host), before - 50, before + 50);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void BackspaceTakesTheLastPointAway_AndEscEndsTheLine_WithNoChange_TheEditGoesOn()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host);

            host.MoveTo(new WpfPoint(400, 154));
            host.RightClick();

            EditMenuCheck.Run(host, Resources.mapPanel_edit_cutIntoParts);
            host.Pump(300);

            Assert.Equal(EditSketchKind.Cut, host.Map.EditSketchOnMap);

            host.Click(new WpfPoint(350, 250));
            host.Click(new WpfPoint(450, 300));

            Assert.Equal(3, host.Map.EditSketchPoints.Count);

            host.Press(Key.Back);
            host.Pump(200);

            Assert.Equal(2, host.Map.EditSketchPoints.Count);

            host.Press(Key.Escape);
            host.Pump(300);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.False(host.Map.EditSketchNoteOnMap?.IsShown);
            Assert.NotNull(host.Map.CurrentEditingLayer);
            Assert.Equal(1, Layer(host).PartCount);
            Assert.False(Layer(host).CanUndo);

            // the edit goes on: a drag moves a corner
            host.Drag(new WpfPoint(600, 150), new WpfPoint(620, 130), 8);
            host.Pump(300);

            Assert.True(Layer(host).CanUndo);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void AHoleDrawnFromTheSketchBar_IsClosedOnItsFirstPoint_AndItsEdgeOffersDeleteHole()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host);

            // the "Add hole" button of the sketch bar
            Assert.True(Layer(host).CanAddHole);

            Layer(host).AddHoleCommand.Execute(null);
            host.Pump(300);

            Assert.Equal(EditSketchKind.AddHole, host.Map.EditSketchOnMap);
            Assert.Empty(host.Map.EditSketchPoints);

            host.Click(new WpfPoint(300, 250));
            host.Click(new WpfPoint(400, 250));
            host.Click(new WpfPoint(400, 320));

            host.Snapshot("hole-drawn");

            // on its first point: closed
            host.Click(new WpfPoint(302, 251));
            host.Pump(400);

            Assert.Null(host.Map.EditSketchOnMap);
            Assert.Equal(2, Layer(host).GetLastGeometry().Geometries!.Count);

            host.Snapshot("hole-done");

            // on the edge of the hole: Delete hole
            host.MoveTo(new WpfPoint(350, 252));
            host.RightClick();

            Assert.Contains(Resources.mapPanel_edit_deleteHole, EditMenuCheck.Texts(host));

            EditMenuCheck.Click(host, Resources.mapPanel_edit_deleteHole);
            host.Pump(400);

            Assert.Single(Layer(host).GetLastGeometry().Geometries!);

            CancelEdit(host, editing);
        }, Plain);
    }
}
