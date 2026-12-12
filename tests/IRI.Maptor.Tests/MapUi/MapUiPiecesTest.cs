using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// The tags that say what the pieces of a cut line become, on a real map with the real mouse (see
/// <see cref="MapUiHost"/>): they run only when <c>MAPTOR_UI_TEST</c> is 1.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiPiecesTest
{
    private static void Plain(MapSettings settings)
    {
        settings.Snapping_ShowGuides = false;
        settings.Snapping_ShowCursorBox = false;
    }

    private static List<PieceTag> TagsOnMap(MapUiHost host)
    {
        var tags = new List<PieceTag>();

        host.CountInMap<PieceTag>(tag => { tags.Add(tag); return true; });

        // from left to right on the map
        return tags.OrderBy(t => t.TranslatePoint(new WpfPoint(0, 0), host.Map).X).ToList();
    }

    [Fact]
    public void ALineCutIntoFeatures_ShowsATagOnEach_AClickOnANewTagMovesTheId_AndOneFeatureShowsNone()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            host.ViewModel.SketchBar.Snapping.IsEnabled = false;

            // pieces of 150, 250 and 100 pixels once it is cut at its two inner vertices
            var onMap = new[] { new WpfPoint(150, 300), new WpfPoint(300, 300), new WpfPoint(550, 300), new WpfPoint(550, 400) };

            var line = Geometry<Point>.Create(onMap.Select(host.ToMap).ToList(), GeometryType.LineString, SridHelper.WebMercator);

            var editing = host.ViewModel.EditAsync(line, null, new GeometryEditSubject("lines", "57") { CanSplit = true });

            host.WaitFor(() => host.Map.CurrentEditingLayer is not null, "the edit did not start");
            host.Pump(300);

            var layer = host.Map.CurrentEditingLayer!;

            // one line: no tags
            Assert.Empty(TagsOnMap(host));

            // cut into parts: one feature still, no tags
            Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1]));
            host.Pump(400);

            Assert.Empty(TagsOnMap(host));

            Assert.True(layer.TryUndo());

            // cut into features, twice
            Assert.True(layer.TrySplitAt(layer.GetVertices().Items[1], intoFeatures: true));
            Assert.True(layer.TrySplitAt(layer.GetVertices().Items[3], intoFeatures: true));
            host.Pump(400);

            var tags = TagsOnMap(host);

            Assert.Equal(3, tags.Count);
            Assert.Equal(new[] { false, true, false }, tags.Select(t => t.IsKeeper));
            Assert.Contains("57", tags[1].Text);
            Assert.Equal(1, layer.KeeperPartIndex);

            host.Snapshot("pieces-tags");

            // a click on the "new" tag of the first piece: it keeps the ID, and nothing else happens to the line
            var before = layer.GetLastGeometry().TotalNumberOfPoints;

            var chip = tags[0].TranslatePoint(new WpfPoint(tags[0].ActualWidth / 2, (tags[0].ActualHeight - 9) / 2), host.Map);

            host.Click(chip);
            host.Pump(400);

            Assert.Equal(0, layer.KeeperPartIndex);
            Assert.Equal(before, layer.GetLastGeometry().TotalNumberOfPoints);
            Assert.Equal(3, layer.PartCount);

            tags = TagsOnMap(host);

            Assert.Equal(new[] { true, false, false }, tags.Select(t => t.IsKeeper));

            // the map did not pan under the click
            var first = host.OnMap(layer.GetLastGeometry().Geometries[0].Points[0]);

            Assert.InRange(first.X, 149, 151);
            Assert.InRange(first.Y, 299, 301);

            host.Snapshot("pieces-keeper");

            // the last piece put back into the feature that keeps the ID: two features, two tags
            Assert.True(layer.TryRejoin(2));
            host.Pump(400);

            Assert.Equal(2, TagsOnMap(host).Count);

            host.Snapshot("pieces-part-back");

            // the middle one too: one feature of three parts, nothing shown
            Assert.True(layer.TryRejoin(1));
            host.Pump(400);

            Assert.Empty(TagsOnMap(host));

            layer.CancelEditingCommand.Execute(null);

            host.Await(editing, "the edit was not cancelled");

            Assert.Empty(TagsOnMap(host));
        }, Plain);
    }
}
