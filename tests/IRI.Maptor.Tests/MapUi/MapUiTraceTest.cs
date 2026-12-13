using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// Trace on a real map with the real mouse (see <see cref="MapUiHost"/>): they run only when <c>MAPTOR_UI_TEST</c>
/// is 1. The edges to trace are a square drawing the check makes itself.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiTraceTest
{
    private static void TraceOn(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
        settings.Snapping_Trace = true;
    }

    private static Geometry<Point> Square(MapUiHost host, double left, double top, double right, double bottom)
    {
        var ring = new[] { new WpfPoint(left, top), new WpfPoint(right, top), new WpfPoint(right, bottom), new WpfPoint(left, bottom) }.Select(host.ToMap).ToList();

        return Geometry<Point>.Create(new List<Geometry<Point>> { Geometry<Point>.CreatePolygonRing(ring, SridHelper.WebMercator) }, GeometryType.Polygon, SridHelper.WebMercator);
    }

    private static void AssertNear(MapUiHost host, WpfPoint expectedOnMap, Point actual, double pixels = 0.5)
    {
        var expected = host.ToMap(expectedOnMap);
        var tolerance = host.MapLength(pixels);

        Assert.True(
            Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance,
            $"expected ({expected.X:0.00} {expected.Y:0.00}), was ({actual.X:0.00} {actual.Y:0.00}), tolerance {tolerance:0.00}");
    }

    private static void AssertWay(MapUiHost host, IReadOnlyList<Point>? way, params WpfPoint[] expected)
    {
        Assert.NotNull(way);
        Assert.Equal(expected.Length, way!.Count);

        for (int i = 0; i < expected.Length; i++)
            AssertNear(host, expected[i], way[i]);
    }

    /// <summary>A square drawing to trace; snapping on with the drawings checked; the pointer moved so the edges are read.</summary>
    private static void AddSquareToTrace(MapUiHost host, double left, double top, double right, double bottom)
    {
        host.ViewModel.SketchBar.Snapping.IsEnabled = true;
        host.ViewModel.SketchBar.Snapping.IsDrawingsChecked = true;

        host.ViewModel.AddDrawingItem(Square(host, left, top, right, bottom), "parcel");

        host.Pump(300);
    }

    private static void ReadEdges(MapUiHost host)
    {
        // the edges are read in the background from the first mouse move
        host.MoveTo(new WpfPoint(120, 120));
        host.Pump(200);
        host.MoveTo(new WpfPoint(130, 130));
        host.Pump(800);
    }

    [Fact]
    public void ANewLine_TracesRoundASquare_TabTakesTheOtherWay_BackspaceTakesTheStretchBack_AndTSwitchesItOff()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            AddSquareToTrace(host, 300, 150, 600, 400);

            var drawing = host.ViewModel.GetDrawingAsync(DrawMode.Polyline);

            host.Pump(200);

            ReadEdges(host);

            // the first point on the top edge, then the pointer on the right edge: past the near corner
            host.Click(new WpfPoint(450, 150));

            host.MoveTo(new WpfPoint(600, 275));
            host.Pump(300);

            AssertWay(host, host.Map.TraceWayOnMap, new WpfPoint(450, 150), new WpfPoint(600, 150), new WpfPoint(600, 275));

            Assert.True(host.Map.TraceMarksOnMap!.IsShown);
            Assert.Contains(IRI.Maptor.Presentation.Core.Localization.LocalizationManager.GetLocalizedNumberString(2), host.Map.TraceMarksOnMap.Text);

            host.Snapshot("trace-preview");

            // Tab: round the other side; Tab again: back
            host.Press(Key.Tab);
            host.Pump(200);

            AssertWay(host, host.Map.TraceWayOnMap,
                new WpfPoint(450, 150), new WpfPoint(300, 150), new WpfPoint(300, 400), new WpfPoint(600, 400), new WpfPoint(600, 275));

            host.Snapshot("trace-other-way");

            host.Press(Key.Tab);
            host.Pump(200);

            Assert.Equal(3, host.Map.TraceWayOnMap!.Count);

            // a click places the corner and the end
            host.Click(new WpfPoint(600, 275));

            Assert.Null(host.Map.TraceWayOnMap);

            host.Snapshot("trace-placed");

            // Backspace: the whole stretch goes, the first point stays
            host.MoveTo(new WpfPoint(620, 290));
            host.Press(Key.Back);
            host.Pump(200);

            Assert.False(drawing.IsCompleted);

            // T: off, a click would draw straight; T again: on
            host.Press(Key.T);
            host.MoveTo(new WpfPoint(600, 275));
            host.Pump(300);

            Assert.False(host.ViewModel.MapSettings.Snapping_Trace);
            Assert.Null(host.Map.TraceWayOnMap);
            Assert.False(host.Map.TraceMarksOnMap.IsShown);

            host.Press(Key.T);
            host.MoveTo(new WpfPoint(601, 276));
            host.MoveTo(new WpfPoint(600, 275));
            host.Pump(300);

            Assert.True(host.ViewModel.MapSettings.Snapping_Trace);
            Assert.Equal(3, host.Map.TraceWayOnMap!.Count);

            // the other way this time, and Enter
            host.Press(Key.Tab);
            host.Pump(200);
            host.Click(new WpfPoint(600, 275));

            host.Press(Key.Enter);

            var line = host.Await(drawing, "Enter did not finish the line").Result;

            // without the stretch Backspace took back: the first point and the five of the other way
            Assert.Equal(5, line.Points.Count);
            AssertNear(host, new WpfPoint(450, 150), line.Points[0]);
            AssertNear(host, new WpfPoint(300, 150), line.Points[1]);
            AssertNear(host, new WpfPoint(300, 400), line.Points[2]);
            AssertNear(host, new WpfPoint(600, 400), line.Points[3]);
            AssertNear(host, new WpfPoint(600, 275), line.Points[4]);
        }, TraceOn);
    }

    [Fact]
    public void AHoleDrawnInAnEdit_TracesAlongASquareDrawing_AndBackspaceTakesTheStretchBack()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            AddSquareToTrace(host, 300, 200, 500, 350);

            EditMenuDefaults.Session.Clear();

            var editing = host.ViewModel.EditAsync(Square(host, 150, 100, 650, 450), null, new GeometryEditSubject("parcels", null));

            host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");

            host.Pump(300);

            var layer = host.Map.CurrentEditingLayer!;

            layer.AddHoleCommand.Execute(null);
            host.Pump(300);

            Assert.Equal(EditSketchKind.AddHole, host.Map.EditSketchOnMap);

            ReadEdges(host);

            host.Click(new WpfPoint(300, 200));

            // to the right edge of the square: past its top right corner
            host.MoveTo(new WpfPoint(500, 300));
            host.Pump(300);

            AssertWay(host, host.Map.TraceWayOnMap, new WpfPoint(300, 200), new WpfPoint(500, 200), new WpfPoint(500, 300));

            host.Snapshot("trace-hole-preview");

            host.Click(new WpfPoint(500, 300));

            Assert.Equal(3, host.Map.EditSketchPoints.Count);

            // Backspace: the stretch goes whole
            host.Press(Key.Back);
            host.Pump(200);

            Assert.Single(host.Map.EditSketchPoints);

            host.MoveTo(new WpfPoint(502, 302));
            host.Click(new WpfPoint(500, 300));

            Assert.Equal(3, host.Map.EditSketchPoints.Count);

            // on to the left edge (away from its corners, which a snap would take): past the two bottom corners, the
            // shorter way
            host.MoveTo(new WpfPoint(300, 300));
            host.Pump(300);

            AssertWay(host, host.Map.TraceWayOnMap, new WpfPoint(500, 300), new WpfPoint(500, 350), new WpfPoint(300, 350), new WpfPoint(300, 300));

            host.Click(new WpfPoint(300, 300));

            Assert.Equal(6, host.Map.EditSketchPoints.Count);

            // on its first point: closed, the hole is the square
            host.Click(new WpfPoint(301, 201));
            host.Pump(400);

            Assert.Null(host.Map.EditSketchOnMap);

            var polygon = layer.GetLastGeometry();

            Assert.Equal(2, polygon.Geometries!.Count);

            var hole = polygon.Geometries[1].Points;

            var pixel = host.MapLength(1);

            var area = Math.Abs(Enumerable.Range(0, hole.Count).Sum(i => hole[i].X * hole[(i + 1) % hole.Count].Y - hole[(i + 1) % hole.Count].X * hole[i].Y) / 2) / (pixel * pixel);

            Assert.InRange(area, 200 * 150 * 0.99, 200 * 150 * 1.01);

            host.Snapshot("trace-hole-done");

            layer.CancelEditingCommand.Execute(null);

            host.Await(editing, "the edit was not cancelled");
        }, TraceOn);
    }
}
