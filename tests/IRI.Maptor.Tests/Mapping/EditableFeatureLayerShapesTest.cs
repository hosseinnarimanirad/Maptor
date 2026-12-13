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
/// A polygon of an edit cut with a line (into parts or features), a line or an outline reshaped, holes and parts
/// added, a hole deleted or made a part; undo, and what the caller gets back. Synthetic Web Mercator shapes, no mouse:
/// the line is handed to the edit as the map would after the user drew it.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerShapesTest
{
    private static List<Point> Points(params double[] xy)
        => Enumerable.Range(0, xy.Length / 2).Select(i => new Point(xy[2 * i], xy[2 * i + 1])).ToList();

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

    // ---------------------------------------------------------------- cut

    [Fact]
    public void APolygonCutIntoParts_IsOneFeatureOfTwoPolygons_AndCtrlZPutsItBack() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.True(layer.CanCutPolygons);
        Assert.True(layer.TryCut(Points(40, -10, 40, 110), intoFeatures: false));

        var after = layer.GetLastGeometry();

        Assert.Equal(GeometryType.MultiPolygon, after.Type);
        Assert.Equal(2, after.Geometries!.Count);
        Assert.Equal(10000, Area(after), 6);

        // one feature: no tags
        Assert.Empty(layer.Pieces);
        Assert.Null(SplitPieces.Of(Square, after, layer.Options.PartFeatures));

        Assert.True(layer.TryUndo());

        Assert.Equal(GeometryType.Polygon, layer.GetLastGeometry().Type);
    });

    [Fact]
    public void APolygonCutIntoFeatures_TheBiggerKeepsTheId_AndTheCallerGetsTwoPolygons() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.True(layer.TryCut(Points(40, -10, 40, 110), intoFeatures: true));

        var tags = layer.PieceTagTexts;

        Assert.Equal(2, tags.Count);
        Assert.Single(tags, t => t.IsKeeper);

        var features = SplitPieces.Of(Square, layer.GetLastGeometry(), layer.Options.PartFeatures)!;

        Assert.Equal(2, features.Count);
        Assert.Equal(6000, Area(features[0]), 6);
        Assert.Equal(4000, Area(features[1]), 6);

        // a click on the "new" tag: the smaller piece keeps the ID
        var fresh = tags.Single(t => !t.IsKeeper);

        Assert.True(layer.TrySetKeeper(fresh.Part));

        Assert.Equal(4000, Area(SplitPieces.Of(Square, layer.GetLastGeometry(), layer.Options.PartFeatures)![0]), 6);
    });

    [Fact]
    public void APolygonWithAHole_CutBesideIt_KeepsTheHoleInItsFeature_TheTagCountsPolygonsNotRings() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.True(layer.TryCut(Points(20, -10, 20, 110), intoFeatures: true));

        Assert.Equal(3, layer.PartCount);

        // the hole goes with its outer ring
        var features = layer.Options.PartFeatures;

        Assert.Equal(features[0], features[1]);
        Assert.NotEqual(features[0], features[2]);

        Assert.All(layer.PieceTagTexts, t => Assert.DoesNotContain("·", t.Text));

        var pieces = SplitPieces.Of(SquareWithHole, layer.GetLastGeometry(), features)!;

        Assert.Equal(2, pieces[0].Geometries!.Count);
        Assert.Equal(7600, Area(pieces[0]), 6);
    });

    [Fact]
    public void ALineThatCutsNothing_ChangesNothing_AndLeavesNoUndoStep() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.False(layer.TryCut(Points(40, 0, 40, 60), intoFeatures: true));

        Assert.False(layer.CanUndo);
        Assert.Equal(GeometryType.Polygon, layer.GetLastGeometry().Type);
    });

    [Fact]
    public void ACut_IsOfferedOnlyInAnEditThatMaySplit_OfAPolygon_WithTheMapToDrawIt() => Run(() =>
    {
        Assert.False(Edit(Square, canSplit: false).CanCutPolygons);
        Assert.False(Edit(Square, canDraw: false).CanCutPolygons);
        Assert.False(Edit(Geometry<Point>.Create(Points(0, 0, 100, 0), GeometryType.LineString, SridHelper.WebMercator)).CanCutPolygons);

        // reshape needs no split
        Assert.True(Edit(Square, canSplit: false).CanReshape);
    });

    // ---------------------------------------------------------------- reshape

    [Fact]
    public void AnOutlineReshapedOutwards_GrowsByWhatTheNewWayAdds() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.True(layer.TryReshape(Points(40, 100, 40, 150, 60, 150, 60, 100)));

        Assert.Equal(11000, Area(layer.GetLastGeometry()), 6);
        Assert.Equal(GeometryType.Polygon, layer.GetLastGeometry().Type);

        Assert.True(layer.TryUndo());
        Assert.Equal(10000, Area(layer.GetLastGeometry()), 6);
    });

    [Fact]
    public void ALineReshaped_GetsTheNewWayBetweenTheTwoPlaces() => Run(() =>
    {
        var layer = Edit(Geometry<Point>.Create(Points(0, 0, 100, 0), GeometryType.LineString, SridHelper.WebMercator));

        Assert.True(layer.TryReshape(Points(20, 0, 50, 30, 80, 0)));

        Assert.Equal(new[] { (0.0, 0.0), (20.0, 0.0), (50.0, 30.0), (80.0, 0.0), (100.0, 0.0) }, layer.GetLastGeometry().Points.Select(p => (p.X, p.Y)));

        Assert.False(layer.TryReshape(Points(20, 10, 80, 10)));
    });

    // ---------------------------------------------------------------- holes and parts

    [Fact]
    public void AHoleDrawnInside_IsAdded_ClockwiseAndInTheFeature_OneOutsideIsNot() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.False(layer.TryAddHole(Points(150, 10, 160, 10, 160, 20)));
        Assert.False(layer.TryAddHole(Points(90, 50, 110, 50, 110, 60)));

        Assert.True(layer.TryAddHole(Points(10, 10, 30, 10, 30, 30, 10, 30)));

        var rings = layer.GetLastGeometry().Geometries!;

        Assert.Equal(2, rings.Count);
        Assert.Equal(9600, Area(layer.GetLastGeometry()), 6);
        Assert.True(layer.IsHole(1));
    });

    [Fact]
    public void APartDrawnOutside_IsAdded_OneInsideOrRoundThePolygonIsNot() => Run(() =>
    {
        var layer = Edit(Square);

        Assert.False(layer.TryAddPart(Points(10, 10, 30, 10, 30, 30)));
        Assert.False(layer.TryAddPart(Points(-10, -10, 200, -10, 200, 200, -10, 200)));

        Assert.True(layer.TryAddPart(Points(200, 0, 300, 0, 300, 100)));

        Assert.Equal(GeometryType.MultiPolygon, layer.GetLastGeometry().Type);
        Assert.Equal(15000, Area(layer.GetLastGeometry()), 6);
    });

    [Fact]
    public void ALinePart_IsAddedBesideTheLine() => Run(() =>
    {
        var layer = Edit(Geometry<Point>.Create(Points(0, 0, 100, 0), GeometryType.LineString, SridHelper.WebMercator));

        Assert.True(layer.TryAddPart(Points(0, 50, 100, 50)));

        Assert.Equal(GeometryType.MultiLineString, layer.GetLastGeometry().Type);
        Assert.Equal(2, layer.PartCount);
    });

    [Fact]
    public void AHole_IsDeleted_ThePolygonFilledThere() => Run(() =>
    {
        var layer = Edit(SquareWithHole);

        Assert.False(layer.TryDeleteHole(0));
        Assert.True(layer.TryDeleteHole(1));

        Assert.Equal(10000, Area(layer.GetLastGeometry()), 6);
        Assert.Single(layer.GetLastGeometry().Geometries!);
    });

    [Fact]
    public void AMultipolygonCutIntoFeatures_TheCallerGetsEachPolygonInItsFeature_ThoughTheyComeBackBySize() => Run(() =>
    {
        // a small square and a big one; the small one is cut: its pieces are smaller than the big square
        var two = Geometry<Point>.Create(new List<Geometry<Point>>
        {
            Polygon(Ring(0, 0, 100, 0, 100, 100, 0, 100)),
            Polygon(Ring(300, 0, 500, 0, 500, 200, 300, 200)),
        }, GeometryType.MultiPolygon, SridHelper.WebMercator);

        var layer = Edit(two);

        Assert.True(layer.TryCut(Points(30, -10, 30, 110), intoFeatures: true));

        var features = SplitPieces.Of(two, layer.GetFinalFixedGeometry(), layer.Options.PartFeatures)!;

        // the kept feature: the bigger piece of the cut square with the big square (both were the feature); the
        // new one: the smaller piece
        Assert.Equal(2, features.Count);
        Assert.Equal(40000 + 7000, Area(features[0]), 6);
        Assert.Equal(3000, Area(features[1]), 6);
    });
}
