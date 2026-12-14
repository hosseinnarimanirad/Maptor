using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Services;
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
/// Several vertices of an edit selected together on the map: Ctrl+click toggles a vertex, a Ctrl+drag box adds what
/// is in it and does not pan, the ring's Delete and the Delete key remove them together (one step of undo), a
/// delete that would leave a part too few points says so, "Select points" does it without Ctrl, Esc ends the
/// selection and not the edit. Runs only when <c>MAPTOR_UI_TEST</c> is 1 (see <see cref="MapUiHost"/>).
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiSelectTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static Task<Response<Geometry<Point>>> StartEdit(MapUiHost host, params WpfPoint[] corners)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = false;

        EditMenuDefaults.Session.Clear();

        var ring = Geometry<Point>.CreatePolygonRing(corners.Select(host.ToMap).ToList(), SridHelper.WebMercator);

        var polygon = Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, SridHelper.WebMercator);

        var editing = host.ViewModel.EditAsync(polygon, null, new GeometryEditSubject("shapes", null));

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

    private static int PointCount(MapUiHost host) => Layer(host).GetPartsPoints()[0].Count;

    private static string Note(string key, int count) => string.Format(CultureInfo.CurrentCulture, key, count);

    [Fact]
    public void CtrlClicksAndABox_SelectVertices_AndTheRingDeletesThemTogether()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            // a rectangle with a point in the middle of each side
            var editing = StartEdit(host,
                new WpfPoint(200, 150), new WpfPoint(400, 150), new WpfPoint(600, 150), new WpfPoint(600, 275),
                new WpfPoint(600, 400), new WpfPoint(400, 400), new WpfPoint(200, 400), new WpfPoint(200, 275));

            var layer = Layer(host);

            var cornerBefore = host.OnMap(layer.GetPartsPoints()[0][0]);

            // Ctrl+click: one vertex, and the note counts it
            host.WithControl(() => host.Click(new WpfPoint(400, 150)));

            Assert.Equal(1, layer.SelectedVertexCount);
            Assert.Equal(Note(Resources.map_select_note, 1), host.Map.EditSketchNoteOnMap!.Text);

            // Ctrl+drag: a box round the right side's middle and lower corner adds both; the map does not pan
            host.WithControl(() => host.Drag(new WpfPoint(560, 230), new WpfPoint(640, 440)));

            Assert.Equal(3, layer.SelectedVertexCount);
            Assert.Null(host.Map.VertexSelectBoxOnMap);

            var cornerAfter = host.OnMap(layer.GetPartsPoints()[0][0]);

            Assert.True(Math.Abs(cornerAfter.X - cornerBefore.X) < 1 && Math.Abs(cornerAfter.Y - cornerBefore.Y) < 1, "the Ctrl+drag panned the map");
            Assert.Equal(8, PointCount(host));

            // Ctrl+click on a selected vertex takes it out, again puts it back
            host.WithControl(() => host.Click(new WpfPoint(400, 150)));

            Assert.Equal(2, layer.SelectedVertexCount);

            host.WithControl(() => host.Click(new WpfPoint(400, 150)));

            Assert.Equal(3, layer.SelectedVertexCount);
            Assert.Equal(Note(Resources.map_select_note, 3), host.Map.EditSketchNoteOnMap.Text);

            host.Snapshot("select-three");

            // the ring of a selected vertex: its Delete is for all three
            host.MoveTo(new WpfPoint(600, 400));
            host.RightClick();

            var deleteAll = Note(Resources.mapPanel_selection_deleteCount, 3);

            Assert.Contains(deleteAll, EditMenuCheck.Texts(host));
            Assert.Equal(3, layer.SelectedVertexCount);

            host.Snapshot("select-ring");

            EditMenuCheck.Click(host, deleteAll);

            host.WaitFor(() => PointCount(host) == 5, "the three vertices were not deleted");

            Assert.Equal(0, Layer(host).SelectedVertexCount);
            Assert.False(host.Map.EditSketchNoteOnMap.IsShown);

            // one step of undo brings all three back
            host.PressReal(Key.Z, control: true);

            host.WaitFor(() => PointCount(host) == 8, "one undo did not bring the three vertices back");

            // the ring of a vertex that is not selected deletes that one, as before
            host.WithControl(() => host.Click(new WpfPoint(400, 150)));
            host.WithControl(() => host.Click(new WpfPoint(400, 400)));

            host.MoveTo(new WpfPoint(200, 275));
            host.RightClick();

            Assert.Contains(Resources.mapPanel_currentPoint_delete, EditMenuCheck.Texts(host));
            Assert.DoesNotContain(Note(Resources.mapPanel_selection_deleteCount, 2), EditMenuCheck.Texts(host));

            host.Press(Key.Escape);

            CancelEdit(host, editing);
        }, Plain);
    }

    [Fact]
    public void SelectPoints_SelectsWithoutCtrl_APartKeepsItsPoints_AndEscEndsTheSelectionOnly()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            var editing = StartEdit(host, new WpfPoint(200, 150), new WpfPoint(600, 150), new WpfPoint(600, 400), new WpfPoint(200, 400));

            var layer = Layer(host);

            // "Select points" of the sketch bar
            layer.IsSelectingVertices = true;

            host.Pump(100);

            Assert.Equal(Note(Resources.map_select_modeNote, 0), host.Map.EditSketchNoteOnMap!.Text);

            // a drag is a box now: the two upper corners
            host.Drag(new WpfPoint(160, 110), new WpfPoint(640, 190));

            Assert.Equal(2, layer.SelectedVertexCount);

            // Delete would leave the square two points: nothing goes, a note says why
            host.MoveTo(new WpfPoint(420, 260));
            host.Press(Key.Delete);

            Assert.Equal(4, PointCount(host));
            Assert.Equal(2, layer.SelectedVertexCount);
            Assert.True(host.Map.PointerHintOnMap!.IsShown);
            Assert.Equal(Resources.map_select_tooFew, host.Map.PointerHintOnMap.Text);

            host.Snapshot("select-refused");

            // a click on a selected corner takes it out; Delete then removes the other one
            host.Click(new WpfPoint(600, 150));

            Assert.Equal(1, layer.SelectedVertexCount);

            host.Press(Key.Delete);

            host.WaitFor(() => PointCount(host) == 3, "the selected corner was not deleted");

            // Esc ends the selection and "Select points", not the edit
            host.Click(new WpfPoint(600, 400));

            Assert.Equal(1, Layer(host).SelectedVertexCount);

            host.Press(Key.Escape);

            Assert.Equal(0, Layer(host).SelectedVertexCount);
            Assert.False(Layer(host).IsSelectingVertices);
            Assert.NotNull(host.Map.CurrentEditingLayer);
            Assert.False(host.Map.EditSketchNoteOnMap.IsShown);

            // with it off a plain click on the map ends a selection made with Ctrl
            host.WithControl(() => host.Click(new WpfPoint(600, 400)));

            Assert.Equal(1, Layer(host).SelectedVertexCount);

            host.Click(new WpfPoint(100, 500));

            Assert.Equal(0, Layer(host).SelectedVertexCount);
            Assert.Equal(3, PointCount(host));

            CancelEdit(host, editing);
        }, Plain);
    }
}
