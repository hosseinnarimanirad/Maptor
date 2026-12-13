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
/// The shape of an edit, or one part of it, moved, turned and copied: the points keep their order and the parts their
/// features, a copy is a part or a feature, a polygon never comes to lie on another; undo, and what the caller gets
/// back. Synthetic Web Mercator shapes, no mouse: the vector and the angle are handed to the edit as the map would.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerTransformTest
{
    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static Geometry<Point> Line(params double[] xy) => Geometry<Point>.Create(Points(xy), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Lines(params Geometry<Point>[] lines) => Geometry<Point>.Create(lines.ToList(), GeometryType.MultiLineString, SridHelper.WebMercator);

    private static Geometry<Point> Ring(params double[] xy) => Geometry<Point>.CreatePolygonRing(Points(xy), SridHelper.WebMercator);

    private static Geometry<Point> Polygon(params Geometry<Point>[] rings) => Geometry<Point>.Create(rings.ToList(), GeometryType.Polygon, SridHelper.WebMercator);

    private static Geometry<Point> Square => Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100));

    private static Geometry<Point> SquareWithHole => Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100), Ring(40, 40, 40, 60, 60, 60, 60, 40));

    // two squares side by side, 100 apart
    private static Geometry<Point> TwoSquares
        => Geometry<Point>.Create(new List<Geometry<Point>> { Square, Polygon(Ring(200, 0, 300, 0, 300, 100, 200, 100)) }, GeometryType.MultiPolygon, SridHelper.WebMercator);

    private static void Run(Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(body);

    private static EditableFeatureLayer Edit(Geometry<Point> geometry, bool canSplit = true, bool canDraw = true)
    {
        var layer = new EditableFeatureLayer("edit", geometry.Clone(), Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true))
        {
            PieceOwnerId = "57",
            CanSplit = canSplit,
        };

        // the map sets this; the edit offers nothing drawn without it
        if (canDraw)
            layer.RequestEditSketch = (_, _) => { };

        layer.GetPath(Transform.Identity);

        return layer;
    }

    private static void AssertPoints(IReadOnlyList<Point> actual, params double[] xy)
    {
        var expected = Points(xy);

        Assert.True(
            actual.Count == expected.Count && actual.Zip(expected, (a, e) => Math.Abs(a.X - e.X) < 1e-6 && Math.Abs(a.Y - e.Y) < 1e-6).All(same => same),
            "was: " + string.Join(" ", actual.Select(p => $"({p.X},{p.Y})")));
    }

    // ---------------------------------------------------------------- what is offered

    [Fact]
    public void MoveRotateAndCopy_AreOfferedForLinesAndPolygons_OnAMapThatDrawsInEdits() => Run(() =>
    {
        Assert.True(Edit(Line(0, 0, 100, 0)).CanTransform);
        Assert.True(Edit(Square).CanTransform);
        Assert.False(Edit(Square, canDraw: false).CanTransform);

        Assert.True(Edit(Square).CanCopyIntoFeatures);
        Assert.False(Edit(Square, canSplit: false).CanCopyIntoFeatures);
    });

    // ---------------------------------------------------------------- move

    [Fact]
    public void ALineMoved_IsTheSameLineElsewhere_AndCtrlZPutsItBack() => Run(() =>
    {
        var layer = Edit(Line(0, 0, 100, 0, 100, 50));

        AssertPoints(layer.MovePreview(0, 10, 20).Single(), 10, 20, 110, 20, 110, 70);

        Assert.True(layer.TryMove(0, 10, 20));

        var result = layer.GetLastGeometry();

        Assert.Equal(GeometryType.LineString, result.Type);

        AssertPoints(result.Points, 10, 20, 110, 20, 110, 70);

        Assert.True(layer.TryUndo());

        AssertPoints(layer.GetLastGeometry().Points, 0, 0, 100, 0, 100, 50);

        Assert.False(layer.TryUndo());
    });

    [Fact]
    public void OnlyThePartNamed_IsMoved_AndTheWholeShapeWhenAsked() => Run(() =>
    {
        var layer = Edit(Lines(Line(0, 0, 100, 0), Line(0, 50, 100, 50)));

        Assert.True(layer.TryMove(1, 0, 10));

        var result = layer.GetLastGeometry();

        AssertPoints(result.Geometries![0].Points, 0, 0, 100, 0);
        AssertPoints(result.Geometries[1].Points, 0, 60, 100, 60);

        Assert.True(layer.TryMove(EditableFeatureLayer.WholeShape, 5, 0));

        result = layer.GetLastGeometry();

        AssertPoints(result.Geometries![0].Points, 5, 0, 105, 0);
        AssertPoints(result.Geometries[1].Points, 5, 60, 105, 60);
    });

    [Fact]
    public void APolygonNamedByItsHole_MovesWithItsHole() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.True(layer.TryMove(1, 1000, 0));

        var result = layer.GetLastGeometry();

        Assert.Equal(GeometryType.Polygon, result.Type);
        Assert.Equal(2, result.Geometries!.Count);

        AssertPoints(result.Geometries[0].Points, 1000, 0, 1100, 0, 1100, 100, 1000, 100);
        AssertPoints(result.Geometries[1].Points, 1040, 40, 1040, 60, 1060, 60, 1060, 40);
    });

    [Fact]
    public void APolygon_IsNotMovedOntoAnotherOfTheShape_ButPastItIsFine() => Run(() =>
    {
        var layer = Edit(TwoSquares);

        // the second square is 200 to the right: 150 would lay the first over it
        Assert.False(layer.TryMove(0, 150, 0));
        Assert.False(layer.TryUndo());

        Assert.True(layer.TryMove(0, 400, 0));

        // both together keep their places to each other, whatever the distance
        Assert.True(layer.TryMove(EditableFeatureLayer.WholeShape, 150, 0));
    });

    [Fact]
    public void NoMove_ChangesNothing() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.False(layer.TryMove(0, 0, 0));
        Assert.False(layer.TryMove(0, double.NaN, 0));
        Assert.False(layer.TryMove(7, 10, 0));
        Assert.False(layer.TryRotate(0, new Point(50, 50), 0));
        Assert.False(layer.TryRotate(0, new Point(50, 50), 360));

        Assert.False(layer.TryUndo());
    });

    // ---------------------------------------------------------------- rotate

    [Fact]
    public void ALineTurned_GoesClockwiseRoundThePivot_AsOneUndoStep() => Run(() =>
    {
        // runs north from the pivot
        var layer = Edit(Line(0, 0, 0, 100));

        AssertPoints(layer.RotatePreview(0, new Point(0, 0), 90).Single(), 0, 0, 100, 0);

        Assert.True(layer.TryRotate(0, new Point(0, 0), 90));

        // now it runs east
        AssertPoints(layer.GetLastGeometry().Points, 0, 0, 100, 0);

        Assert.True(layer.TryUndo());
        Assert.False(layer.TryUndo());
    });

    [Fact]
    public void TheMiddle_IsTheMiddleOfTheBoxRoundThePart() => Run(() =>
    {
        var layer = Edit(TwoSquares);

        var first = layer.MiddleOf(0)!;

        Assert.Equal(50, first.X, 9);
        Assert.Equal(50, first.Y, 9);

        var whole = layer.MiddleOf(EditableFeatureLayer.WholeShape)!;

        Assert.Equal(150, whole.X, 9);

        Assert.Null(layer.MiddleOf(9));
    });

    [Fact]
    public void ASquareTurnedRoundItsMiddle_KeepsItsCornersInOrder_AndItsPreviewIsAClosedRing() => Run(() =>
    {
        var layer = Edit(Square);

        var preview = layer.RotatePreview(0, new Point(50, 50), 90).Single();

        Assert.Equal(5, preview.Count);
        Assert.Equal(preview[0].X, preview[4].X, 9);

        Assert.True(layer.TryRotate(0, new Point(50, 50), 90));

        // the first corner (lower left) is now the upper left
        AssertPoints(layer.GetLastGeometry().Geometries![0].Points, 0, 100, 0, 0, 100, 0, 100, 100);
    });

    // ---------------------------------------------------------------- copy

    [Fact]
    public void ALineCopiedIntoParts_IsOneFeatureOfTwoLines() => Run(() =>
    {
        var layer = Edit(Line(0, 0, 100, 0));

        Assert.True(layer.TryCopy(0, 0, 30, intoFeatures: false));

        var result = layer.GetLastGeometry();

        Assert.Equal(GeometryType.MultiLineString, result.Type);

        AssertPoints(result.Geometries![0].Points, 0, 0, 100, 0);
        AssertPoints(result.Geometries[1].Points, 0, 30, 100, 30);

        Assert.Empty(layer.PieceTagTexts);

        Assert.True(layer.TryUndo());
        Assert.Equal(GeometryType.LineString, layer.GetLastGeometry().Type);
    });

    [Fact]
    public void APolygonCopiedIntoFeatures_KeepsItsId_AndTheCallerGetsTwoPolygons() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.True(layer.TryCopy(0, 500, 0, intoFeatures: true));

        var tags = layer.PieceTagTexts;

        Assert.Equal(2, tags.Count);
        Assert.Single(tags, t => t.IsKeeper);

        var features = SplitPieces.Of(SquareWithHole, layer.GetLastGeometry(), layer.Options.PartFeatures)!;

        Assert.Equal(2, features.Count);

        // each a polygon with its hole; the first is the one that was there
        Assert.All(features, f => Assert.Equal(2, f.Geometries!.Count));

        AssertPoints(features[0].Geometries![0].Points, 0, 0, 100, 0, 100, 100, 0, 100);
        AssertPoints(features[1].Geometries![0].Points, 500, 0, 600, 0, 600, 100, 500, 100);
    });

    [Fact]
    public void APolygonCopy_IsNotPutOnThePolygonItCameFrom_NorOnAnother() => Run(() =>
    {
        var layer = Edit(TwoSquares);

        // half over itself
        Assert.False(layer.TryCopy(0, 50, 0, intoFeatures: false));

        // on the second square
        Assert.False(layer.TryCopy(0, 200, 0, intoFeatures: true));

        Assert.False(layer.TryUndo());

        Assert.True(layer.TryCopy(0, 0, 300, intoFeatures: false));

        Assert.Equal(3, layer.GetLastGeometry().Geometries!.Count);
    });

    [Fact]
    public void ACopyIntoFeatures_IsNotMade_WhereTheEditMayNotSplit() => Run(() =>
    {
        var layer = Edit(Line(0, 0, 100, 0), canSplit: false);

        Assert.False(layer.TryCopy(0, 0, 30, intoFeatures: true));
        Assert.True(layer.TryCopy(0, 0, 30, intoFeatures: false));
    });

    [Fact]
    public void TheWholeShapeCopiedIntoFeatures_IsOneNewFeatureOfAllItsParts() => Run(() =>
    {
        var original = Lines(Line(0, 0, 100, 0), Line(0, 50, 100, 50));

        var layer = Edit(original);

        Assert.True(layer.TryCopy(EditableFeatureLayer.WholeShape, 1000, 0, intoFeatures: true));

        var features = SplitPieces.Of(original, layer.GetLastGeometry(), layer.Options.PartFeatures)!;

        Assert.Equal(2, features.Count);
        Assert.All(features, f => Assert.Equal(2, f.Geometries!.Count));

        AssertPoints(features[1].Geometries![0].Points, 1000, 0, 1100, 0);
    });
}
