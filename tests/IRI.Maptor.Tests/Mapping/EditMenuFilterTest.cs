using System;
using MaptorIconKind = IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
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
/// The right-click menu of an edit without the advanced edit tools (the simple interface, or the application's
/// rule): the advanced actions are left out at every depth, a group keeps its other actions and goes when none is
/// left. Made-up Web Mercator shapes, no mouse: the menu is asked for as the map would.
/// </summary>
[Collection(WpfCollection.Name)]
public class EditMenuFilterTest
{
    private static EditMenuItem Item(string id, bool advanced = false) => new(id, null, () => { }) { Id = id, IsAdvanced = advanced };

    private static IEnumerable<EditMenuItem> Flat(IEnumerable<EditMenuItem> items) => items.SelectMany(i => new[] { i }.Concat(Flat(i.Children)));

    [Fact]
    public void AdvancedActions_AreLeftOut_AndAGroupKeepsTheRest()
    {
        var group = new EditMenuItem("move", "icon", new[] { Item("move.move"), Item("move.copy", advanced: true) })
        {
            Id = "move",
            Priority = 49,
            IsDanger = true,
            StartsGroup = true,
        };

        var onlyAdvanced = new EditMenuItem("more", null, new[] { Item("offset", advanced: true) }) { Id = "more" };

        var untouched = new EditMenuItem("coordinates", null, new[] { Item("show"), Item("copy") }) { Id = "coordinates" };

        var result = EditMenuFilter.WithoutAdvanced(new[] { Item("add"), Item("split", advanced: true), group, onlyAdvanced, untouched });

        Assert.Equal(new[] { "add", "move", "coordinates" }, result.Select(i => i.Id));

        var move = result[1];

        Assert.Equal(new[] { "move.move" }, move.Children.Select(i => i.Id));
        Assert.Equal(("move", "icon", 49, true, true), (move.Text, move.Icon, move.Priority, move.IsDanger, move.StartsGroup));

        // a group with nothing taken out is the same object
        Assert.Same(untouched, result[2]);
    }

    private static Geometry<Point> Square
    {
        get
        {
            var points = new List<Point> { new(0, 0), new(100, 0), new(100, 100), new(0, 100) };

            var ring = Geometry<Point>.CreatePolygonRing(points, SridHelper.WebMercator);

            return Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, SridHelper.WebMercator);
        }
    }

    private static EditMenu? MenuOnTheEdge(Func<MapCapability, bool>? capabilities, EditMenuKind kind)
    {
        var options = EditableFeatureLayerOptions.CreateDefaultForEditing(true, true);

        options.EditMenuKind = kind;

        var layer = new EditableFeatureLayer("edit", Square, Transform.Identity, d => d, (_, _) => { }, options)
        {
            PieceOwnerId = "57",
            CanSplit = true,
            RequestEditSketch = (_, _) => { },
            RequestHasCapability = capabilities,
        };

        layer.GetPath(Transform.Identity);

        EditMenu? shown = null;

        layer.RequestEditMenu = (menu, _) => shown = menu;

        layer.ShowEditOptions(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right), new Point(50, 0));

        return shown;
    }

    private static EditMenu? MenuOnTheCorner(Func<MapCapability, bool>? capabilities, EditMenuKind kind)
    {
        var options = EditableFeatureLayerOptions.CreateDefaultForEditing(true, true);

        options.EditMenuKind = kind;

        var layer = new EditableFeatureLayer("edit", Square, Transform.Identity, d => d, (_, _) => { }, options)
        {
            PieceOwnerId = "57",
            CanSplit = true,
            RequestEditSketch = (_, _) => { },
            RequestHasCapability = capabilities,
        };

        layer.GetPath(Transform.Identity);

        EditMenu? shown = null;

        layer.RequestEditMenu = (menu, _) => shown = menu;

        // the right click on a vertex handle, as the handle raises it
        var register = typeof(EditableFeatureLayer).GetMethod("RegisterMapOptionsForVertices", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

        var first = layer.GetVertices().Items.First();

        register.Invoke(layer, new object[] { new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right), new Point(first.X, first.Y), first });

        return shown;
    }

    private static EditMenu MenuOnAVertexOfALine(Func<MapCapability, bool>? capabilities, EditMenuKind kind)
    {
        var options = EditableFeatureLayerOptions.CreateDefaultForEditing(true, true);

        options.EditMenuKind = kind;

        var line = Geometry<Point>.Create(new List<Point> { new(0, 0), new(100, 0), new(100, 100) }, GeometryType.LineString, SridHelper.WebMercator);

        var layer = new EditableFeatureLayer("edit", line, Transform.Identity, d => d, (_, _) => { }, options)
        {
            PieceOwnerId = "57",
            CanSplit = true,
            RequestEditSketch = (_, _) => { },
            RequestHasCapability = capabilities,
        };

        layer.GetPath(Transform.Identity);

        EditMenu? shown = null;

        layer.RequestEditMenu = (menu, _) => shown = menu;

        var register = typeof(EditableFeatureLayer).GetMethod("RegisterMapOptionsForVertices", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

        var middle = layer.GetVertices().Items.Single(v => v.X == 100 && v.Y == 0);

        register.Invoke(layer, new object[] { new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right), new Point(middle.X, middle.Y), middle });

        return shown!;
    }

    // the name of the delete action is its text, in the language of the run
    private static string[] Ids(IEnumerable<EditMenuItem> items) => items.Select(i => i.IsDanger ? "delete" : i.Id).ToArray();

    [Theory]
    [InlineData(EditMenuKind.Ring)]
    [InlineData(EditMenuKind.List)]
    public void TheMenuOfALineVertex_GivesTheRingDeleteSplitAndTheCoordinates_TheRestIsUnderMore(EditMenuKind kind) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var items = MenuOnAVertexOfALine(_ => true, kind).Items;

        // the same actions in the same order, whichever way they are shown
        Assert.Equal(new[] { "delete", "edit.split", "edit.reshape", "edit.move", "edit.rotate", "edit.coordinates.display", "edit.coordinates.copy" }, Ids(items));

        var ring = RingMenuLayout.Arrange(items);

        Assert.Equal(new[] { "delete", "edit.split", "edit.coordinates.display", "edit.coordinates.copy" }, Ids(ring.Places.Select(p => p.Item)));
        Assert.Equal(new[] { "edit.reshape", "edit.move", "edit.rotate" }, Ids(ring.Overflow));
        Assert.Equal(RingSlot.Right, ring.MoreSlot);
    });

    [Theory]
    [InlineData(EditMenuKind.Ring)]
    [InlineData(EditMenuKind.List)]
    public void TheMenuOfALineVertex_HasNoSplit_WhereTheAdvancedToolsAreNotOffered(EditMenuKind kind) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var simple = MenuOnAVertexOfALine(c => c != MapCapability.AdvancedEditTools, kind).Items;

        Assert.Equal(new[] { "delete", "edit.move", "edit.coordinates.display", "edit.coordinates.copy" }, Ids(simple));

        // four actions: a button each, no "More"
        Assert.Null(RingMenuLayout.Arrange(simple).MoreSlot);
    });

    [Fact]
    public void TheEdgeOfAPolygon_GivesTheRingAddPointCutReshapeAndMove_RotateAndOffsetAreUnderMore() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var ring = RingMenuLayout.Arrange(MenuOnTheEdge(_ => true, EditMenuKind.Ring)!.Items);

        Assert.Equal(4, ring.Places.Count);
        Assert.Equal(new[] { "edit.cut", "edit.reshape", "edit.move" }, Ids(ring.Places.Skip(1).Select(p => p.Item)));
        Assert.Equal(new[] { "edit.rotate", "edit.offset.move" }, Ids(ring.Overflow));
    });

    [Theory]
    [InlineData(EditMenuKind.Ring)]
    [InlineData(EditMenuKind.List)]
    public void TheMenuOfAVertex_HasTheAdvancedTools_UntilTheyAreNotOffered(EditMenuKind kind) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var all = Flat(MenuOnTheCorner(_ => true, kind)!.Items).ToList();

        Assert.Contains(all, i => i.Id == "edit.cut");
        Assert.Contains(all, i => i.Id == "edit.rotate");

        var simpleMenu = MenuOnTheCorner(c => c != MapCapability.AdvancedEditTools, kind)!;

        var simple = Flat(simpleMenu.Items).ToList();

        Assert.DoesNotContain(simple, i => i.IsAdvanced);
        Assert.Contains(simple, i => i.Id == "edit.move.move");
        Assert.Contains(simple, i => i.Id == "edit.coordinates.copy");
        Assert.Contains(simple, i => i.IsDanger);

        // with the advanced ones gone every action has a button: no "More"
        Assert.Null(RingMenuLayout.Arrange(simpleMenu.Items).MoreSlot);
    });

    [Theory]
    [InlineData(EditMenuKind.Ring)]
    [InlineData(EditMenuKind.List)]
    public void TheMenuOfAnEdge_HasTheAdvancedTools_UntilTheyAreNotOffered(EditMenuKind kind) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        // no map behind the edit, and a map that offers everything: the same menu
        var bare = Flat(MenuOnTheEdge(null, kind)!.Items).Select(i => i.Id).ToList();
        var all = Flat(MenuOnTheEdge(_ => true, kind)!.Items).Select(i => i.Id).ToList();

        Assert.Equal(bare, all);
        Assert.Contains("edit.cut", all);
        Assert.Contains("edit.reshape", all);
        Assert.Contains("edit.rotate", all);
        Assert.Contains("edit.offset.move", all);
        Assert.Contains("edit.move.copyPart", all);

        var simple = Flat(MenuOnTheEdge(c => c != MapCapability.AdvancedEditTools, kind)!.Items).ToList();

        Assert.DoesNotContain(simple, i => i.IsAdvanced);
        Assert.DoesNotContain(simple, i => i.Id.StartsWith("edit.cut") || i.Id.StartsWith("edit.split") || i.Id.StartsWith("edit.offset") || i.Id.StartsWith("edit.rotate") || i.Id == "edit.reshape");

        // adding a point and moving the part stay
        Assert.Contains(simple, i => i.Id == "edit.move.move");
        Assert.True(simple.Count(i => i.Run is not null) >= 2);
    });

    [Theory]
    [InlineData(EditMenuKind.Ring)]
    [InlineData(EditMenuKind.List)]
    public void BuiltInIconsRemainDistinctAndSurviveFiltering(EditMenuKind kind) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        var items = MenuOnAVertexOfALine(_ => true, kind).Items;
        var actions = Flat(items).ToList();
        Assert.All(actions, a => Assert.NotEqual(MaptorIconKind.None, a.IconKind));
        Assert.Equal(MaptorIconKind.CopyCoordinates, actions.Single(a => a.Id == "edit.coordinates.copy").IconKind);
        Assert.Equal(MaptorIconKind.CopyAsPart, actions.Single(a => a.Id == "edit.move.copyPart").IconKind);
        Assert.Equal(MaptorIconKind.SplitIntoParts, actions.Single(a => a.Id == "edit.split.parts").IconKind);
        var simple = EditMenuFilter.WithoutAdvanced(items);
        Assert.Equal(MaptorIconKind.Move, simple.Single(a => a.Id == "edit.move").IconKind);
    });

    [Fact]
    public void MapSlotAcceptsEitherAnIconOrACustomPath()
    {
        var options = new IRI.Maptor.Presentation.Wpf.ViewModels.MapOptionsViewModel("", "", "", "M0 0L1 1", null, null);
        options.RightIcon = MaptorIconKind.CopyCoordinates;
        Assert.Null(options.RightSymbol);
        options.RightSymbol = "M0 0L2 2";
        Assert.Equal(MaptorIconKind.None, options.RightIcon);
        Assert.Equal("M0 0L2 2", options.RightSymbol);
    }
}
