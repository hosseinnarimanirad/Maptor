using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Several vertices of an edit selected together and deleted together: a vertex is toggled, a box adds what is in
/// it, the delete is all or none and one step of undo, and a part is never left with too few points. Synthetic Web
/// Mercator shapes, no mouse.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerSelectionTest
{
    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static Geometry<Point> Line(params double[] xy) => Geometry<Point>.Create(Points(xy), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Lines(params Geometry<Point>[] lines) => Geometry<Point>.Create(lines.ToList(), GeometryType.MultiLineString, SridHelper.WebMercator);

    private static Geometry<Point> Ring(params double[] xy) => Geometry<Point>.CreatePolygonRing(Points(xy), SridHelper.WebMercator);

    private static Geometry<Point> Polygon(params Geometry<Point>[] rings) => Geometry<Point>.Create(rings.ToList(), GeometryType.Polygon, SridHelper.WebMercator);

    // a line of six points along x
    private static Geometry<Point> SixPoints => Line(0, 0, 10, 0, 20, 0, 30, 0, 40, 0, 50, 0);

    // a square with a point in the middle of each side, and a square hole
    private static Geometry<Point> EightCorners
        => Polygon(Ring(0, 0, 50, 0, 100, 0, 100, 50, 100, 100, 50, 100, 0, 100, 0, 50), Ring(40, 40, 40, 60, 60, 60, 60, 40));

    private static void Run(Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(body);

    private static EditableFeatureLayer Edit(Geometry<Point> geometry)
    {
        var layer = new EditableFeatureLayer("edit", geometry.Clone(), Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true));

        layer.GetPath(Transform.Identity);

        return layer;
    }

    private static Locateable At(EditableFeatureLayer layer, double x, double y)
        => layer.VertexNear(new Point(x, y), 0.5) ?? throw new InvalidOperationException($"no vertex at ({x},{y})");

    private static string Xs(IReadOnlyList<Point> points) => string.Join(" ", points.Select(p => $"{p.X},{p.Y}"));

    [Fact]
    public void AVertex_IsToggledInAndOutOfTheSelection() => Run(() =>
    {
        var layer = Edit(SixPoints);

        Assert.Equal(0, layer.SelectedVertexCount);

        Assert.True(layer.ToggleSelected(At(layer, 10, 0)));
        Assert.True(layer.ToggleSelected(At(layer, 30, 0)));

        Assert.Equal("10,0 30,0", Xs(layer.GetSelectedPoints()));
        Assert.True(layer.IsInSelection(At(layer, 10, 0)));
        Assert.False(layer.IsInSelection(At(layer, 20, 0)));

        Assert.False(layer.ToggleSelected(At(layer, 10, 0)));

        Assert.Equal("30,0", Xs(layer.GetSelectedPoints()));

        layer.ClearVertexSelection();

        Assert.Equal(0, layer.SelectedVertexCount);

        // nothing near: no vertex
        Assert.Null(layer.VertexNear(new Point(15, 0), 2));
    });

    [Fact]
    public void ABox_AddsTheVerticesInsideIt_OfEveryPart() => Run(() =>
    {
        var layer = Edit(EightCorners);

        layer.ToggleSelected(At(layer, 0, 0));

        // the right side of the outline and the right side of the hole
        var added = layer.SelectVerticesWithin(new BoundingBox(55, -5, 105, 105));

        Assert.Equal(5, added);
        Assert.Equal("0,0 100,0 100,50 100,100 60,60 60,40", Xs(layer.GetSelectedPoints()));

        // again: nothing new
        Assert.Equal(0, layer.SelectVerticesWithin(new BoundingBox(55, -5, 105, 105)));
        Assert.Equal(6, layer.SelectedVertexCount);
    });

    [Fact]
    public void TheSelectedVertices_AreDeletedTogether_AsOneStepOfUndo() => Run(() =>
    {
        var layer = Edit(SixPoints);

        layer.ToggleSelected(At(layer, 30, 0));
        layer.ToggleSelected(At(layer, 0, 0));
        layer.ToggleSelected(At(layer, 10, 0));

        Assert.Equal(VertexDeleteOutcome.Deleted, layer.TryDeleteSelectedVertices());

        Assert.Equal("20,0 40,0 50,0", Xs(layer.GetPartsPoints()[0]));
        Assert.Equal(0, layer.SelectedVertexCount);

        Assert.True(layer.TryUndo());

        Assert.Equal("0,0 10,0 20,0 30,0 40,0 50,0", Xs(layer.GetPartsPoints()[0]));
        Assert.False(layer.CanUndo);
        Assert.Equal(0, layer.SelectedVertexCount);
    });

    [Fact]
    public void VerticesOfSeveralParts_AreDeletedTogether() => Run(() =>
    {
        var layer = Edit(EightCorners);

        // the four side points of the outline, and one corner of the hole
        foreach (var (x, y) in new[] { (50d, 0d), (100d, 50d), (50d, 100d), (0d, 50d), (60d, 60d) })
            layer.ToggleSelected(At(layer, x, y));

        Assert.Equal(VertexDeleteOutcome.Deleted, layer.TryDeleteSelectedVertices());

        var parts = layer.GetPartsPoints();

        Assert.Equal("0,0 100,0 100,100 0,100", Xs(parts[0]));
        Assert.Equal("40,40 40,60 60,40", Xs(parts[1]));

        Assert.True(layer.TryUndo());

        Assert.Equal(8, layer.GetPartsPoints()[0].Count);
        Assert.Equal(4, layer.GetPartsPoints()[1].Count);
    });

    [Fact]
    public void ADelete_ThatWouldLeaveAPartTooFewPoints_DeletesNothing() => Run(() =>
    {
        var layer = Edit(EightCorners);

        // one point of the outline, and two of the hole's four: the hole would be left with two
        layer.ToggleSelected(At(layer, 50, 0));
        layer.ToggleSelected(At(layer, 40, 40));
        layer.ToggleSelected(At(layer, 60, 60));

        Assert.Equal(VertexDeleteOutcome.TooFewLeft, layer.TryDeleteSelectedVertices());

        Assert.Equal(8, layer.GetPartsPoints()[0].Count);
        Assert.Equal(4, layer.GetPartsPoints()[1].Count);
        Assert.Equal(3, layer.SelectedVertexCount);
        Assert.False(layer.CanUndo);

        // a line keeps two points
        var line = Edit(Lines(Line(0, 0, 10, 0, 20, 0), Line(0, 50, 10, 50, 20, 50)));

        line.SelectVerticesWithin(new BoundingBox(5, -5, 25, 5));

        Assert.Equal(VertexDeleteOutcome.TooFewLeft, line.TryDeleteSelectedVertices());

        line.ToggleSelected(At(line, 20, 0));

        Assert.Equal(VertexDeleteOutcome.Deleted, line.TryDeleteSelectedVertices());
        Assert.Equal("0,0 20,0", Xs(line.GetPartsPoints()[0]));
    });

    [Fact]
    public void WithNothingSelected_NothingIsDeleted() => Run(() =>
    {
        var layer = Edit(SixPoints);

        Assert.Equal(VertexDeleteOutcome.NothingSelected, layer.TryDeleteSelectedVertices());
        Assert.Equal(6, layer.GetPartsPoints()[0].Count);
    });

    [Fact]
    public void AVertexDeletedOrBuiltAgain_IsNoLongerSelected() => Run(() =>
    {
        var layer = Edit(SixPoints);

        layer.ToggleSelected(At(layer, 10, 0));
        layer.ToggleSelected(At(layer, 20, 0));

        // the current vertex deleted by itself (the Delete key on one vertex)
        layer.GetVertices().SelectLocatable(At(layer, 10, 0));
        layer.TryDeleteCurrentPoint();

        Assert.Equal("20,0", Xs(layer.GetSelectedPoints()));

        // undo builds the vertices again
        Assert.True(layer.TryUndo());

        Assert.Equal(0, layer.SelectedVertexCount);
        Assert.Equal(6, layer.GetPartsPoints()[0].Count);
    });
}
