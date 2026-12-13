using System.Collections.Generic;
using System.Linq;
using System.Windows;

using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The ring menu of an edit without the mouse: a click on a group runs its default and remembers the action used,
/// a group with no default opens, "More" opens the list of what did not fit, and Back steps out.
/// </summary>
[Collection(WpfCollection.Name)]
public class RingMenuViewTest
{
    private static readonly Size Map = new(800, 600);

    private static (RingMenuView Ring, List<string> Ran, EditMenuDefaults Defaults) Make(params EditMenuItem[] items)
    {
        var defaults = new EditMenuDefaults();

        var ring = new RingMenuView(new EditMenu(items) { Kind = EditMenuKind.Ring, MoreText = "More" }, new Point(400, 300), Map, defaults);

        return (ring, new List<string>(), defaults);
    }

    private static EditMenuItem Action(List<string> ran, string text, bool danger = false)
        => new(text, null, () => ran.Add(text)) { IsDanger = danger };

    [Fact]
    public void AClickOnAGroup_RunsItsDefault_AndAnActionChosenInsideBecomesTheDefault() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var ran = new List<string>();

        var parts = Action(ran, "parts");
        var features = Action(ran, "features");
        var split = new EditMenuItem("split", null, new[] { parts, features }) { Id = "split" };

        var (ring, _, defaults) = Make(split, Action(ran, "delete", danger: true));

        var closed = 0;

        ring.Closed = () => closed++;

        Assert.NotNull(ring.ButtonOf(split));

        ring.Choose(split);

        Assert.Equal(new[] { "parts" }, ran);
        Assert.Equal(1, closed);

        // shown, then one chosen: it is what the group runs from now on
        ring.Open(split);

        Assert.Same(split, ring.OpenGroup);
        Assert.NotNull(ring.ButtonOf(features));

        ring.Choose(features);

        Assert.Same(features, defaults.DefaultOf(split));

        ring.Choose(split);

        Assert.Equal(new[] { "parts", "features", "features" }, ran);
    });

    [Fact]
    public void AGroupThatOnlyRemoves_OpensOnAClick_InsteadOfRunningAnything() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var ran = new List<string>();

        var group = new EditMenuItem("remove", null, new[] { Action(ran, "a", danger: true), Action(ran, "b", danger: true) });

        var (ring, _, _) = Make(group);

        ring.Choose(group);

        Assert.Empty(ran);
        Assert.Same(group, ring.OpenGroup);

        Assert.True(ring.Back());
        Assert.Null(ring.OpenGroup);
        Assert.False(ring.Back());
    });

    [Fact]
    public void EightActions_SixButtons_MoreOpensTheRestInAList() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var ran = new List<string>();

        var items = Enumerable.Range(0, 8).Select(i => Action(ran, $"a{i}")).ToArray();

        var (ring, _, _) = Make(items);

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
