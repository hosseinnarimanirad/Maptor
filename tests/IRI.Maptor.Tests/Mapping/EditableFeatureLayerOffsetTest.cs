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
/// A part of an edit offset: a line's copy beside it (a part, or a feature), a line moved sideways, a polygon grown,
/// shrunk or copied; the side and distance the pointer gives, undo, and what the caller gets back. Synthetic Web
/// Mercator shapes, no mouse: the part and the distance are handed to the edit as the map would.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerOffsetTest
{
    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

    private static Geometry<Point> Line(params double[] xy) => Geometry<Point>.Create(Points(xy), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Ring(params double[] xy) => Geometry<Point>.CreatePolygonRing(Points(xy), SridHelper.WebMercator);

    private static Geometry<Point> Polygon(params Geometry<Point>[] rings) => Geometry<Point>.Create(rings.ToList(), GeometryType.Polygon, SridHelper.WebMercator);

    private static Geometry<Point> Square => Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100));

    private static Geometry<Point> SquareWithHole => Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100), Ring(40, 40, 40, 60, 60, 60, 60, 40));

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

    private static double Area(Geometry<Point> polygon)
    {
        double Signed(IReadOnlyList<Point> ring)
            => Enumerable.Range(0, ring.Count).Sum(i => ring[i].X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * ring[i].Y) / 2;

        var polygons = polygon.Type == GeometryType.Polygon ? new[] { polygon } : polygon.Geometries!.ToArray();

        return polygons.Sum(p => Math.Abs(Signed(p.Geometries![0].Points)) - p.Geometries.Skip(1).Sum(h => Math.Abs(Signed(h.Points))));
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
    public void Offset_IsOfferedForLinesAndPolygons_OnAMapThatDrawsInEdits() => Run(() =>
    {
        Assert.True(Edit(Line(0, 0, 100, 0)).CanOffset);
        Assert.True(Edit(Square).CanOffset);

        // a bare layer, with no map to set the distance on
        Assert.False(Edit(Line(0, 0, 100, 0), canDraw: false).CanOffset);

        // a copy that stays a part: lines only; a copy that is a feature: only where a split may make features
        Assert.True(Edit(Line(0, 0, 100, 0)).CanOffsetCopyIntoParts);
        Assert.False(Edit(Square).CanOffsetCopyIntoParts);
        Assert.False(Edit(Line(0, 0, 100, 0), canSplit: false).CanOffsetCopyIntoFeatures);
        Assert.True(Edit(Line(0, 0, 100, 0)).CanOffsetCopyIntoFeatures);
        Assert.False(Edit(Square).CanOffsetCopyIntoFeatures);
    });

    // ---------------------------------------------------------------- the pointer's side and distance

    [Fact]
    public void ThePointer_GivesTheSideAndDistance_OfALine() => Run(() =>
    {
        // runs east: north of it is its left
        var layer = Edit(Line(0, 0, 100, 0));

        Assert.Equal(30, layer.OffsetDistanceTo(0, new Point(50, 30))!.Value, 9);
        Assert.Equal(-20, layer.OffsetDistanceTo(0, new Point(50, -20))!.Value, 9);

        var foot = layer.OffsetFootOf(0, new Point(50, 30))!;

        Assert.Equal(50, foot.X, 9);
        Assert.Equal(0, foot.Y, 9);
    });

    [Fact]
    public void ThePointer_OutsideAPolygonGrowsIt_InsideShrinksIt_AndInAHoleGrowsItToo() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.Equal(10, layer.OffsetDistanceTo(0, new Point(110, 50))!.Value, 9);
        Assert.Equal(-10, layer.OffsetDistanceTo(0, new Point(90, 50))!.Value, 9);

        // in the hole is outside the polygon: 5 from the hole's edge
        Assert.Equal(5, layer.OffsetDistanceTo(1, new Point(45, 50))!.Value, 9);
    });

    // ---------------------------------------------------------------- lines

    [Fact]
    public void ALineCopiedIntoParts_IsOneFeatureOfTwoLines_AndCtrlZPutsItBack() => Run(() =>
    {
        var layer = Edit(Line(0, 0, 100, 0, 100, 100));

        Assert.True(layer.TryOffset(0, 10, EditSketchKind.OffsetCopy));

        var result = layer.GetLastGeometry();

        Assert.Equal(GeometryType.MultiLineString, result.Type);
        Assert.Equal(2, result.Geometries!.Count);

        AssertPoints(result.Geometries[0].Points, 0, 0, 100, 0, 100, 100);
        AssertPoints(result.Geometries[1].Points, 0, 10, 90, 10, 90, 100);

        // one feature still
        Assert.Empty(layer.PieceTagTexts);

        Assert.True(layer.TryUndo());

        Assert.Equal(GeometryType.LineString, layer.GetLastGeometry().Type);

        Assert.False(layer.TryUndo());
    });

    [Fact]
    public void ALineCopiedIntoFeatures_KeepsItsId_AndTheCallerGetsTwoLines() => Run(() =>
    {
        var original = Line(0, 0, 100, 0);

        var layer = Edit(original);

        Assert.True(layer.TryOffset(0, -10, EditSketchKind.OffsetCopyIntoFeatures));

        var tags = layer.PieceTagTexts;

        Assert.Equal(2, tags.Count);

        // the line the copy came from keeps the ID
        Assert.Equal(0, tags.Single(t => t.IsKeeper).Part);

        var features = SplitPieces.Of(original, layer.GetLastGeometry(), layer.Options.PartFeatures)!;

        Assert.Equal(2, features.Count);

        AssertPoints(features[0].Points, 0, 0, 100, 0);
        AssertPoints(features[1].Points, 0, -10, 100, -10);
    });

    [Fact]
    public void ALineMoved_IsTheSameLineBesideWhereItWas() => Run(() =>
    {
        var layer = Edit(Line(0, 0, 100, 0));

        Assert.True(layer.TryOffset(0, 25, EditSketchKind.OffsetMove));

        var result = layer.GetLastGeometry();

        Assert.Equal(GeometryType.LineString, result.Type);

        AssertPoints(result.Points, 0, 25, 100, 25);
    });

    [Fact]
    public void OnlyThePartNamed_IsOffset_InALineOfTwoParts() => Run(() =>
    {
        var two = Geometry<Point>.Create(new List<Geometry<Point>> { Line(0, 0, 100, 0), Line(0, 50, 100, 50) }, GeometryType.MultiLineString, SridHelper.WebMercator);

        var layer = Edit(two);

        Assert.Equal(2, layer.OffsetUnitCount);
        Assert.Equal(1, layer.OffsetPartAt(new Point(50, 45)));

        Assert.True(layer.TryOffset(1, 10, EditSketchKind.OffsetMove));

        var result = layer.GetLastGeometry();

        Assert.Equal(2, result.Geometries!.Count);

        AssertPoints(result.Geometries[0].Points, 0, 0, 100, 0);
        AssertPoints(result.Geometries[1].Points, 0, 60, 100, 60);
    });

    [Fact]
    public void NoDistance_OrAKindNotOffered_ChangesNothing() => Run(() =>
    {
        var layer = Edit(Line(0, 0, 100, 0), canSplit: false);

        Assert.False(layer.TryOffset(0, 0, EditSketchKind.OffsetCopy));
        Assert.False(layer.TryOffset(0, 10, EditSketchKind.OffsetCopyIntoFeatures));
        Assert.False(layer.TryOffset(3, 10, EditSketchKind.OffsetCopy));
        Assert.False(layer.TryOffset(0, 10, EditSketchKind.Reshape));

        Assert.False(layer.TryUndo());
    });

    // ---------------------------------------------------------------- polygons

    [Fact]
    public void APolygonMoved_GrowsOrShrinks_ItsHoleTheOtherWay() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.True(layer.TryOffset(0, 5, EditSketchKind.OffsetMove));

        // 110 × 110 less a hole of 10 × 10
        Assert.Equal(110 * 110 - 10 * 10, Area(layer.GetLastGeometry()), 6);

        Assert.True(layer.TryUndo());

        // named by its hole, it is still the whole polygon
        Assert.True(layer.TryOffset(1, -5, EditSketchKind.OffsetMove));

        Assert.Equal(90 * 90 - 30 * 30, Area(layer.GetLastGeometry()), 6);
    });

    [Fact]
    public void AHoleThatClosesUp_IsGone_AndTheEditStaysInStep() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.True(layer.TryOffset(0, 15, EditSketchKind.OffsetMove));

        var result = layer.GetLastGeometry();

        Assert.Single(result.Geometries!);
        Assert.Equal(130 * 130, Area(result), 6);

        // and can be edited on
        Assert.True(layer.TryOffset(0, -15, EditSketchKind.OffsetMove));
        Assert.Equal(100 * 100, Area(layer.GetLastGeometry()), 6);
    });

    [Fact]
    public void APolygonWithNoRoom_IsNotChanged() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.Null(layer.OffsetPreview(0, -60));
        Assert.False(layer.TryOffset(0, -60, EditSketchKind.OffsetMove));

        Assert.Equal(100 * 100, Area(layer.GetLastGeometry()), 6);
        Assert.False(layer.TryUndo());
    });

    [Fact]
    public void APolygon_IsNeverCopied_ItsCopyWouldLieOverIt() => Run(() =>
    {
        var layer = Edit(Square);

        // in an edit a ring inside another is its hole: a copy around or inside the polygon could not stay a polygon
        Assert.False(layer.TryOffset(0, 10, EditSketchKind.OffsetCopy));
        Assert.False(layer.TryOffset(0, 10, EditSketchKind.OffsetCopyIntoFeatures));

        Assert.Equal(GeometryType.Polygon, layer.GetLastGeometry().Type);
        Assert.False(layer.TryUndo());
    });

    [Fact]
    public void ThePreview_IsWhatTheOffsetGives_RingsClosedForDrawing() => Run(() =>
    {
        var line = Edit(Line(0, 0, 100, 0));

        AssertPoints(line.OffsetPreview(0, 10)!.Single(), 0, 10, 100, 10);

        var square = Edit(Square);

        var ring = square.OffsetPreview(0, 10)!.Single();

        Assert.Equal(5, ring.Count);
        Assert.Equal(ring[0].X, ring[4].X);
        Assert.Equal(ring[0].Y, ring[4].Y);
    });
}
