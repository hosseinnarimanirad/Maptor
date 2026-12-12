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
/// What the pieces of a cut line become, shown before the edit is accepted: the tags and colours, the piece that
/// keeps the ID, a part taken out of a line that stays one feature, and what the edit's caller gets from it.
/// Synthetic Web Mercator geometries, no mouse.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerPiecesTest
{
    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static void Run(System.Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(body);

    private static string Text(string key) => LocalizationManager.Instance[key];

    /// <summary>A line cut twice: pieces of 100, 200 and 50, in the order of the line.</summary>
    private static (EditableFeatureLayer Layer, Geometry<Point> Before) CutTwice(string? id = "57", bool canSplit = true)
    {
        var before = Line((0, 0), (100, 0), (300, 0), (300, 50));

        var layer = new EditableFeatureLayer("edit", before.Clone(), Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true))
        {
            PieceOwnerId = id,
            CanSplit = canSplit,
        };

        if (canSplit)
        {
            Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));

            // the vertices are now 0,1 | 2,3,4: the fourth is (300, 0)
            Assert.True(layer.TrySplitAt(layer.GetVertices().Items[3]));

            Assert.Equal(3, layer.PartCount);
        }

        // the screen path, as the map asks for it
        layer.GetPath(Transform.Identity);

        return (layer, before);
    }

    [Fact]
    public void SeparatePieces_HaveATagEach_TheLongestKeepsTheId() => Run(() =>
    {
        var (layer, _) = CutTwice();

        Assert.True(layer.Options.SeparatePieces);
        Assert.Equal(1, layer.KeeperPartIndex);
        Assert.Equal(1, layer.Options.KeeperPartIndex);

        var tags = layer.PieceTagTexts;

        Assert.Equal(new[] { 0, 1, 2 }, tags.Select(t => t.Part));
        Assert.Equal(new[] { false, true, false }, tags.Select(t => t.IsKeeper));
        Assert.Equal(string.Format(Text("mapPanel_edit_pieceKeepsId"), "57"), tags[1].Text);
        Assert.Equal(Text("mapPanel_edit_pieceNew"), tags[0].Text);

        // a colour for each piece
        Assert.Equal(3, layer.GetPiecePaths().Count);
        Assert.Equal(3, layer.Pieces.Select(p => p.BrushKey).Distinct().Count());

        Assert.Equal(string.Format(Text("mapPanel_edit_piecesOutcomeSeparate"), 2), layer.PiecesOutcome);
    });

    [Fact]
    public void AGeometryWithNoId_IsTaggedKept() => Run(() =>
    {
        var (layer, _) = CutTwice(id: null);

        Assert.Equal(Text("mapPanel_edit_pieceKept"), layer.PieceTagTexts.Single(t => t.IsKeeper).Text);
    });

    [Fact]
    public void AnEditThatMayNotSplit_ShowsNoPieces() => Run(() =>
    {
        var (layer, _) = CutTwice(canSplit: false);

        Assert.Empty(layer.Pieces);
        Assert.Empty(layer.PieceTagTexts);
        Assert.Empty(layer.GetPiecePaths());
        Assert.Equal(string.Empty, layer.PiecesOutcome);
        Assert.False(layer.TrySetKeeper(0));
    });

    [Fact]
    public void AChosenPiece_KeepsTheId_AlsoAfterAnotherCut_AndComesFirstForTheCaller() => Run(() =>
    {
        var (layer, before) = CutTwice();

        var refreshes = 0;

        layer.RequestRefresh = _ => refreshes++;

        Assert.True(layer.TrySetKeeper(0));

        Assert.Equal(0, layer.KeeperPartIndex);
        Assert.Equal(0, layer.Options.KeeperPartIndex);
        Assert.True(layer.PieceTagTexts[0].IsKeeper);
        Assert.False(layer.PieceTagTexts[1].IsKeeper);
        Assert.True(refreshes > 0);

        var pieces = SplitPieces.Of(before, layer.GetLastGeometry(), layer.Options);

        Assert.NotNull(pieces);
        Assert.Equal(3, pieces!.Count);
        Assert.Equal(new[] { (0d, 0d), (100d, 0d) }, pieces[0].Points.Select(p => (p.X, p.Y)));

        // the others follow, the longest first
        Assert.Equal(200, pieces[1].GetEuclideanLength(), 6);

        // a part beyond the pieces is none of them
        Assert.False(layer.TrySetKeeper(3));
    });

    [Fact]
    public void OneFeature_HasOneColourAndOneTag_AndAPartCanBeTakenOutAndPutBack() => Run(() =>
    {
        var (layer, before) = CutTwice();

        layer.Options.SeparatePieces = false;

        Assert.Single(layer.PieceTagTexts);
        Assert.Contains(string.Format(Text("mapPanel_edit_pieceParts"), 3), layer.PieceTagTexts[0].Text);
        Assert.Single(layer.Pieces.Select(p => p.BrushKey).Distinct());
        Assert.All(layer.Pieces, p => Assert.True(p.IsKept));
        Assert.Null(SplitPieces.Of(before, layer.GetLastGeometry(), layer.Options));

        // the choice of a piece is for separate features
        Assert.False(layer.TrySetKeeper(0));

        // the short piece becomes a feature of its own; the other two stay together
        Assert.True(layer.TryMakeFeature(2));
        Assert.False(layer.TryMakeFeature(2));

        Assert.Equal(new[] { 2 }, layer.Options.DetachedPartIndexes);
        Assert.Equal(new[] { true, true, false }, layer.Pieces.Select(p => p.IsKept));
        Assert.Equal(2, layer.PieceTagTexts.Count);
        Assert.Equal(2, layer.Pieces.Select(p => p.BrushKey).Distinct().Count());

        var pieces = SplitPieces.Of(before, layer.GetLastGeometry(), layer.Options);

        Assert.NotNull(pieces);
        Assert.Equal(2, pieces!.Count);
        Assert.Equal(GeometryType.MultiLineString, pieces[0].Type);
        Assert.Equal(2, pieces[0].Geometries.Count);
        Assert.Equal(GeometryType.LineString, pieces[1].Type);
        Assert.Equal(50, pieces[1].GetEuclideanLength(), 6);

        // one more can go, the last cannot
        Assert.True(layer.TryMakeFeature(0));
        Assert.False(layer.TryMakeFeature(1));

        var single = SplitPieces.Of(before, layer.GetLastGeometry(), layer.Options);

        Assert.Equal(3, single!.Count);
        Assert.Equal(GeometryType.LineString, single[0].Type);
        Assert.Equal(200, single[0].GetEuclideanLength(), 6);

        // back in
        Assert.True(layer.TryRejoin(0));
        Assert.True(layer.TryRejoin(2));
        Assert.False(layer.TryRejoin(2));

        Assert.Empty(layer.Options.DetachedPartIndexes);
        Assert.Null(SplitPieces.Of(before, layer.GetLastGeometry(), layer.Options));
    });

    [Fact]
    public void TheListOfParts_ShowsWhatEachBecomes_AndItsButtonActsOnTheSelectedOne() => Run(() =>
    {
        var (layer, _) = CutTwice();

        var editor = new GeometryEditorViewModel(layer);

        // after the next change of the geometry the list is in step; a choice also brings it up to date
        Assert.True(layer.TrySetKeeper(1));

        Assert.Equal(3, editor.PartNodes.Count);
        Assert.All(editor.PartNodes, n => Assert.True(n.IsPiece));
        Assert.Equal(new[] { false, true, false }, editor.PartNodes.Select(n => n.IsPieceKept));
        Assert.Equal(Text("mapPanel_edit_pieceNew"), editor.PartNodes[2].PieceText);

        // the piece that keeps the ID has nothing to offer; another has "Keep ID here"
        editor.SelectedPartNode = editor.PartNodes[1];
        Assert.False(editor.HasPieceAction);

        editor.SelectedPartNode = editor.PartNodes[2];
        Assert.True(editor.HasPieceAction);
        Assert.Equal(Text("geometryDetails_pieces_keepIdHere"), editor.PieceActionText);

        editor.PieceActionCommand.Execute(null);

        Assert.Equal(2, layer.KeeperPartIndex);
        Assert.True(editor.PartNodes[2].IsPieceKept);
        Assert.False(editor.HasPieceAction);

        // one feature: the same button takes the part out, then puts it back
        layer.Options.SeparatePieces = false;

        editor.SelectedPartNode = editor.PartNodes[0];
        Assert.Equal(Text("geometryDetails_pieces_makeFeature"), editor.PieceActionText);

        editor.PieceActionCommand.Execute(null);

        Assert.Equal(new[] { 0 }, layer.Options.DetachedPartIndexes);
        Assert.False(editor.PartNodes[0].IsPieceKept);
        Assert.Equal(Text("geometryDetails_pieces_rejoin"), editor.PieceActionText);

        editor.PieceActionCommand.Execute(null);

        Assert.Empty(layer.Options.DetachedPartIndexes);
    });
}
