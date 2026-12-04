using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The geometry details window, below its controls: which polygon, ring and points the coordinate grid shows, what its
/// delete buttons delete, and that reading the geometry leaves the edited one as it is. Synthetic Web Mercator
/// geometries.
/// </summary>
[Collection(WpfCollection.Name)]
public class GeometryEditorViewModelTest
{
    private static Geometry<Point> Ring(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Polygon(params Geometry<Point>[] rings)
        => Geometry<Point>.Create(rings.ToList(), GeometryType.Polygon, SridHelper.WebMercator);

    private static Geometry<Point> MultiPolygon(params Geometry<Point>[] polygons)
        => Geometry<Point>.Create(polygons.ToList(), GeometryType.MultiPolygon, SridHelper.WebMercator);

    // a small polygon first and a larger one with a hole second: sorted by area they would change places
    private static Geometry<Point> SmallThenLargeWithHole() => MultiPolygon(
        Polygon(Ring((0, 0), (10, 0), (10, 10), (0, 10))),
        Polygon(
            Ring((100, 0), (300, 0), (300, 200), (100, 200)),
            Ring((150, 50), (150, 100), (200, 100), (200, 50))));

    private static EditableFeatureLayer Edit(Geometry<Point> geometry)
        => new("edit", geometry, Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true));

    private static (double, double)[] Rows(GeometryEditorViewModel editor) => editor.Points.Select(p => (p.X, p.Y)).ToArray();

    private static int[] RingSizes(Geometry<Point> polygon) => polygon.Geometries.Select(r => r.Points.Count).ToArray();

    // ---- a multipolygon: polygons, and the rings of the current one ----

    [Fact]
    public void AMultiPolygon_OpensOnItsFirstPolygon_AndCanGoToTheNext() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        Assert.Equal(0, editor.CurrentPolygonIndex);
        Assert.Equal(2, editor.TotalPolygonCount);
        Assert.True(editor.IsNextPolygonAvailable);
        Assert.False(editor.IsPreviousPolygonAvailable);

        // the one ring of the first polygon, in the layer's order
        Assert.Equal(1, editor.TotalPartCount);
        Assert.Equal(new[] { (0d, 0d), (10d, 0d), (10d, 10d), (0d, 10d) }, Rows(editor));

        editor.GoToNextPolygonCommand.Execute(null);

        Assert.Equal(1, editor.CurrentPolygonIndex);
        Assert.Equal(2, editor.TotalPartCount);
        Assert.Equal(new[] { (100d, 0d), (300d, 0d), (300d, 200d), (100d, 200d) }, Rows(editor));

        editor.GoToNextPartCommand.Execute(null);

        Assert.Equal(new[] { (150d, 50d), (150d, 100d), (200d, 100d), (200d, 50d) }, Rows(editor));
    });

    [Fact]
    public void AVertexSelectedOnTheMap_ShowsItsPolygonAndRing() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        // the eleventh vertex over all parts: the third one of the hole of the second polygon
        var vertex = layer.GetVertices().Items[10];

        // what the map calls when a vertex is selected on it (internal to the library)
        typeof(GeometryEditorViewModel)
            .GetMethod("UpdateSelectedPoint", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, new object[] { vertex, 10 });

        Assert.Equal(1, editor.CurrentPolygonIndex);
        Assert.Equal(1, editor.CurrentPartIndex);
        Assert.Same(vertex, editor.SelectedPoint);
        Assert.Equal(2, editor.CurrentPointIndex);
    });

    [Fact]
    public void DeletePart_InAMultiPolygon_DeletesTheRingOfTheCurrentPolygon() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        editor.GoToNextPolygonCommand.Execute(null);
        editor.GoToNextPartCommand.Execute(null);

        // the hole of the second polygon: ring 1 there. (Polygon 1 of the geometry is that whole polygon.)
        editor.DeletePartCommand.Execute(editor.CurrentPart);

        var polygons = layer.GetCurrentGeometry().Geometries;

        Assert.Equal(2, polygons.Count);
        Assert.Equal(new[] { 4 }, RingSizes(polygons[0]));
        Assert.Equal(new[] { 4 }, RingSizes(polygons[1]));

        Assert.Equal(1, editor.CurrentPolygonIndex);
        Assert.Equal(new[] { (100d, 0d), (300d, 0d), (300d, 200d), (100d, 200d) }, Rows(editor));
    });

    [Fact]
    public void DeletePolygon_DeletesTheCurrentPolygon() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        editor.DeletePolygonCommand.Execute(editor.CurrentPolygon);

        var polygons = layer.GetCurrentGeometry().Geometries;

        Assert.Single(polygons);
        Assert.Equal(new[] { 4, 4 }, RingSizes(polygons[0]));

        // the polygon that took its place is shown
        Assert.Equal(0, editor.CurrentPolygonIndex);
        Assert.Equal(1, editor.TotalPolygonCount);
        Assert.Equal(new[] { (100d, 0d), (300d, 0d), (300d, 200d), (100d, 200d) }, Rows(editor));
    });

    [Fact]
    public void AddPart_InAMultiPolygon_AddsARingToTheCurrentPolygon() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        // the new ring starts at what the coordinate boxes hold: those of the selected point
        editor.SelectedPoint = editor.Points[2];

        editor.AddPartCommand.Execute(null);

        var polygons = layer.GetCurrentGeometry().Geometries;

        Assert.Equal(new[] { 4, 1 }, RingSizes(polygons[0]));
        Assert.Equal(new[] { 4, 4 }, RingSizes(polygons[1]));
        Assert.Equal(1, editor.CurrentPartIndex);
    });

    [Fact]
    public void ALineString_HasNoPolygonIndex() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var line = Geometry<Point>.Create(new List<Point> { new(0, 0), new(10, 0), new(20, 5) }, GeometryType.LineString, SridHelper.WebMercator);

        using var layer = Edit(line);

        var editor = new GeometryEditorViewModel(layer);

        Assert.Null(editor.CurrentPolygonIndex);
        Assert.Equal(3, editor.TotalPointCount);
    });

    // ---- the order of a ring's points while it is edited ----

    [Fact]
    public void ReadingTheGeometry_LeavesAClockwiseRingAsItIs_UntilTheEditIsFinished() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        // clockwise: the outer ring is turned when it is saved
        var clockwise = new[] { (0d, 0d), (0d, 100d), (100d, 100d), (100d, 0d) };

        using var layer = Edit(Polygon(Ring(clockwise)));

        var editor = new GeometryEditorViewModel(layer);

        var fixedCopy = layer.GetFinalFixedGeometry();

        Assert.False(SpatialUtility.IsClockwise(fixedCopy.Geometries[0].Points));

        // the edited geometry, its vertices and the grid's rows are still in the order they were drawn in
        Assert.Equal(clockwise, layer.GetCurrentGeometry().Geometries[0].Points.Select(p => (p.X, p.Y)));
        Assert.Equal(clockwise, layer.GetVertices().Items.Select(p => (p.X, p.Y)));
        Assert.Equal(clockwise, Rows(editor));

        Geometry<Point>? finished = null;

        layer.RequestFinishEditing = g => finished = g;

        layer.FinishEditing();

        Assert.NotNull(finished);
        Assert.False(SpatialUtility.IsClockwise(finished!.Geometries[0].Points));
    });

    // ---- typed coordinates ----

    [Fact]
    public void Apply_InUtm_UsesTheSelectedZone_NotThePointsOwn() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        // longitude 44 is in zone 38; the selected zone is 39
        var start = MapProjects.GeodeticWgs84ToWebMercator(new Point(44, 35));
        var end = MapProjects.GeodeticWgs84ToWebMercator(new Point(44.1, 35));

        var line = Geometry<Point>.Create(new List<Point> { start, end }, GeometryType.LineString, SridHelper.WebMercator);

        using var layer = Edit(line);

        var srs = new CoordinateEditorSrsViewModel { SelectedSrsType = CoordinateDisplayMode.UTM, UtmZone = 39, XYPrecision = 3 };

        var vertex = layer.GetVertices().Items[0];

        var (x, y) = (vertex.X, vertex.Y);

        var model = new CurrentPointEditorModel { SrsViewModel = srs, CurrentPoint = vertex };

        // nothing typed: applying what the boxes show must leave the point where it is
        Assert.True(model.ApplyChanges());

        // within the accuracy of UTM seven degrees from the zone's central meridian (under a metre); read in the
        // point's own zone the same numbers are hundreds of kilometres away
        Assert.InRange(vertex.X, x - 5, x + 5);
        Assert.InRange(vertex.Y, y - 5, y + 5);
    });

    [Fact]
    public void ATypedCoordinate_IsOneStepOfUndo() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20), (12, 21)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[1];

        var before = (editor.Points[1].X, editor.Points[1].Y);

        editor.CurrentPointEditor!.CoordinateX = "11.5";
        editor.CurrentPointEditor.CoordinateY = "20.5";

        Assert.False(layer.CanUndo);

        editor.ApplyCurrentPointChangesCommand.Execute(null);

        var moved = MapProjects.GeodeticWgs84ToWebMercator(new Point(11.5, 20.5));

        Assert.InRange(layer.GetCurrentGeometry().Points[1].X, moved.X - 0.01, moved.X + 0.01);
        Assert.True(layer.CanUndo);

        Assert.True(layer.TryUndo());

        Assert.Equal(before, (layer.GetCurrentGeometry().Points[1].X, layer.GetCurrentGeometry().Points[1].Y));
    });

    // the close button of the details: whoever shows them is asked to close them, and the edit goes on
    [Fact]
    public void TheCloseButton_AsksToCloseTheDetails_AndLeavesTheEdit() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20), (12, 21)));

        var details = Details(layer);

        var asked = 0;

        details.RequestClose += () => asked++;

        var finished = false;

        layer.RequestFinishEditing = _ => finished = true;
        layer.RequestCancelEditing = _ => finished = true;

        details.CloseCommand.Execute(null);

        Assert.Equal(1, asked);
        Assert.False(finished);
    });

    // ---- X and Y typed in the cells of the grid ----

    [Fact]
    public void ATypedCell_MovesOneCoordinate_AsOneStepOfUndo() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20), (12, 21)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SrsViewModel.SelectedSrsType = CoordinateDisplayMode.GeodeticDecimal;

        var before = (layer.GetCurrentGeometry().Points[1].X, layer.GetCurrentGeometry().Points[1].Y);

        Assert.True(editor.TrySetCoordinate(editor.Points[1], isX: true, "11.5"));

        var moved = layer.GetCurrentGeometry().Points[1];

        // X moved, Y stayed
        Assert.InRange(moved.X, LonLat(11.5, 20).X - 0.01, LonLat(11.5, 20).X + 0.01);
        Assert.InRange(moved.Y, before.Y - 0.01, before.Y + 0.01);

        Assert.True(layer.TryUndo());

        Assert.Equal(before, (layer.GetCurrentGeometry().Points[1].X, layer.GetCurrentGeometry().Points[1].Y));
        Assert.False(layer.CanUndo);
    });

    [Theory]
    [InlineData("20°30'00\"N")]
    [InlineData("20 30 0")]
    [InlineData("20.5")]
    public void ALatitudeCell_InDms_TakesDegreesMinutesSeconds_OrDecimalDegrees(string typed) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20), (12, 21)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SrsViewModel.SelectedSrsType = CoordinateDisplayMode.GeodeticDms;

        Assert.True(editor.TrySetCoordinate(editor.Points[0], isX: false, typed));

        var moved = layer.GetCurrentGeometry().Points[0];

        Assert.InRange(moved.Y, LonLat(10, 20.5).Y - 0.01, LonLat(10, 20.5).Y + 0.01);
        Assert.InRange(moved.X, LonLat(10, 20.5).X - 0.01, LonLat(10, 20.5).X + 0.01);
    });

    [Theory]
    [InlineData(CoordinateDisplayMode.GeodeticDecimal, true, "abc")]
    [InlineData(CoordinateDisplayMode.GeodeticDecimal, true, "")]
    [InlineData(CoordinateDisplayMode.GeodeticDecimal, true, "190")]
    [InlineData(CoordinateDisplayMode.GeodeticDecimal, false, "-91")]
    [InlineData(CoordinateDisplayMode.UTM, true, "12a")]
    [InlineData(CoordinateDisplayMode.WebMercator, false, "north")]
    public void ACellThatIsNotACoordinate_ChangesNothing(CoordinateDisplayMode system, bool isX, string typed) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20), (12, 21)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SrsViewModel.SelectedSrsType = system;

        var before = (layer.GetCurrentGeometry().Points[1].X, layer.GetCurrentGeometry().Points[1].Y);

        Assert.False(editor.TrySetCoordinate(editor.Points[1], isX, typed));

        Assert.Equal(before, (layer.GetCurrentGeometry().Points[1].X, layer.GetCurrentGeometry().Points[1].Y));
        Assert.False(layer.CanUndo);
    });

    [Fact]
    public void AUtmCell_IsReadInTheSelectedZone() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((51, 35), (51.1, 35), (51.2, 35.1)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SrsViewModel.SelectedSrsType = CoordinateDisplayMode.UTM;
        editor.SrsViewModel.UtmZone = 39;

        var utm = editor.SrsViewModel.ConvertFromWebMercator(new Point(editor.Points[0].X, editor.Points[0].Y));

        // a thousand-separated easting, as the grid shows it, 100 m further east
        Assert.True(editor.TrySetCoordinate(editor.Points[0], isX: true, (utm.X + 100).ToString("#,0.000", System.Globalization.CultureInfo.InvariantCulture)));

        var after = editor.SrsViewModel.ConvertFromWebMercator(new Point(layer.GetCurrentGeometry().Points[0].X, layer.GetCurrentGeometry().Points[0].Y));

        Assert.InRange(after.X, utm.X + 99.99, utm.X + 100.01);
        Assert.InRange(after.Y, utm.Y - 0.01, utm.Y + 0.01);
    });

    // ---- adding and deleting points ----

    private static Point LonLat(double longitude, double latitude) => MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude, latitude));

    private static Geometry<Point> LonLatLine(params (double Lon, double Lat)[] points)
        => Geometry<Point>.Create(points.Select(p => LonLat(p.Lon, p.Lat)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    [Fact]
    public void AddPoint_ToAPartThatIsNotTheLast_KeepsTheVerticesInOrder_AndSelectsIt() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var multiLine = Geometry<Point>.Create(
            new List<Geometry<Point>> { LonLatLine((10, 20), (11, 20)), LonLatLine((10, 30), (11, 30), (12, 30)) },
            GeometryType.MultiLineString,
            SridHelper.WebMercator);

        using var layer = Edit(multiLine);

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[0];

        editor.CurrentPointEditor!.CoordinateX = "12";
        editor.CurrentPointEditor.CoordinateY = "20";

        editor.AddPointCommand.Execute(null);

        var parts = layer.GetCurrentGeometry().Geometries;

        Assert.Equal(new[] { 3, 3 }, parts.Select(p => p.Points.Count));

        // the third vertex over all parts, before those of the second part; and the one selected on the map
        var added = editor.Points[2];

        Assert.Same(added, layer.GetVertices().Items[2]);
        Assert.Equal(2, layer.GetVertices().FindSelectedLocatableIndex());

        // selected in the grid (which brings the selected row into view)
        Assert.Same(added, editor.SelectedPoint);
    });

    [Fact]
    public void WithNoCoordinateInTheBoxes_NothingCanBeAdded() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = null;

        // nothing selected: the boxes are empty
        Assert.False(editor.AddPointCommand.CanExecute(null));
        Assert.False(editor.AddPartCommand.CanExecute(null));

        editor.AddPartCommand.Execute(null);

        Assert.Equal(GeometryType.LineString, layer.GetCurrentGeometry().Type);

        editor.SelectedPoint = editor.Points[0];

        Assert.True(editor.AddPartCommand.CanExecute(null));
    });

    [Fact]
    public void APointTheLayerWouldNotDelete_CannotBeDeleted() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var triangle = Edit(Polygon(Ring((0, 0), (10, 0), (10, 10))));

        var ofTriangle = new GeometryEditorViewModel(triangle);

        ofTriangle.SelectedPoint = ofTriangle.Points[0];

        Assert.False(ofTriangle.DeleteCurrentPointCommand.CanExecute(null));

        using var square = Edit(Polygon(Ring((0, 0), (10, 0), (10, 10), (0, 10))));

        var ofSquare = new GeometryEditorViewModel(square);

        ofSquare.SelectedPoint = ofSquare.Points[0];

        Assert.True(ofSquare.DeleteCurrentPointCommand.CanExecute(null));
    });

    // ---- a point inserted between two rows ----

    private static Geometry<Point> PlainLine(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    [Fact]
    public void InsertAfter_PutsAPointHalfWayToTheNextRow_AndSelectsIt() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[1];

        editor.InsertPointAfterCommand.Execute(null);

        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 30d), (100d, 60d) }, Rows(editor));
        Assert.Equal(Rows(editor), layer.GetCurrentGeometry().Points.Select(p => (p.X, p.Y)));

        // the new row: selected in the grid and on the map, its coordinates in the boxes
        Assert.Equal(2, editor.CurrentPointIndex);
        Assert.Equal(2, layer.GetVertices().FindSelectedLocatableIndex());
        Assert.Same(editor.SelectedPoint, editor.CurrentPointEditor!.CurrentPoint);

        // one step of undo
        Assert.True(layer.TryUndo());
        Assert.Equal(3, layer.GetCurrentGeometry().Points.Count);
    });

    [Fact]
    public void InsertBefore_PutsAPointHalfWayFromThePreviousRow() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[1];

        editor.InsertPointBeforeCommand.Execute(null);

        Assert.Equal(new[] { (0d, 0d), (50d, 0d), (100d, 0d), (100d, 60d) }, Rows(editor));
        Assert.Equal(1, editor.CurrentPointIndex);
    });

    [Fact]
    public void ALine_GetsLonger_BeforeItsFirstRow_AndAfterItsLast() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = null;

        // nothing selected
        Assert.False(editor.InsertPointAfterCommand.CanExecute(null));
        Assert.False(editor.InsertPointBeforeCommand.CanExecute(null));

        // after the last row: as far beyond it as the row before it, in the same direction
        editor.SelectedPoint = editor.Points[2];

        Assert.True(editor.InsertPointAfterCommand.CanExecute(null));

        editor.InsertPointAfterCommand.Execute(null);

        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 60d), (100d, 120d) }, Rows(editor));
        Assert.Equal(Rows(editor), layer.GetCurrentGeometry().Points.Select(p => (p.X, p.Y)));
        Assert.Equal(3, editor.CurrentPointIndex);
        Assert.Equal(3, layer.GetVertices().FindSelectedLocatableIndex());

        // before the first row
        editor.SelectedPoint = editor.Points[0];

        Assert.True(editor.InsertPointBeforeCommand.CanExecute(null));

        editor.InsertPointBeforeCommand.Execute(null);

        Assert.Equal(new[] { (-100d, 0d), (0d, 0d), (100d, 0d), (100d, 60d), (100d, 120d) }, Rows(editor));
        Assert.Equal(Rows(editor), layer.GetCurrentGeometry().Points.Select(p => (p.X, p.Y)));
        Assert.Equal(0, editor.CurrentPointIndex);
        Assert.Equal(0, layer.GetVertices().FindSelectedLocatableIndex());

        // each one step of undo
        Assert.True(layer.TryUndo());
        Assert.True(layer.TryUndo());
        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 60d) }, layer.GetCurrentGeometry().Points.Select(p => (p.X, p.Y)));
    });

    [Fact]
    public void ALineEnd_WithNoDirection_IsNotExtended() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 0)));

        Assert.Null(layer.ExtendLineAt(layer.GetVertices().Items[2]));

        // not an end
        Assert.Null(layer.ExtendLineAt(layer.GetVertices().Items[1]));

        Assert.Equal(3, layer.GetCurrentGeometry().Points.Count);
        Assert.False(layer.CanUndo);
    });

    [Fact]
    public void ARing_GoesRound_AfterItsLastRowIsTheEdgeBackToTheFirst() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(Polygon(Ring((0, 0), (100, 0), (100, 100), (0, 100))));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[3];

        editor.InsertPointAfterCommand.Execute(null);

        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 100d), (0d, 100d), (0d, 50d) }, Rows(editor));
        Assert.Equal(4, editor.CurrentPointIndex);

        // and before its first row: the same closing edge, now from the new last row
        editor.SelectedPoint = editor.Points[0];

        editor.InsertPointBeforeCommand.Execute(null);

        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 100d), (0d, 100d), (0d, 50d), (0d, 25d) }, Rows(editor));
    });

    [Fact]
    public void InsertAfter_InTheHoleOfTheSecondPolygon_GoesIntoThatRing() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        editor.GoToNextPolygonCommand.Execute(null);
        editor.GoToNextPartCommand.Execute(null);

        editor.SelectedPoint = editor.Points[0];

        editor.InsertPointAfterCommand.Execute(null);

        var polygons = layer.GetCurrentGeometry().Geometries;

        Assert.Equal(new[] { 4 }, RingSizes(polygons[0]));
        Assert.Equal(new[] { 4, 5 }, RingSizes(polygons[1]));

        // still on that polygon and ring, the new row selected
        Assert.Equal(1, editor.CurrentPolygonIndex);
        Assert.Equal(1, editor.CurrentPartIndex);
        Assert.Equal((150d, 75d), (editor.SelectedPoint!.X, editor.SelectedPoint.Y));
        Assert.Equal(1, editor.CurrentPointIndex);
    });

    // ---- the rows: every point of the part, no pages ----

    [Fact]
    public void TheRows_AreAllThePointsOfThePart_AndFirstLastNextPreviousWalkThem() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine(Enumerable.Range(0, 500).Select(i => ((double)i, 0d)).ToArray()));

        var editor = new GeometryEditorViewModel(layer);

        Assert.Equal(500, editor.Points.Count);
        Assert.Equal(500, editor.TotalPointCount);

        // the editor opens on the vertex that is selected on the map (the first one, for a geometry just opened)
        Assert.Equal(0, editor.CurrentPointIndex);

        editor.SelectedPoint = null;

        // nothing selected: "next" is the first point, and there is no previous
        Assert.True(editor.GoToNextPointCommand.CanExecute(null));
        Assert.False(editor.GoToPreviousPointCommand.CanExecute(null));

        editor.GoToNextPointCommand.Execute(null);

        Assert.Equal(0, editor.CurrentPointIndex);
        Assert.False(editor.GoToFirstPointCommand.CanExecute(null));

        editor.GoToLastPointCommand.Execute(null);

        Assert.Equal(499, editor.CurrentPointIndex);
        Assert.Equal(499, layer.GetVertices().FindSelectedLocatableIndex());
        Assert.False(editor.GoToLastPointCommand.CanExecute(null));
        Assert.False(editor.GoToNextPointCommand.CanExecute(null));

        editor.GoToPreviousPointCommand.Execute(null);

        Assert.Equal(498, editor.CurrentPointIndex);

        editor.GoToFirstPointCommand.Execute(null);

        Assert.Equal(0, editor.CurrentPointIndex);
    });

    [Fact]
    public void AMovedPoint_AsksTheRowsToShowTheirValuesAgain() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        var before = editor.RowsVersion;

        // as a drag on the map does
        editor.Points[1].MoveTo(90, 10);

        Assert.True(editor.RowsVersion > before);

        before = editor.RowsVersion;

        editor.UseDecimalDegreesForAngles = !editor.UseDecimalDegreesForAngles;

        Assert.True(editor.RowsVersion > before);
    });

    [Fact]
    public void TheEditor_OpensOnTheVertexSelectedOnTheMap() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        layer.GetVertices().SelectLocatable(layer.GetVertices().Items[2]);

        var editor = new GeometryEditorViewModel(layer);

        Assert.Equal(2, editor.CurrentPointIndex);
    });

    [Fact]
    public void TheGrid_MakesOnlyTheRowsInView_OfAPartOfFiveThousandPoints() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        // what the view reads from the application, as every view of the library does; taken out again at the end
        var resources = System.Windows.Application.Current.Resources;

        var converters = new System.Windows.ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Converters.xaml")
        };

        var styles = new System.Windows.ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.All.xaml")
        };

        var hadLocalization = resources.Contains("Localization");

        if (!hadLocalization)
            resources["Localization"] = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        resources.MergedDictionaries.Add(converters);
        resources.MergedDictionaries.Add(styles);

        try
        {
            using var layer = Edit(PlainLine(Enumerable.Range(0, 5000).Select(i => ((double)i, 0d)).ToArray()));

            var editor = new GeometryEditorViewModel(layer);

            var view = new IRI.Maptor.Presentation.Wpf.Controls.GeometryEditorView { DataContext = editor };

            // as in the details window: what is left of the window
            view.Measure(new System.Windows.Size(760, 500));
            view.Arrange(new System.Windows.Rect(0, 0, 760, 500));
            view.UpdateLayout();

            var rows = Descendants<System.Windows.Controls.DataGridRow>(view).ToList();

            Assert.InRange(rows.Count, 5, 40);

            // the first row shows its number
            var firstRow = rows.First(r => ReferenceEquals(r.Item, editor.Points[0]));

            Assert.Contains(Descendants<System.Windows.Controls.TextBlock>(firstRow), t => t.Text == "1");

            // the counter under the grid says which point of how many, and the list beside it has the one part
            var texts = Descendants<System.Windows.Controls.TextBlock>(view).Select(t => t.Text).ToList();

            Assert.Contains(texts, t => t.Contains("1") && t.Contains("5000") && t.Any(char.IsLetter));

            var list = Descendants<System.Windows.Controls.ListBox>(view).Single(l => l.Name == "partList");

            Assert.Equal(1, list.Items.Count);
            Assert.Same(editor.PartNodes[0], list.SelectedItem);
            Assert.Contains(Descendants<System.Windows.Controls.TextBlock>(list), t => t.Text.Contains("1") && t.Text.Any(char.IsLetter));

            // and the whole pane under the map: the strip says the length, and the grid has the height that is
            // left, not all the rows
            var pane = new IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane
            {
                DataContext = new GeometryDetailsViewModel(layer, DispatchProxy.Create<IDialogService, AddDataFromFileTest.DialogRecorder>(),
                                                           new IRI.Maptor.Presentation.Wpf.Models.GeometryEditSubject("Roads", "7"))
            };

            pane.Measure(new System.Windows.Size(1100, 560));
            pane.Arrange(new System.Windows.Rect(0, 0, 1100, 560));
            pane.UpdateLayout();

            // not in a map, it takes its own height
            Assert.Equal(IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane.DefaultHeight, pane.Height);
            Assert.InRange(Descendants<System.Windows.Controls.DataGridRow>(pane).Count(), 1, 40);
            Assert.Contains(Descendants<System.Windows.Controls.TextBlock>(pane), t => t.Text == Details(layer).LengthLabel && t.Text.Length > 0);

            // what is edited comes first in the header: the layer's name and the feature's ID
            Assert.Contains(Descendants<System.Windows.Controls.TextBlock>(pane), t => t.Text == "Roads" && IsShown(t));
            Assert.Contains(Descendants<System.Windows.Controls.TextBlock>(pane), t => t.Text == "#7" && IsShown(t));

            // a sketch names nothing: neither shows
            var sketchPane = new IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane { DataContext = Details(layer) };

            sketchPane.Measure(new System.Windows.Size(1100, 400));
            sketchPane.Arrange(new System.Windows.Rect(0, 0, 1100, 400));
            sketchPane.UpdateLayout();

            Assert.DoesNotContain(Descendants<System.Windows.Controls.TextBlock>(sketchPane), t => System.Text.RegularExpressions.Regex.IsMatch(t.Text, @"^#\d+$") && IsShown(t));

            // shown while it has details, hidden without; its keys are its own (the map's Enter, Delete and Esc leave
            // its grid alone); in a window of its own it has no resize edge, no close button and no height of its own
            Assert.Equal(System.Windows.Visibility.Visible, pane.Visibility);
            Assert.True(IRI.Maptor.Presentation.Wpf.Helpers.MapKeyScope.GetIsOwnScope(Descendants<System.Windows.Controls.DataGrid>(pane).Single(g => g.Name == "dataGrid")));

            var empty = new IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane();

            Assert.Equal(System.Windows.Visibility.Collapsed, empty.Visibility);

            var inWindow = new IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane { DataContext = Details(layer), IsDocked = false };

            inWindow.Measure(new System.Windows.Size(1100, 400));
            inWindow.Arrange(new System.Windows.Rect(0, 0, 1100, 400));
            inWindow.UpdateLayout();

            Assert.True(double.IsNaN(inWindow.Height));
            Assert.Equal(System.Windows.Visibility.Collapsed, Descendants<System.Windows.Controls.Primitives.Thumb>(inWindow).Single(t => t.Name == "resizeThumb").Visibility);
            Assert.DoesNotContain(Descendants<System.Windows.Controls.Button>(inWindow), b => b.IsVisible && b.Command == ((GeometryDetailsViewModel)inWindow.DataContext).CloseCommand);

            // X typed in its cell: the box opens with the value shown, a new value moves the point, a value that is not
            // a coordinate keeps the cell open; the columns worked out from the points cannot be typed in
            using (var small = Edit(LonLatLine((10, 20), (11, 20), (12, 21))))
            {
                var smallDetails = Details(small);

                smallDetails.GeometryEditor.SrsViewModel.SelectedSrsType = CoordinateDisplayMode.GeodeticDecimal;

                var smallPane = new IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane { DataContext = smallDetails };

                smallPane.Measure(new System.Windows.Size(1100, 300));
                smallPane.Arrange(new System.Windows.Rect(0, 0, 1100, 300));
                smallPane.UpdateLayout();

                var grid = Descendants<System.Windows.Controls.DataGrid>(smallPane).Single(g => g.Name == "dataGrid");

                Assert.All(grid.Columns.Where((c, i) => i != 1 && i != 2), c => Assert.True(c.IsReadOnly));
                Assert.Empty(Descendants<System.Windows.Controls.TextBox>(smallPane));

                var row = smallDetails.GeometryEditor.Points[1];

                grid.SelectedItem = row;
                grid.CurrentCell = new System.Windows.Controls.DataGridCellInfo(row, grid.Columns[1]);

                Assert.True(grid.BeginEdit());
                smallPane.UpdateLayout();

                var box = Descendants<System.Windows.Controls.TextBox>(grid).Single();

                Assert.StartsWith("11", box.Text);

                box.Text = "11.5";

                Assert.True(grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true));
                Assert.InRange(small.GetCurrentGeometry().Points[1].X, LonLat(11.5, 20).X - 0.01, LonLat(11.5, 20).X + 0.01);
                Assert.True(small.CanUndo);

                grid.CurrentCell = new System.Windows.Controls.DataGridCellInfo(row, grid.Columns[2]);

                Assert.True(grid.BeginEdit());
                smallPane.UpdateLayout();

                box = Descendants<System.Windows.Controls.TextBox>(grid).Single();
                box.Text = "north";

                Assert.False(grid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true));
                Assert.InRange(small.GetCurrentGeometry().Points[1].Y, LonLat(11.5, 20).Y - 0.01, LonLat(11.5, 20).Y + 0.01);

                Assert.True(grid.CancelEdit(System.Windows.Controls.DataGridEditingUnit.Cell));
            }

            // a picture of the pane with a made-up multipolygon, when a folder is given for pictures
            if (Environment.GetEnvironmentVariable("MAPTOR_UI_TEST_SHOTS") is { Length: > 0 } folder)
            {
                using var sample = Edit(SmallThenLargeWithHole());

                var samplePane = new IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane
                {
                    DataContext = new GeometryDetailsViewModel(sample, DispatchProxy.Create<IDialogService, AddDataFromFileTest.DialogRecorder>(),
                                                               new IRI.Maptor.Presentation.Wpf.Models.GeometryEditSubject("Parcels", "1024"))
                };

                const int width = 1100, height = (int)IRI.Maptor.Presentation.Wpf.Controls.GeometryDetailsPane.DefaultHeight;

                var frame = new System.Windows.Controls.Border { Background = Brushes.White, Width = width, Height = height, Child = samplePane };

                frame.Measure(new System.Windows.Size(width, height));
                frame.Arrange(new System.Windows.Rect(0, 0, width, height));
                frame.UpdateLayout();

                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);

                bitmap.Render(frame);

                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();

                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));

                System.IO.Directory.CreateDirectory(folder);

                using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "geometry-details.png"));

                encoder.Save(file);
            }
        }
        finally
        {
            resources.MergedDictionaries.Remove(styles);
            resources.MergedDictionaries.Remove(converters);

            if (!hadLocalization)
                resources.Remove("Localization");
        }
    });

    private static IEnumerable<T> Descendants<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
                yield return match;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    // ---- the summary: length and area ----

    // shown: neither it nor anything it is in is collapsed or hidden (IsVisible needs a window)
    private static bool IsShown(System.Windows.DependencyObject element)
    {
        for (var e = element; e is not null; e = System.Windows.Media.VisualTreeHelper.GetParent(e))
        {
            if (e is System.Windows.UIElement ui && ui.Visibility != System.Windows.Visibility.Visible)
                return false;
        }

        return true;
    }

    private static GeometryDetailsViewModel Details(EditableFeatureLayer layer)
        => new(layer, DispatchProxy.Create<IDialogService, AddDataFromFileTest.DialogRecorder>());

    /// <summary>Lets what was posted to this thread run, until <paramref name="done"/> or two seconds.</summary>
    private static void PumpUntil(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(2);

        while (!done() && DateTime.UtcNow < until)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

            System.Threading.Thread.Sleep(10);
        }
    }

    [Fact]
    public void TheFormatText_IsWorkedOutOnTheThreadThatMovedTheVertex_AlsoWithNoSynchronizationContext() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        // as a caller outside the dispatcher's loop: the wait would end on a pool thread, and a view bound to
        // the collections of the view model then brought the process down
        System.Threading.SynchronizationContext.SetSynchronizationContext(null);

        using var layer = Edit(LonLatLine((10, 50), (11, 50), (12, 50)));

        var details = Details(layer);

        var text = details.StringRepresentation;

        var here = Environment.CurrentManagedThreadId;

        var threads = new List<int>();

        details.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeometryDetailsViewModel.StringRepresentation))
                lock (threads) threads.Add(Environment.CurrentManagedThreadId);
        };

        var far = LonLat(14, 50);

        layer.GetVertices().Items[2].MoveTo(far.X, far.Y);

        // longer than the rest time, with the dispatcher standing still: nothing may be done from another thread
        System.Threading.Thread.Sleep(600);

        lock (threads) Assert.Empty(threads);

        PumpUntil(() => details.StringRepresentation != text);

        Assert.NotEqual(text, details.StringRepresentation);

        lock (threads) Assert.All(threads, thread => Assert.Equal(here, thread));
    });

    [Fact]
    public void ALine_HasALength_ThatFollowsAMovedVertexAtOnce_AndTheFormatTextOnceItRests() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(
            new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));

        using var layer = Edit(LonLatLine((10, 50), (11, 50), (12, 50)));

        var details = Details(layer);

        Assert.False(details.HasArea);
        Assert.Equal(string.Empty, details.AreaLabel);
        Assert.Equal("2D", details.DimensionText);

        var length = details.LengthLabel;

        Assert.EndsWith(" km", length);

        var text = details.StringRepresentation;

        var raised = new List<string?>();

        details.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        // as a drag on the map does
        var vertex = layer.GetVertices().Items[2];

        var far = LonLat(14, 50);

        vertex.MoveTo(far.X, far.Y);

        // the length at once
        Assert.Contains(nameof(GeometryDetailsViewModel.LengthLabel), raised);
        Assert.NotEqual(length, details.LengthLabel);

        // the format text not yet, and then by itself
        Assert.Equal(text, details.StringRepresentation);

        PumpUntil(() => details.StringRepresentation != text);

        Assert.NotEqual(text, details.StringRepresentation);
    });

    [Fact]
    public void APolygon_HasAnAreaAndAPerimeter_WhicheverWayItsRingTurns() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        (double, double)[] square = { (0, 0), (1000, 0), (1000, 1000), (0, 1000) };

        using var one = Edit(Polygon(Ring(square)));
        using var other = Edit(Polygon(Ring(square.Reverse().ToArray())));

        var details = Details(one);

        Assert.True(details.HasArea);
        Assert.NotEqual(string.Empty, details.AreaLabel);
        Assert.NotEqual(string.Empty, details.LengthLabel);
        Assert.DoesNotContain("-", details.AreaLabel);

        Assert.Equal(details.AreaLabel, Details(other).AreaLabel);
        Assert.Equal(details.LengthLabel, Details(other).LengthLabel);
    });

    // ---- the list of polygons, rings and parts ----

    private static string Lines(GeometryEditorViewModel editor)
        => string.Join(" ", editor.PartNodes.Select(n => $"{n.Kind}{n.Number}:{n.PointCount}"));

    [Fact]
    public void TheList_OfAMultiPolygon_IsItsPolygonsEachWithItsRings() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        Assert.Equal("Polygon1:4 OuterRing0:4 Polygon2:8 OuterRing0:4 Hole1:4", Lines(editor));

        Assert.All(editor.PartNodes, n => Assert.True(n.IsValid));
        Assert.Equal(new[] { false, true, false, true, true }, editor.PartNodes.Select(n => n.IsNested));

        // opened on the outer ring of the first polygon
        Assert.Same(editor.PartNodes[1], editor.SelectedPartNode);
    });

    [Fact]
    public void SelectingALine_ShowsItsPoints_AndAVertexPickedOnTheMapSelectsItsLine() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        // the hole of the second polygon
        editor.SelectedPartNode = editor.PartNodes[4];

        Assert.Equal(1, editor.CurrentPolygonIndex);
        Assert.Equal(1, editor.CurrentPartIndex);
        Assert.Equal(4, editor.Points.Count);
        Assert.Same(layer.GetVertices().Items[8], editor.Points[0]);

        // a polygon: its outer ring is shown, and the polygon stays the selected line
        editor.SelectedPartNode = editor.PartNodes[2];

        Assert.Equal(1, editor.CurrentPolygonIndex);
        Assert.Equal(0, editor.CurrentPartIndex);
        Assert.Same(editor.PartNodes[2], editor.SelectedPartNode);

        // a vertex of the first polygon, as picked on the map
        typeof(GeometryEditorViewModel)
            .GetMethod("UpdateSelectedPoint", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, new object?[] { layer.GetVertices().Items[2], 2 });

        Assert.Same(editor.PartNodes[1], editor.SelectedPartNode);

        // and the old buttons' commands move the selection too
        editor.GoToNextPolygonCommand.Execute(null);
        editor.GoToNextPartCommand.Execute(null);

        Assert.Same(editor.PartNodes[4], editor.SelectedPartNode);
    });

    [Fact]
    public void DeleteInTheList_DeletesAHoleOrAPolygon_ButNotAnOuterRingByItself() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPartNode = editor.PartNodes[3];

        Assert.Equal(GeometryPartKind.OuterRing, editor.SelectedPartNode!.Kind);
        Assert.False(editor.DeleteSelectedPartNodeCommand.CanExecute(null));

        editor.SelectedPartNode = editor.PartNodes[4];

        Assert.True(editor.DeleteSelectedPartNodeCommand.CanExecute(null));

        editor.DeleteSelectedPartNodeCommand.Execute(null);

        Assert.Equal("Polygon1:4 OuterRing0:4 Polygon2:4 OuterRing0:4", Lines(editor));
        Assert.NotNull(editor.SelectedPartNode);

        editor.SelectedPartNode = editor.PartNodes[0];

        Assert.True(editor.DeleteSelectedPartNodeCommand.CanExecute(null));

        editor.DeleteSelectedPartNodeCommand.Execute(null);

        Assert.Equal(1, layer.GetCurrentGeometry().Geometries.Count);
        Assert.Equal("Polygon1:4 OuterRing0:4", Lines(editor));

        // the last polygon is not deleted: nothing would be left to edit
        editor.SelectedPartNode = editor.PartNodes[0];

        Assert.False(editor.DeleteSelectedPartNodeCommand.CanExecute(null));
    });

    [Fact]
    public void APointAddedToAPart_ChangesItsCountInTheList_AndKeepsTheLines() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        Assert.Equal("Part1:3", Lines(editor));

        var line = editor.PartNodes[0];

        editor.SelectedPoint = editor.Points[1];
        editor.InsertPointAfterCommand.Execute(null);

        Assert.Same(line, editor.PartNodes[0]);
        Assert.Equal(4, line.PointCount);
        Assert.Same(line, editor.SelectedPartNode);

        // one line cannot be deleted
        Assert.False(editor.DeleteSelectedPartNodeCommand.CanExecute(null));
    });

    // ---- the selected line of the list, on the map ----

    private static System.Windows.Media.PathGeometry HighlightOf(EditableFeatureLayer layer)
        => (System.Windows.Media.PathGeometry)layer.GetHighlightPath().Data;

    [Fact]
    public void TheSelectedLine_IsHighlightedOnTheMap_AndTheBandFollowsAMovedVertex() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        // opened on the outer ring of the first polygon: one ring of four points, closed
        Assert.True(layer.HasHighlight);
        Assert.Single(HighlightOf(layer).Figures);
        Assert.Equal(3, HighlightOf(layer).Figures[0].Segments.Count);
        Assert.True(HighlightOf(layer).Figures[0].IsClosed);

        // the second polygon: both its rings
        editor.SelectedPartNode = editor.PartNodes[2];

        Assert.Equal(2, HighlightOf(layer).Figures.Count);

        // its hole alone
        editor.SelectedPartNode = editor.PartNodes[4];

        Assert.Single(HighlightOf(layer).Figures);

        var start = HighlightOf(layer).Figures[0].StartPoint;

        // the first vertex of the hole, as dragged on the map
        var vertex = editor.Points[0];

        vertex.MoveTo(vertex.X + 5, vertex.Y + 5);

        Assert.NotEqual(start, HighlightOf(layer).Figures[0].StartPoint);

        // the hole is deleted: the band goes to what is selected then, and is never left on a part that is gone
        editor.DeleteSelectedPartNodeCommand.Execute(null);

        Assert.NotNull(editor.SelectedPartNode);
        Assert.Equal(editor.SelectedPartNode!.Kind == GeometryPartKind.Polygon ? 1 : 1, HighlightOf(layer).Figures.Count);

        // the window closes
        Details(layer).OnClosed();

        Assert.False(layer.HasHighlight);
        Assert.Empty(HighlightOf(layer).Figures);
    });

    [Fact]
    public void AGeometryOfOneLine_IsNotHighlighted() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        _ = new GeometryEditorViewModel(layer);

        Assert.False(layer.HasHighlight);
        Assert.Empty(HighlightOf(layer).Figures);
    });

    [Fact]
    public void ALinePickedInTheList_IsAskedIntoView_ButNotOneThatFollowsTheMap() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        var asked = new List<IGeometry>();

        editor.RequestBringIntoView += asked.Add;

        editor.SelectedPartNode = editor.PartNodes[4];

        Assert.Same(layer.GetCurrentGeometry().Geometries[1].Geometries[1], Assert.Single(asked));

        // a polygon: the whole of it
        editor.SelectedPartNode = editor.PartNodes[2];

        Assert.Same(layer.GetCurrentGeometry().Geometries[1], asked[1]);

        // a vertex of the first polygon picked on the map selects its line, and asks nothing of the map
        typeof(GeometryEditorViewModel)
            .GetMethod("UpdateSelectedPoint", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, new object?[] { layer.GetVertices().Items[2], 2 });

        Assert.Same(editor.PartNodes[1], editor.SelectedPartNode);
        Assert.Equal(2, asked.Count);
    });

    // ---- what is said of a geometry that has no parts, or is one polygon ----

    [Fact]
    public void ALine_IsItsOwnOnePart_AndValid() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 20), (11, 20), (12, 21)));

        var editor = new GeometryEditorViewModel(layer);

        Assert.Equal(1, editor.TotalPartCount);
        Assert.Equal(1, editor.CurrentPartNumber);
        Assert.True(editor.CurrentPartIsValid);
        Assert.False(editor.IsRingBase);

        // and cannot be deleted as a part
        Assert.False(editor.DeletePartCommand.CanExecute(editor.CurrentPart));

        var details = new GeometryDetailsViewModel(layer, DispatchProxy.Create<IDialogService, AddDataFromFileTest.DialogRecorder>());

        Assert.Equal(1, details.NumberOfGeometries);
        Assert.Equal(3, details.NumberOfPoints);

        // a point added at the end of the line reaches the summary
        details.GeometryEditor.SelectedPoint = details.GeometryEditor.Points[0];
        details.GeometryEditor.CurrentPointEditor!.CoordinateX = "13";
        details.GeometryEditor.CurrentPointEditor.CoordinateY = "22";

        var raised = new List<string?>();

        details.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        details.GeometryEditor.AddPointCommand.Execute(null);

        Assert.Equal(4, details.NumberOfPoints);
        Assert.Contains(nameof(GeometryDetailsViewModel.NumberOfPoints), raised);
    });

    [Fact]
    public void ASinglePolygon_IsPolygonOneOfOne_AndValid() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(Polygon(Ring((0, 0), (10, 0), (10, 10), (0, 10))));

        var editor = new GeometryEditorViewModel(layer);

        Assert.True(editor.IsRingBase);
        Assert.Null(editor.CurrentPolygonIndex);
        Assert.Equal(1, editor.PolygonNumberForDisplay);
        Assert.Equal(1, editor.PolygonCountForDisplay);
        Assert.True(editor.CurrentPolygonIsValid);
    });

    // ---- Cancel ----

    [Fact]
    public void Cancel_OfAnEdit_CancelsTheEdit() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(Polygon(Ring((0, 0), (10, 0), (10, 10), (0, 10))));

        var cancelled = 0;
        var closed = 0;

        layer.RequestCancelEditing = _ => cancelled++;

        var details = new GeometryDetailsViewModel(layer, DispatchProxy.Create<IDialogService, AddDataFromFileTest.DialogRecorder>());

        details.RequestClose += () => closed++;

        details.CancelEditingCommand.Execute(null);

        Assert.Equal(1, cancelled);
        Assert.Equal(1, closed);
    });

    // ---- undo and redo in the window, part tools ----

    private static Geometry<Point> Square() => Polygon(Ring((0, 0), (10, 0), (10, 10), (0, 10)));

    private static Geometry<Point> Leaf(EditableFeatureLayer layer, int? polygon, int part)
    {
        var geometry = layer.GetCurrentGeometry();

        var owner = polygon is int p ? geometry.Geometries[p] : geometry;

        return owner.Points is not null ? owner : owner.Geometries[part];
    }

    [Fact]
    public void Reverse_TurnsTheRing_KeepsTheSamePointSelected_AndUndoBringsItBack() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(Square());

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPartNode = editor.PartNodes[0];
        editor.SelectedPoint = editor.Points[1];

        Assert.True(editor.Tools.ReverseCommand.CanExecute(null));
        editor.Tools.ReverseCommand.Execute(null);

        Assert.Equal(new[] { (0.0, 10.0), (10.0, 10.0), (10.0, 0.0), (0.0, 0.0) }, Rows(editor));
        Assert.Equal((10.0, 0.0), (editor.SelectedPoint!.X, editor.SelectedPoint.Y));

        Assert.True(editor.UndoCommand.CanExecute(null));
        editor.UndoCommand.Execute(null);
        Assert.Equal(new[] { (0.0, 0.0), (10.0, 0.0), (10.0, 10.0), (0.0, 10.0) }, Rows(editor));

        Assert.True(editor.RedoCommand.CanExecute(null));
        editor.RedoCommand.Execute(null);
        Assert.Equal((0.0, 10.0), Rows(editor)[0]);
    });

    [Fact]
    public void SetFirstPoint_StartsTheRingThere_InTheSameOrder() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(Square());

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[2];

        Assert.True(editor.Tools.SetFirstPointCommand.CanExecute(null));
        editor.Tools.SetFirstPointCommand.Execute(null);

        Assert.Equal(new[] { (10.0, 10.0), (0.0, 10.0), (0.0, 0.0), (10.0, 0.0) }, Rows(editor));
        Assert.Equal(0, editor.CurrentPointIndex);
    });

    [Fact]
    public void DeletingAHole_IsOneStepOfUndo() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPartNode = editor.PartNodes.Single(n => n.Kind == GeometryPartKind.Hole);
        editor.DeleteSelectedPartNodeCommand.Execute(null);

        Assert.Equal(new[] { 4 }, RingSizes(layer.GetCurrentGeometry().Geometries[1]));

        editor.UndoCommand.Execute(null);

        Assert.Equal(new[] { 4, 4 }, RingSizes(layer.GetCurrentGeometry().Geometries[1]));
    });

    [Fact]
    public void RemoveRepeatedPoints_LeavesEachPointOnce() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (0, 0), (10, 0), (10, 0), (20, 5)));

        var editor = new GeometryEditorViewModel(layer);

        Assert.True(editor.Tools.RemoveRepeatedPointsCommand.CanExecute(null));
        editor.Tools.RemoveRepeatedPointsCommand.Execute(null);

        Assert.Equal(new[] { (0.0, 0.0), (10.0, 0.0), (20.0, 5.0) }, Rows(editor));
        Assert.False(editor.Tools.RemoveRepeatedPointsCommand.CanExecute(null));
    });

    [Fact]
    public void WithoutRepeats_OfARing_DropsALastPointThatIsTheFirst()
    {
        var ring = new List<Point> { new(0, 0), new(10, 0), new(10, 10), new(0, 0) };

        Assert.Equal(3, GeometryPartToolsViewModel.WithoutRepeats(ring, isRing: true).Count);
        Assert.Equal(4, GeometryPartToolsViewModel.WithoutRepeats(ring, isRing: false).Count);
    }

    [Fact]
    public void Simplify_LeavesOutPointsCloserThanTheTolerance_AndSaysHowManyAreLeft() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        // at the equator a Web Mercator metre is a metre on the ground
        using var layer = Edit(PlainLine((0, 0), (50, 0.5), (100, 0)));

        var editor = new GeometryEditorViewModel(layer);

        editor.Tools.SimplifyTolerance = 0.1;
        Assert.Equal(3, editor.Tools.SimplifiedPointCount);
        Assert.False(editor.Tools.SimplifyCommand.CanExecute(null));

        editor.Tools.SimplifyTolerance = 1;
        Assert.Equal(2, editor.Tools.SimplifiedPointCount);
        Assert.Equal(3, editor.Tools.CurrentPointCount);

        editor.Tools.SimplifyCommand.Execute(null);
        Assert.Equal(new[] { (0.0, 0.0), (100.0, 0.0) }, Rows(editor));
    });

    [Fact]
    public void Move_ByMetresEastAndNorth_AndRotateClockwise_AboutTheMiddle() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPartNode = editor.PartNodes[0];

        editor.Tools.MoveEast = 10;
        editor.Tools.MoveNorth = 5;
        editor.Tools.MoveCommand.Execute(null);

        var rows = Rows(editor);
        Assert.Equal(10, rows[0].Item1, 6);
        Assert.Equal(5, rows[0].Item2, 6);
        Assert.Equal(110, rows[1].Item1, 6);

        // the boxes are emptied after each move
        Assert.Equal(0, editor.Tools.MoveEast);

        editor.Tools.RotateDegrees = 90;
        editor.Tools.MoveCommand.Execute(null);

        // the west end goes north, about the middle (60, 5)
        rows = Rows(editor);
        Assert.Equal(60, rows[0].Item1, 3);
        Assert.Equal(55, rows[0].Item2, 3);
        Assert.Equal(60, rows[1].Item1, 3);
        Assert.Equal(-45, rows[1].Item2, 3);
    });

    [Fact]
    public void MovingAnOuterRing_TakesItsHolesWithIt() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(SmallThenLargeWithHole());

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPartNode = editor.PartNodes.Single(n => n.Kind == GeometryPartKind.OuterRing && n.PolygonIndex == 1);

        editor.Tools.MoveEast = 1000;
        editor.Tools.MoveCommand.Execute(null);

        Assert.Equal(1100, Leaf(layer, 1, 0).Points[0].X, 0);
        Assert.Equal(1150, Leaf(layer, 1, 1).Points[0].X, 0);

        // the other polygon stays
        Assert.Equal(0, Leaf(layer, 0, 0).Points[0].X);
    });

    // ---- the "+" under a row ----

    [Fact]
    public void InsertAfterARowGiven_PutsAPointAfterThatRow_AndBeyondTheLastPointOfALine() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = null;

        Assert.True(editor.InsertPointAfterCommand.CanExecute(editor.Points[2]));
        Assert.True(editor.InsertPointAfterCommand.CanExecute(editor.Points[1]));

        editor.InsertPointAfterCommand.Execute(editor.Points[1]);

        Assert.Equal(new[] { (0.0, 0.0), (100.0, 0.0), (100.0, 30.0), (100.0, 60.0) }, Rows(editor));
        Assert.Equal(2, editor.CurrentPointIndex);

        // under the last row: the line gets longer
        editor.InsertPointAfterCommand.Execute(editor.Points[3]);

        Assert.Equal(new[] { (0.0, 0.0), (100.0, 0.0), (100.0, 30.0), (100.0, 60.0), (100.0, 90.0) }, Rows(editor));
        Assert.Equal(4, editor.CurrentPointIndex);
    });

    [Fact]
    public void InsertBeforeARowGiven_IsOnlyForTheFirstRowOfALine() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(PlainLine((0, 0), (100, 0), (100, 60)));

        var editor = new GeometryEditorViewModel(layer);

        editor.SelectedPoint = editor.Points[2];

        // above any other row it would be the "+" under the row before it
        Assert.False(editor.InsertPointBeforeCommand.CanExecute(editor.Points[1]));
        Assert.False(editor.InsertPointBeforeCommand.CanExecute(editor.Points[2]));
        Assert.True(editor.InsertPointBeforeCommand.CanExecute(editor.Points[0]));

        // the row given, not the selected one
        editor.InsertPointBeforeCommand.Execute(editor.Points[0]);

        Assert.Equal(new[] { (-100.0, 0.0), (0.0, 0.0), (100.0, 0.0), (100.0, 60.0) }, Rows(editor));
        Assert.Equal(0, editor.CurrentPointIndex);

        // a ring has no first row to go before: its closing edge is under its last row
        using var ring = Edit(Polygon(Ring((0, 0), (100, 0), (100, 100), (0, 100))));

        var ofRing = new GeometryEditorViewModel(ring);

        Assert.False(ofRing.InsertPointBeforeCommand.CanExecute(ofRing.Points[0]));
    });

    // ---- copy the rows ----

    [Fact]
    public void RowsAsText_HasAHeaderAndOneTabbedLinePerPoint() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 50), (11, 50), (12, 51)));

        var editor = new GeometryEditorViewModel(layer);

        var lines = editor.RowsAsText().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(4, lines.Length);
        Assert.All(lines, line => Assert.Equal(3, line.Split('\t').Length));
        Assert.Equal("3", lines[3].Split('\t')[0]);
    });

    // ---- problems ----

    [Fact]
    public void Problems_FindCrossingEdges_AHoleOutside_AndARepeatedPoint()
    {
        var bowTie = GeometryProblemFinder.Find(Polygon(Ring((0, 0), (10, 10), (10, 0), (0, 10))));
        Assert.Contains(bowTie, p => p.Title == Localization("geometryIssue_kind_selfCrossing"));

        var holeOutside = GeometryProblemFinder.Find(Polygon(
            Ring((0, 0), (10, 0), (10, 10), (0, 10)),
            Ring((20, 20), (20, 30), (30, 30), (30, 20))));
        var hole = Assert.Single(holeOutside, p => p.Title == Localization("geometryIssue_kind_holeOutside"));
        Assert.Equal(1, hole.PartIndex);
        Assert.Equal(0, hole.PointIndex);

        var repeated = Assert.Single(GeometryProblemFinder.Find(PlainLine((0, 0), (5, 0), (5, 0), (10, 0))));
        Assert.Equal(2, repeated.PointIndex);

        Assert.Empty(GeometryProblemFinder.Find(Square()));
    }

    private static string Localization(string key) => IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance[key];

    [Fact]
    public void AProblem_ClickedInTheWindow_ShowsItsRingAndPoint() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(Polygon(
            Ring((0, 0), (10, 0), (10, 10), (0, 10)),
            Ring((2, 2), (2, 4), (4, 4), (4, 2)),
            Ring((20, 20), (20, 30), (30, 30), (30, 20))));

        var details = Details(layer);

        Assert.True(details.HasProblems);

        var problem = Assert.Single(details.Problems);

        details.GoToProblemCommand.Execute(problem);

        Assert.Equal(2, details.GeometryEditor.CurrentPartIndex);
        Assert.Equal(0, details.GeometryEditor.CurrentPointIndex);
    });

    // ---- the coordinate system of the format text ----

    [Fact]
    public void TheFormatText_IsWebMercatorAtFirst_AndCanBeWgs84OrUtm_ButKmlIsAlwaysWgs84() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var layer = Edit(LonLatLine((10, 50), (11, 50)));

        var details = Details(layer);

        Assert.Equal(GeometryDetailsViewModel.WebMercatorName, details.SelectedFormatSystem!.Name);
        Assert.Contains(details.FormatSystems, s => s.UtmZone == 32);
        Assert.Contains("1113194", details.StringRepresentation);

        details.SelectedFormatSystem = details.FormatSystems.First(s => s.Name == GeometryDetailsViewModel.Wgs84Name);
        Assert.DoesNotContain("1113194", details.StringRepresentation);
        Assert.StartsWith("LINESTRING", details.StringRepresentation.TrimStart().ToUpperInvariant());

        // the zone of the line (32), and the zone the grid shows coordinates in
        details.GeometryEditor.SrsViewModel.UtmZone = 32;
        details.SelectedFormatSystem = details.FormatSystems.Single(s => s.UtmZone is not null);
        Assert.Equal(32, details.SelectedFormatSystem!.UtmZone);
        Assert.DoesNotContain("1113194", details.StringRepresentation);

        details.SelectedFormat = "KML";
        Assert.False(details.CanChooseFormatSystem);
        Assert.Contains("10", details.StringRepresentation);
    });
}
