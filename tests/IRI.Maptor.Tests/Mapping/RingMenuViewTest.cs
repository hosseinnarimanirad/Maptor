using System.Collections.Generic;
using System.Linq;
using System.Windows;

using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The ring menu of an edit without the mouse: a click on a group shows its actions and runs nothing,
/// "More" opens the list of what did not fit, and Back steps out.
/// </summary>
[Collection(WpfCollection.Name)]
public class RingMenuViewTest
{
    private static readonly Size Map = new(800, 600);

    private static RingMenuView Make(params EditMenuItem[] items)
        => new(new EditMenu(items) { Kind = EditMenuKind.Ring, MoreText = "More" }, new Point(400, 300), Map);

    private static EditMenuItem Action(List<string> ran, string text, bool danger = false)
        => new(text, null, () => ran.Add(text)) { IsDanger = danger };

    [Fact]
    public void AClickOnAGroup_ShowsItsActionsAndRunsNothing_AnActionOfItRunsAndCloses() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var ran = new List<string>();

        var parts = Action(ran, "parts");
        var features = Action(ran, "features");
        var split = new EditMenuItem("split", null, new[] { parts, features }) { Id = "split" };

        var ring = Make(split, Action(ran, "delete", danger: true));

        var closed = 0;

        ring.Closed = () => closed++;

        Assert.NotNull(ring.ButtonOf(split));

        ring.Choose(split);

        Assert.Empty(ran);
        Assert.Equal(0, closed);
        Assert.Same(split, ring.OpenGroup);
        Assert.NotNull(ring.ButtonOf(features));

        // a second click on the group leaves its actions shown
        ring.Choose(split);

        Assert.Same(split, ring.OpenGroup);

        ring.Choose(features);

        Assert.Equal(new[] { "features" }, ran);
        Assert.Equal(1, closed);

        // nothing is remembered: the next ring opens the group again
        var next = Make(split);

        next.Choose(split);

        Assert.Equal(new[] { "features" }, ran);
        Assert.Same(split, next.OpenGroup);

        Assert.True(next.Back());
        Assert.Null(next.OpenGroup);
        Assert.False(next.Back());
    });

    [Fact]
    public void EightActions_SixButtons_MoreOpensTheRestInAList() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var ran = new List<string>();

        var items = Enumerable.Range(0, 8).Select(i => Action(ran, $"a{i}")).ToArray();

        var ring = Make(items);

        Assert.Equal(5, items.Count(i => ring.ButtonOf(i) is not null));
        Assert.NotNull(ring.MoreButton);
        Assert.Null(ring.MoreList);

        ring.OpenMore();

        Assert.NotNull(ring.MoreList);
        Assert.Equal(new[] { "a5", "a6", "a7" }, ring.MoreList!.Menu.Items.Select(i => i.Text));

        // a line of the list runs like a button
        var closed = 0;

        ring.Closed = () => closed++;

        ring.MoreList.Choose(ring.MoreList.Menu.Items[1]);

        Assert.Equal(new[] { "a6" }, ran);
        Assert.Equal(1, closed);

        // Back closes the list first
        Assert.True(ring.Back());
        Assert.Null(ring.MoreList);
    });
}
