using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A line cut into features in an edit: which feature each part is in, shown before the edit is accepted (colours
/// and tags), the feature that keeps the ID, a part taken out or put back, undo, and what the edit's caller gets.
/// Synthetic Web Mercator geometries, no mouse.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerPiecesTest
{
    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static void Run(System.Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(body);

    private static string Text(string key) => LocalizationManager.Instance[key];

    private static readonly Geometry<Point> Whole = Line((0, 0), (100, 0), (300, 0), (300, 50));

    private static EditableFeatureLayer Edit(Geometry<Point> geometry, string? id = "57", bool canSplit = true)
    {
        var layer = new EditableFeatureLayer("edit", geometry.Clone(), Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true))
        {
            PieceOwnerId = id,
            CanSplit = canSplit,
        };

        // the screen path, as the map asks for it
        layer.GetPath(Transform.Identity);

        return layer;
    }

    /// <summary>
    /// The line cut at its two inner vertices, into pieces of 100, 200 and 50 in the order of the line: the first
    /// cut into features, the second as <paramref name="secondIntoFeatures"/> says.
    /// </summary>
    private static EditableFeatureLayer CutTwice(bool secondIntoFeatures, string? id = "57")
    {
        var layer = Edit(Whole, id);

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1], intoFeatures: true));

        // the vertices are now 0,1 | 2,3,4: the fourth is (300, 0)
        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[3], secondIntoFeatures));

        Assert.Equal(3, layer.PartCount);

        layer.GetPath(Transform.Identity);

        return layer;
    }

    [Fact]
    public void CutIntoFeatures_TheLongerSideKeepsTheId_AndEachFeatureHasATagAndAColour() => Run(() =>
    {
        var layer = Edit(Whole);

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1], intoFeatures: true));

        layer.GetPath(Transform.Identity);

        // 100 | 250: the second keeps the ID
        Assert.Equal(new[] { 1, 0 }, layer.Options.PartFeatures);
        Assert.Equal(new[] { false, true }, layer.Pieces.Select(p => p.IsKept));
        Assert.Equal(1, layer.KeeperPartIndex);

        var tags = layer.PieceTagTexts;

        Assert.Equal(2, tags.Count);
        Assert.Equal(Text("mapPanel_edit_pieceNew"), tags[0].Text);
        Assert.Equal(string.Format(Text("mapPanel_edit_pieceKeepsId"), "57"), tags[1].Text);
        Assert.True(tags[1].IsKeeper);

        Assert.Equal(2, layer.GetPiecePaths().Count);
        Assert.Equal(2, layer.Pieces.Select(p => p.BrushKey).Distinct().Count());
        Assert.Equal(string.Format(Text("mapPanel_edit_piecesOutcomeSeparate"), 1), layer.PiecesOutcome);
    });

    [Fact]
    public void AGeometryWithNoId_IsTaggedKept() => Run(() =>
    {
        var layer = CutTwice(secondIntoFeatures: true, id: null);

        Assert.Equal(Text("mapPanel_edit_pieceKept"), layer.PieceTagTexts.Single(t => t.IsKeeper).Text);
    });

    [Fact]
    public void ACutIntoParts_AfterACutIntoFeatures_KeepsBothHalvesInTheirFeature() => Run(() =>
    {
        // 100 (new) | 200 + 50 (keep the ID, two parts)
        var layer = CutTwice(secondIntoFeatures: false);

        Assert.Equal(new[] { 1, 0, 0 }, layer.Options.PartFeatures);

        // two features: two tags, the one of the feature of two parts says so and stands on its longer part
        var tags = layer.PieceTagTexts;

        Assert.Equal(2, tags.Count);
        Assert.Equal(1, tags[1].Part);
        Assert.Contains(string.Format(Text("mapPanel_edit_pieceParts"), 2), tags[1].Text);

        // a colour for each feature, not for each part
        Assert.Equal(3, layer.GetPiecePaths().Count);
        Assert.Equal(2, layer.Pieces.Select(p => p.BrushKey).Distinct().Count());

        var features = SplitPieces.Of(Whole, layer.GetLastGeometry(), layer.Options.PartFeatures);

        Assert.Equal(2, features!.Count);
        Assert.Equal(GeometryType.MultiLineString, features[0].Type);
        Assert.Equal(2, features[0].Geometries.Count);
        Assert.Equal(GeometryType.LineString, features[1].Type);
        Assert.Equal(100, features[1].GetEuclideanLength(), 6);
    });

    [Fact]
    public void AClickedFeature_KeepsTheId_AndComesFirstForTheCaller() => Run(() =>
    {
        // 100 | 200 | 50, three features; the one of 200 keeps the ID
        var layer = CutTwice(secondIntoFeatures: true);

        Assert.Equal(new[] { 1, 0, 2 }, layer.Options.PartFeatures);

        var colours = layer.Pieces.Select(p => p.BrushKey).ToList();

        var refreshes = 0;

        layer.RequestRefresh = _ => refreshes++;

        Assert.True(layer.TrySetKeeper(0));
        Assert.False(layer.TrySetKeeper(0));

        Assert.Equal(0, layer.KeeperPartIndex);
        Assert.Equal(new[] { 0, 1, 2 }, layer.Options.PartFeatures);
        Assert.True(refreshes > 0);

        // a feature keeps its colour when another keeps the ID
        Assert.Equal(colours, layer.Pieces.Select(p => p.BrushKey));

        var features = SplitPieces.Of(Whole, layer.GetLastGeometry(), layer.Options.PartFeatures);

        Assert.Equal(3, features!.Count);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d) }, features[0].Points.Select(p => (p.X, p.Y)));
        Assert.Equal(200, features[1].GetEuclideanLength(), 6);

        // a part beyond the parts is none of them
        Assert.False(layer.TrySetKeeper(3));
    });

    [Fact]
    public void UntouchedParts_GoWithTheFeatureThatKeepsTheId() => Run(() =>
    {
        // a line of two parts: the first is cut into features (30 | 70), the second is not touched
        var parts = new[] { Line((0, 0), (30, 0), (100, 0)), Line((0, 50), (40, 50)) }.ToList();

        var before = Geometry<Point>.Create(parts, GeometryType.MultiLineString, SridHelper.WebMercator);

        var layer = Edit(before);

        Assert.Empty(layer.Pieces);

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1], intoFeatures: true));

        // 30 (new) | 70 (keeps the ID) | the untouched part, with the ID
        Assert.Equal(new[] { 1, 0, 0 }, layer.Options.PartFeatures);

        // the ID goes to the short side: the untouched part follows it
        Assert.True(layer.TrySetKeeper(0));

        Assert.Equal(new[] { 0, 1, 0 }, layer.Options.PartFeatures);

        var features = SplitPieces.Of(before, layer.GetLastGeometry(), layer.Options.PartFeatures);

        Assert.Equal(2, features!.Count);
        Assert.Equal(GeometryType.MultiLineString, features[0].Type);
        Assert.Equal(GeometryType.LineString, features[1].Type);
        Assert.Equal(70, features[1].GetEuclideanLength(), 6);
    });

    [Fact]
    public void UndoAndRedo_TakeTheFeaturesWithTheGeometry() => Run(() =>
    {
        var layer = CutTwice(secondIntoFeatures: true);

        Assert.True(layer.TryUndo());

        // the first cut only: 100 | 250
        Assert.Equal(new[] { 1, 0 }, layer.Options.PartFeatures);

        Assert.True(layer.TryUndo());

        Assert.Equal(1, layer.PartCount);
        Assert.Empty(layer.Pieces);
        Assert.Empty(layer.PieceTagTexts);

        Assert.True(layer.TryRedo());
        Assert.True(layer.TryRedo());

        Assert.Equal(new[] { 1, 0, 2 }, layer.Options.PartFeatures);
    });

    [Fact]
    public void APartCanBeTakenOutOfALineOfParts_AndPutBack() => Run(() =>
    {
        // one feature of three parts
        var layer = Edit(Whole);

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));
        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[3]));

        Assert.Empty(layer.Pieces);
        Assert.False(layer.TrySetKeeper(0));
        Assert.False(layer.TryRejoin(0));

        // the short part becomes a feature of its own; the other two stay together and keep the ID
        Assert.True(layer.TryMakeFeature(2));

        Assert.Equal(new[] { 0, 0, 1 }, layer.Options.PartFeatures);
        Assert.Equal(2, layer.PieceTagTexts.Count);

        // it is the only part of its feature now
        Assert.False(layer.TryMakeFeature(2));

        // the ID goes to it: the other two are the new feature (they do not follow, or nothing would be left)
        Assert.True(layer.TrySetKeeper(2));

        Assert.Equal(new[] { 1, 1, 0 }, layer.Options.PartFeatures);

        // back together: one feature, nothing shown
        Assert.True(layer.TryRejoin(0));
        Assert.True(layer.TryRejoin(1));

        Assert.Empty(layer.Pieces);
        Assert.Empty(layer.Options.PartFeatures);
        Assert.Null(SplitPieces.Of(Whole, layer.GetLastGeometry(), layer.Options.PartFeatures));
    });

    [Fact]
    public void EveryPartCanBecomeAFeatureAtOnce_AndTheLineOneFeatureAgain() => Run(() =>
    {
        // one feature of three parts: 100, 200 and 50
        var layer = Edit(Whole);

        Assert.False(layer.CanSeparateAllParts);

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));
        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[3]));

        Assert.True(layer.CanSeparateAllParts);
        Assert.False(layer.HasPieces);
        Assert.False(layer.TryJoinAllParts());

        Assert.True(layer.TrySeparateAllParts());

        // the longest keeps the ID
        Assert.Equal(new[] { 1, 0, 2 }, layer.Options.PartFeatures);
        Assert.Equal(3, layer.PieceTagTexts.Count);
        Assert.False(layer.CanSeparateAllParts);
        Assert.False(layer.TrySeparateAllParts());

        // a colour for each part is left for the caller, and each feature knows its first part
        Assert.Equal(3, layer.Options.PartColors.Count);

        var features = SplitPieces.WithFirstParts(Whole, layer.GetLastGeometry(), layer.Options.PartFeatures);

        Assert.Equal(new[] { 1, 0, 2 }, features!.Select(feature => feature.FirstPart));

        // two parts together again: "each part a feature" has something to do once more
        Assert.True(layer.TryRejoin(0));
        Assert.True(layer.CanSeparateAllParts);

        Assert.True(layer.TryJoinAllParts());

        Assert.Equal(3, layer.PartCount);
        Assert.Empty(layer.Pieces);
        Assert.Empty(layer.Options.PartFeatures);
        Assert.Empty(layer.Options.PartColors);
    });

    [Fact]
    public void AnEditThatMayNotSplit_HasNoFeatures() => Run(() =>
    {
        var parts = new[] { Line((0, 0), (100, 0)), Line((0, 50), (40, 50)) }.ToList();

        var layer = Edit(Geometry<Point>.Create(parts, GeometryType.MultiLineString, SridHelper.WebMercator), canSplit: false);

        Assert.False(layer.TryMakeFeature(1));
        Assert.Empty(layer.Pieces);
        Assert.Empty(layer.GetPiecePaths());
    });

    [Fact]
    public void TheListOfParts_ShowsWhatEachBecomes_AndItsButtonsActOnTheSelectedOne() => Run(() =>
    {
        var layer = Edit(Whole);

        var editor = new GeometryEditorViewModel(layer);

        // one feature of three parts: nothing is marked, and a part can be made a feature
        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));
        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[3]));

        Assert.Equal(3, editor.PartNodes.Count);
        Assert.All(editor.PartNodes, n => Assert.False(n.IsPiece));

        editor.SelectedPartNode = editor.PartNodes[2];

        Assert.True(editor.CanMakeFeature);
        Assert.False(editor.IsSelectedPieceNew);

        editor.MakeFeatureCommand.Execute(null);

        Assert.Equal(new[] { 0, 0, 1 }, layer.Options.PartFeatures);
        Assert.All(editor.PartNodes, n => Assert.True(n.IsPiece));
        Assert.Equal(new[] { true, true, false }, editor.PartNodes.Select(n => n.IsPieceKept));
        Assert.Equal(Text("mapPanel_edit_pieceNew"), editor.PartNodes[2].PieceText);

        // the new feature: keep the ID here, or back into the feature
        Assert.True(editor.IsSelectedPieceNew);
        Assert.False(editor.CanMakeFeature);
        Assert.Equal(Text("geometryDetails_pieces_keepIdHere"), editor.KeepHereText);

        editor.KeepPieceCommand.Execute(null);

        Assert.True(editor.PartNodes[2].IsPieceKept);
        Assert.False(editor.IsSelectedPieceNew);

        editor.SelectedPartNode = editor.PartNodes[0];

        Assert.True(editor.IsSelectedPieceNew);

        editor.RejoinPieceCommand.Execute(null);

        Assert.Equal(new[] { 0, 1, 0 }, layer.Options.PartFeatures);
    });
}
