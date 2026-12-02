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
}
