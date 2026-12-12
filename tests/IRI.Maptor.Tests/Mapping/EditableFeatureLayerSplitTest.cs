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
/// "Split here" and a vertex placed along its line, in the edited geometry below the mouse and the menus. Synthetic
/// Web Mercator geometries; the menus and the position box are checked with the real mouse (MapUiSplitTest).
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerSplitTest
{
    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Polygon(params (double X, double Y)[] points)
        => Geometry<Point>.CreatePolygon(points.Select(p => new Point(p.X, p.Y)).ToList(), SridHelper.WebMercator);

    private static EditableFeatureLayer Edit(Geometry<Point> geometry, bool canSplit = true)
        => new("edit", geometry, Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true)) { CanSplit = canSplit };

    private static (double, double)[][] Parts(EditableFeatureLayer layer)
    {
        var geometry = layer.GetLastGeometry();

        var parts = geometry.Points is not null ? new[] { geometry } : geometry.Geometries.ToArray();

        return parts.Select(g => g.Points.Select(p => (p.X, p.Y)).ToArray()).ToArray();
    }

    private static void Run(System.Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(body);

    // ---- the choice of what the pieces become ----

    [Fact]
    public void TheChoiceOfPieces_IsThereWhileTheLineHasParts_AndStartsOnSeparateForASingleLine() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0), (100, 100), (200, 100)));

        // one line: nothing to choose yet, and a cut will give separate features
        Assert.Equal(1, layer.PartCount);
        Assert.False(layer.Options.HasPiecesChoice);
        Assert.True(layer.Options.SeparatePieces);

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[2]));

        Assert.True(layer.Options.HasPiecesChoice);

        // the pager of the multi-part tab: the cut chose the first vertex of the second piece
        Assert.Equal(2, layer.PartCount);
        Assert.Equal("2 / 2", layer.PartPosition);

        // the two halves of the choice are one value
        layer.Options.KeepPiecesTogether = true;

        Assert.False(layer.Options.SeparatePieces);

        // the cut taken back: one line again, no choice
        Assert.True(layer.TryUndo());

        Assert.False(layer.Options.HasPiecesChoice);
    });

    [Fact]
    public void ALineThatCameWithParts_StartsOnOneFeature_WithTheChoiceAtOnce() => Run(() =>
    {
        var parts = new[] { Line((0, 0), (100, 0)), Line((0, 50), (100, 50)) }.ToList();

        var layer = Edit(Geometry<Point>.Create(parts, GeometryType.MultiLineString, SridHelper.WebMercator));

        Assert.True(layer.Options.HasPiecesChoice);
        Assert.False(layer.Options.SeparatePieces);
    });

    // ---- split at a vertex ----

    [Fact]
    public void SplitAtAnInnerVertex_MakesAMultiLineOfTwoPieces_ThatShareThePoint() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0), (100, 100), (200, 100)));

        var vertex = layer.GetVertices().Items[2];

        Assert.True(layer.CanSplitAt(vertex));
        Assert.True(layer.TrySplitAt(vertex));

        Assert.Equal(GeometryType.MultiLineString, layer.GetLastGeometry().Type);

        var parts = Parts(layer);

        Assert.Equal(2, parts.Length);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 100d) }, parts[0]);
        Assert.Equal(new[] { (100d, 100d), (200d, 100d) }, parts[1]);

        // one vertex for every point, and the start of the second piece is selected
        Assert.Equal(5, layer.GetVertices().Items.Count);
        Assert.Equal(3, layer.GetVertices().FindSelectedLocatableIndex());
        Assert.True(layer.HasChanges);
    });

    [Fact]
    public void ASplit_IsOneStepOfUndo_AndCanBeRedone() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0), (200, 0)));

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));

        Assert.True(layer.TryUndo());

        Assert.Equal(GeometryType.LineString, layer.GetLastGeometry().Type);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (200d, 0d) }, Parts(layer).Single());
        Assert.False(layer.CanUndo);

        Assert.True(layer.TryRedo());

        Assert.Equal(2, Parts(layer).Length);
    });

    [Fact]
    public void AnEndOfALine_ARing_AndAnEditThatMayNotSplit_AreNotSplit() => Run(() =>
    {
        var line = Edit(Line((0, 0), (100, 0), (200, 0)));

        Assert.False(line.CanSplitAt(line.GetVertices().Items[0]));
        Assert.False(line.TrySplitAt(line.GetVertices().Items[2]));
        Assert.False(line.CanUndo);

        var ring = Edit(Polygon((0, 0), (100, 0), (100, 100), (0, 100)));

        Assert.False(ring.CanSplitAt(ring.GetVertices().Items[1]));
        Assert.False(ring.TrySplitAt(ring.GetVertices().Items[1]));

        var plain = Edit(Line((0, 0), (100, 0), (200, 0)), canSplit: false);

        Assert.False(plain.CanSplitAt(plain.GetVertices().Items[1]));
        Assert.False(plain.TrySplitAt(plain.GetVertices().Items[1]));
        Assert.Equal(GeometryType.LineString, plain.GetLastGeometry().Type);
    });

    [Fact]
    public void APieceCanBeSplitAgain_AndThePiecesStayInTheOrderOfTheLine() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0), (200, 0), (300, 0)));

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[2]));

        // the first piece is (0, 100, 200): cut it at 100
        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));

        var parts = Parts(layer);

        Assert.Equal(3, parts.Length);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d) }, parts[0]);
        Assert.Equal(new[] { (100d, 0d), (200d, 0d) }, parts[1]);
        Assert.Equal(new[] { (200d, 0d), (300d, 0d) }, parts[2]);

        Assert.True(layer.TryUndo());
        Assert.True(layer.TryUndo());

        Assert.Equal(GeometryType.LineString, layer.GetLastGeometry().Type);
    });

    // ---- split on an edge ----

    [Fact]
    public void SplitOnAnEdge_AddsThePointAndCuts_InOneStepOfUndo() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0)));

        var hit = layer.FindEdge(new Point(60, 2), reach: 5, vertexReach: 1);

        Assert.NotNull(hit);
        Assert.True(layer.CanSplitAt(hit!.Value));
        Assert.True(layer.TrySplitAt(hit.Value));

        var parts = Parts(layer);

        Assert.Equal(new[] { (0d, 0d), (60d, 0d) }, parts[0]);
        Assert.Equal(new[] { (60d, 0d), (100d, 0d) }, parts[1]);

        Assert.True(layer.TryUndo());

        Assert.Equal(new[] { (0d, 0d), (100d, 0d) }, Parts(layer).Single());
        Assert.False(layer.CanUndo);
    });

    [Fact]
    public void SplitOnAnEdge_IsNotOffered_WhenTheEditMayNotSplit() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0)), canSplit: false);

        var hit = layer.FindEdge(new Point(60, 2), reach: 5, vertexReach: 1);

        Assert.NotNull(hit);
        Assert.False(layer.CanSplitAt(hit!.Value));
        Assert.False(layer.TrySplitAt(hit.Value));
        Assert.False(layer.CanUndo);
    });

    // ---- a vertex placed along its line ----

    [Fact]
    public void Neighbours_AreThoseOfAnInnerVertex_AndOfAnyVertexOfARing() => Run(() =>
    {
        var line = Edit(Line((0, 0), (40, 0), (100, 0)));
        var vertices = line.GetVertices().Items;

        Assert.Null(line.GetNeighbours(vertices[0]));
        Assert.Null(line.GetNeighbours(vertices[2]));

        var around = line.GetNeighbours(vertices[1]);

        Assert.NotNull(around);
        Assert.Equal((0d, 100d), (around!.Value.Previous.X, around.Value.Next.X));

        Assert.True(line.IsOnStraightLine(vertices[1]));

        var ring = Edit(Polygon((0, 0), (100, 0), (100, 100), (0, 100)));

        var first = ring.GetNeighbours(ring.GetVertices().Items[0]);

        Assert.NotNull(first);
        Assert.Equal((0d, 100d), (first!.Value.Previous.X, first.Value.Previous.Y));
        Assert.Equal((100d, 0d), (first.Value.Next.X, first.Value.Next.Y));

        // a corner is not on the straight line between its neighbours
        Assert.False(ring.IsOnStraightLine(ring.GetVertices().Items[0]));
        Assert.Null(ring.GetLineWithout(ring.GetVertices().Items[1]));
    });

    [Fact]
    public void PlacedBetweenItsNeighbours_TheVertexMovesInPlace_AsOneStepOfUndo() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (40, 0), (100, 0)));

        var vertex = layer.GetVertices().Items[1];

        Assert.True(layer.TryPlaceBetweenNeighbours(vertex, new Point(60, 0)));

        Assert.Same(vertex, layer.GetVertices().Items[1]);
        Assert.Equal(new[] { (0d, 0d), (60d, 0d), (100d, 0d) }, Parts(layer).Single());

        // on a neighbour it would be the same point twice
        Assert.False(layer.TryPlaceBetweenNeighbours(vertex, new Point(100, 0)));

        Assert.True(layer.TryUndo());

        Assert.Equal(new[] { (0d, 0d), (40d, 0d), (100d, 0d) }, Parts(layer).Single());
        Assert.False(layer.CanUndo);
    });

    [Fact]
    public void PlacedOnAnotherSegmentOfTheLine_TheVertexLeavesItsOwn_AsOneStepOfUndo() => Run(() =>
    {
        // the vertex at (40, 0) is on the first segment of the line (0,0) (100,0) (100,100)
        var layer = Edit(Line((0, 0), (40, 0), (100, 0), (100, 100)));

        var vertex = layer.GetVertices().Items[1];

        var without = layer.GetLineWithout(vertex);

        Assert.NotNull(without);
        Assert.Equal(0, without!.Value.Segment);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 100d) }, without.Value.Line.Select(p => (p.X, p.Y)).ToArray());

        var placed = layer.TryPlaceOnLine(vertex, 1, new Point(100, 30));

        Assert.NotNull(placed);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d), (100d, 30d), (100d, 100d) }, Parts(layer).Single());
        Assert.Same(placed, layer.GetVertices().Items[2]);
        Assert.Equal(2, layer.GetVertices().FindSelectedLocatableIndex());

        Assert.True(layer.TryUndo());

        Assert.Equal(new[] { (0d, 0d), (40d, 0d), (100d, 0d), (100d, 100d) }, Parts(layer).Single());
        Assert.False(layer.CanUndo);
    });

    [Fact]
    public void PlacedOnItsOwnSegmentOfTheLine_TheVertexStaysTheSameOne() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (40, 0), (100, 0), (100, 100)));

        var vertex = layer.GetVertices().Items[1];

        Assert.Same(vertex, layer.TryPlaceOnLine(vertex, 0, new Point(70, 0)));
        Assert.Equal(new[] { (0d, 0d), (70d, 0d), (100d, 0d), (100d, 100d) }, Parts(layer).Single());

        // not on a point of the line, and not on a segment that is not there
        Assert.Null(layer.TryPlaceOnLine(vertex, 1, new Point(100, 100)));
        Assert.Null(layer.TryPlaceOnLine(vertex, 2, new Point(100, 50)));
    });
}
