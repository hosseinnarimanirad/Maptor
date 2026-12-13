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
/// Parts of the edited line joined back into one: at the point where two meet, or all touching parts at once; undo,
/// junctions, and which feature a joined part belongs to. Synthetic Web Mercator geometries, no mouse.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditableFeatureLayerJoinTest
{
    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, SridHelper.WebMercator);

    private static Geometry<Point> Lines(params Geometry<Point>[] lines)
        => Geometry<Point>.Create(lines.ToList(), GeometryType.MultiLineString, SridHelper.WebMercator);

    private static void Run(System.Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(body);

    private static EditableFeatureLayer Edit(Geometry<Point> geometry, bool canSplit = true)
    {
        var layer = new EditableFeatureLayer("edit", geometry.Clone(), Transform.Identity, d => d, (_, _) => { }, EditableFeatureLayerOptions.CreateDefaultForEditing(true, true))
        {
            PieceOwnerId = "57",
            CanSplit = canSplit,
        };

        layer.GetPath(Transform.Identity);

        return layer;
    }

    private static (double, double)[][] Parts(EditableFeatureLayer layer)
    {
        var geometry = layer.GetLastGeometry();

        var parts = geometry.Points is not null ? new[] { geometry } : geometry.Geometries.ToArray();

        return parts.Select(g => g.Points.Select(p => (p.X, p.Y)).ToArray()).ToArray();
    }

    private static Locateable VertexAt(EditableFeatureLayer layer, double x, double y, int which = 0)
        => layer.GetVertices().Items.Where(v => v.X == x && v.Y == y).ElementAt(which);

    [Fact]
    public void ASplitLine_IsJoinedBackAtItsCut_IntoTheLineItWas_AndCtrlZCutsItAgain() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0), (100, 100), (200, 100)));

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[2]));
        Assert.Equal(2, layer.PartCount);

        // the cut point is there twice: the end of the first part and the start of the second
        var atCut = VertexAt(layer, 100, 100, 1);

        Assert.True(layer.CanJoinAt(atCut));
        Assert.True(layer.TryJoinAt(atCut));

        Assert.Equal(1, layer.PartCount);
        Assert.Equal(GeometryType.LineString, layer.GetLastGeometry().Type);
        Assert.Equal(new[] { (0.0, 0.0), (100.0, 0.0), (100.0, 100.0), (200.0, 100.0) }, Parts(layer)[0]);

        Assert.True(layer.TryUndo());

        Assert.Equal(2, layer.PartCount);
    });

    [Fact]
    public void AMultiLine_StaysAMultiLine_WhenItsPartsBecomeOne() => Run(() =>
    {
        var layer = Edit(Lines(Line((0, 0), (100, 0)), Line((200, 0), (100, 0))));

        Assert.True(layer.TryJoinAt(VertexAt(layer, 100, 0)));

        Assert.Equal(GeometryType.MultiLineString, layer.GetLastGeometry().Type);
        Assert.Equal(new[] { (0.0, 0.0), (100.0, 0.0), (200.0, 0.0) }, Parts(layer)[0]);
    });

    [Fact]
    public void NotOffered_InAnEditThatMayNotSplit_AtAnInnerVertex_OrAtAJunctionOfThree() => Run(() =>
    {
        var two = Lines(Line((0, 0), (100, 0)), Line((100, 0), (200, 0)));

        Assert.False(Edit(two, canSplit: false).CanJoinAt(VertexAt(Edit(two, canSplit: false), 100, 0)));

        var inner = Edit(Lines(Line((0, 0), (50, 0), (100, 0)), Line((100, 0), (200, 0))));

        Assert.False(inner.CanJoinAt(VertexAt(inner, 50, 0)));

        var three = Edit(Lines(Line((0, 0), (100, 0)), Line((100, 0), (200, 0)), Line((100, 0), (100, 100))));

        Assert.False(three.CanJoinAt(VertexAt(three, 100, 0)));
        Assert.False(three.CanJoinTouchingParts);

        // ends close by, but not at the same place
        var apart = Edit(Lines(Line((0, 0), (100, 0)), Line((100.001, 0), (200, 0))));

        Assert.False(apart.CanJoinAt(VertexAt(apart, 100, 0)));
        Assert.False(apart.CanJoinTouchingParts);
    });

    [Fact]
    public void JoinTouchingParts_JoinsEveryPairThatMeets_AndSaysWhatItGives() => Run(() =>
    {
        // five parts: three in a chain, two in another
        var layer = Edit(Lines(
            Line((0, 0), (100, 0)),
            Line((300, 0), (400, 0)),
            Line((100, 0), (200, 0)),
            Line((400, 0), (500, 0)),
            Line((200, 0), (200, 100))));

        Assert.True(layer.CanJoinTouchingParts);
        Assert.Contains("5", layer.JoinOutcome);
        Assert.Contains("2", layer.JoinOutcome);

        Assert.True(layer.JoinTouchingPartsCommand.CanExecute(null));
        layer.JoinTouchingPartsCommand.Execute(null);

        Assert.Equal(2, layer.PartCount);
        Assert.Equal(new[] { (0.0, 0.0), (100.0, 0.0), (200.0, 0.0), (200.0, 100.0) }, Parts(layer)[0]);
        Assert.Equal(new[] { (300.0, 0.0), (400.0, 0.0), (500.0, 0.0) }, Parts(layer)[1]);

        Assert.False(layer.CanJoinTouchingParts);
        Assert.Equal(string.Empty, layer.JoinOutcome);

        // one step of undo for all of it
        Assert.True(layer.TryUndo());

        Assert.Equal(5, layer.PartCount);
    });

    [Fact]
    public void ANewPiece_JoinedToTheKeptOne_GoesBackIntoTheFeatureThatKeepsTheId() => Run(() =>
    {
        var layer = Edit(Line((0, 0), (100, 0), (300, 0)));

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1], intoFeatures: true));
        Assert.True(layer.HasPieces);

        Assert.True(layer.TryJoinAt(VertexAt(layer, 100, 0)));

        // one line, one feature: nothing told apart any more
        Assert.Equal(1, layer.PartCount);
        Assert.False(layer.HasPieces);
        Assert.Empty(layer.Options.PartFeatures);

        // undo gives the two features back with the cut
        Assert.True(layer.TryUndo());

        Assert.True(layer.HasPieces);
        Assert.Equal(2, layer.Pieces.Select(p => p.Feature).Distinct().Count());
    });

    [Fact]
    public void TwoNewPieces_Joined_AreOneNewFeature_AndTheKeptOneStays() => Run(() =>
    {
        // 300 long, cut into features at 200 and at 250: kept 0-200, new 200-250, new 250-300
        var layer = Edit(Line((0, 0), (200, 0), (250, 0), (300, 0)));

        Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1], intoFeatures: true));
        Assert.True(layer.TrySplitAt(VertexAt(layer, 250, 0), intoFeatures: true));

        Assert.Equal(3, layer.Pieces.Select(p => p.Feature).Distinct().Count());

        Assert.True(layer.TryJoinAt(VertexAt(layer, 250, 0)));

        Assert.Equal(2, layer.PartCount);
        Assert.Equal(2, layer.Pieces.Select(p => p.Feature).Distinct().Count());
        Assert.True(layer.Pieces.Single(p => p.IsKept).Part == 0);
    });
}
