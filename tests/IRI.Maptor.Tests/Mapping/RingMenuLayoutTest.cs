using System;
using System.Linq;
using System.Windows;

using IRI.Maptor.Presentation.Wpf.Models;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The rules of the ring menu of an edit without drawing it: which actions get a button and where, "More" for the
/// rest, the actions of an open group, the fan near the edge of the map, and the default of a group.
/// </summary>
public class RingMenuLayoutTest
{
    private static EditMenuItem Action(string text, int priority = 0, RingSlot? slot = null, bool danger = false)
        => new(text, null, () => { }) { Priority = priority, Slot = slot, IsDanger = danger };

    private static EditMenuItem Group(string text, params EditMenuItem[] children) => new(text, null, children);

    private static readonly Size Map = new(800, 600);

    // ---------------------------------------------------------------- which button where

    [Fact]
    public void UpToSix_AllGetAButton_OverThePlaceFirst_AndNoMore()
    {
        var items = new[] { Action("a"), Action("b"), Action("c") };

        var ring = RingMenuLayout.Arrange(items);

        Assert.Equal(new[] { RingSlot.Top, RingSlot.UpperRight, RingSlot.UpperLeft }, ring.Places.Select(p => p.Slot));
        Assert.Empty(ring.Overflow);
        Assert.Null(ring.MoreSlot);
    }

    [Fact]
    public void AnActionAskingForTheLeft_StandsAtTheLeftEnd_AndTheOthersTakeTheFreePlaces()
    {
        var delete = Action("delete", slot: RingSlot.Left, danger: true);

        var ring = RingMenuLayout.Arrange(new[] { Action("a"), delete, Action("b") });

        // three buttons side by side over the place
        Assert.Equal(RingSlot.UpperLeft, ring.SlotOf(delete));
        Assert.Equal(new[] { RingSlot.Top, RingSlot.UpperLeft, RingSlot.UpperRight }, ring.Places.Select(p => p.Slot));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void TheButtons_StandSideBySide_WithNoEmptyPlaceBetween_LeftAndRightAtTheEnds(int count)
    {
        var delete = Action("delete", slot: RingSlot.Left, danger: true);
        var coordinates = Action("coordinates", slot: RingSlot.Right);

        var items = new[] { delete, coordinates }.Concat(Enumerable.Range(0, count - 2).Select(i => Action($"a{i}"))).ToArray();

        var ring = RingMenuLayout.Arrange(items);

        var arc = new[] { RingSlot.Left, RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight, RingSlot.Right };

        var used = ring.Places.Select(p => Array.IndexOf(arc, p.Slot)).OrderBy(i => i).ToList();

        Assert.DoesNotContain(-1, used);
        Assert.Equal(used.Count - 1, used[^1] - used[0]);
        Assert.Equal(used[0], Array.IndexOf(arc, ring.SlotOf(delete)!.Value));
        Assert.Equal(used[^1], Array.IndexOf(arc, ring.SlotOf(coordinates)!.Value));
    }

    [Fact]
    public void TwoAskingForOnePlace_TheFirstGetsIt()
    {
        var first = Action("first", slot: RingSlot.Left);
        var second = Action("second", slot: RingSlot.Left);

        var ring = RingMenuLayout.Arrange(new[] { first, second });

        // two buttons: the left end is the top place
        Assert.Equal(RingSlot.Top, ring.SlotOf(first));
        Assert.Equal(RingSlot.UpperRight, ring.SlotOf(second));
    }

    [Fact]
    public void MoreThanSix_TheFiveOfHighestPriorityStay_TheRestGoUnderMore_InTheirOrder()
    {
        var items = Enumerable.Range(0, 8).Select(i => Action($"a{i}", priority: i is 6 or 7 ? 10 : 0)).ToArray();

        var ring = RingMenuLayout.Arrange(items);

        Assert.Equal(new[] { "a6", "a7", "a0", "a1", "a2" }, ring.Places.Select(p => p.Item.Text));
        Assert.Equal(new[] { "a3", "a4", "a5" }, ring.Overflow.Select(i => i.Text));

        Assert.NotNull(ring.MoreSlot);
        Assert.DoesNotContain(ring.MoreSlot!.Value, ring.Places.Select(p => p.Slot));
        Assert.Equal(6, ring.Places.Select(p => p.Slot).Append(ring.MoreSlot.Value).Distinct().Count());
    }

    [Fact]
    public void ExactlySix_NeedNoMore()
    {
        var ring = RingMenuLayout.Arrange(Enumerable.Range(0, 6).Select(i => Action($"a{i}")).ToArray());

        Assert.Equal(6, ring.Places.Count);
        Assert.Null(ring.MoreSlot);
    }

    // ---------------------------------------------------------------- an open group

    [Fact]
    public void AnOpenGroup_KeepsItsPlace_AndItsActionsTakeTheNearestPlaces_TheUpperFirst()
    {
        var group = Group("split", Action("parts"), Action("features"), Action("x"));

        var ring = RingMenuLayout.ArrangeChildren(group, RingSlot.Right);

        // 45° away, then 90° (over before under), then 135°
        Assert.Equal(new[] { RingSlot.UpperRight, RingSlot.Top, RingSlot.UpperLeft }, ring.Places.Select(p => p.Slot));
        Assert.DoesNotContain(RingSlot.Right, ring.Places.Select(p => p.Slot));
        Assert.Null(ring.MoreSlot);
    }

    [Fact]
    public void AGroupOfMoreThanFive_ShowsFourAndMore()
    {
        var group = Group("g", Enumerable.Range(0, 7).Select(i => Action($"c{i}")).ToArray());

        var ring = RingMenuLayout.ArrangeChildren(group, RingSlot.UpperLeft);

        Assert.Equal(4, ring.Places.Count);
        Assert.Equal(3, ring.Overflow.Count);
        Assert.NotNull(ring.MoreSlot);
        Assert.NotEqual(RingSlot.UpperLeft, ring.MoreSlot);
        Assert.Equal(5, ring.Places.Select(p => p.Slot).Append(ring.MoreSlot!.Value).Distinct().Count());
    }

    // ---------------------------------------------------------------- where on the map

    private static void AssertInside(RingGeometry geometry, Point centre)
    {
        foreach (var slot in Enum.GetValues<RingSlot>())
        {
            var at = centre + geometry.OffsetOf(slot);

            Assert.InRange(at.X - RingMenuLayout.ButtonSize / 2, 0, Map.Width);
            Assert.InRange(at.X + RingMenuLayout.ButtonSize / 2, 0, Map.Width);
            Assert.InRange(at.Y - RingMenuLayout.ButtonSize / 2, 0, Map.Height);
            Assert.InRange(at.Y + RingMenuLayout.ButtonSize / 2, 0, Map.Height);
        }
    }

    private static void AssertApart(RingGeometry geometry)
    {
        var slots = Enum.GetValues<RingSlot>();

        foreach (var a in slots)
            foreach (var b in slots.Where(b => b > a))
                Assert.True((geometry.OffsetOf(a) - geometry.OffsetOf(b)).Length >= RingMenuLayout.ButtonSize, $"{a} and {b} touch");
    }

    [Fact]
    public void InTheMiddleOfTheMap_AFullRing_RightOnTheRight()
    {
        var geometry = RingMenuLayout.Place(new Point(400, 300), Map, isRightToLeft: false);

        Assert.False(geometry.IsFan);

        foreach (var slot in Enum.GetValues<RingSlot>())
            Assert.Equal(RingMenuLayout.Radius, geometry.OffsetOf(slot).Length, 6);

        Assert.Equal(RingMenuLayout.Radius, geometry.OffsetOf(RingSlot.Right).X, 6);
        Assert.Equal(-RingMenuLayout.Radius, geometry.OffsetOf(RingSlot.Top).Y, 6);
        Assert.True(geometry.OffsetOf(RingSlot.UpperLeft).Y < 0 && geometry.OffsetOf(RingSlot.UpperLeft).X < 0);
        Assert.True(geometry.OffsetOf(RingSlot.Bottom).Y > 0);

        AssertApart(geometry);
    }

    [Fact]
    public void RightToLeft_TheRingIsMirrored()
    {
        var geometry = RingMenuLayout.Place(new Point(400, 300), Map, isRightToLeft: true);

        Assert.Equal(-RingMenuLayout.Radius, geometry.OffsetOf(RingSlot.Right).X, 6);
        Assert.True(geometry.OffsetOf(RingSlot.UpperLeft).X > 0 && geometry.OffsetOf(RingSlot.UpperLeft).Y < 0);
    }

    [Theory]
    [InlineData(20, 300)]
    [InlineData(780, 300)]
    [InlineData(400, 15)]
    [InlineData(400, 590)]
    [InlineData(30, 30)]
    [InlineData(770, 575)]
    public void NearAnEdgeOrACorner_AFanThatStaysOnTheMap_ButtonsApart(double x, double y)
    {
        var centre = new Point(x, y);

        foreach (var rtl in new[] { false, true })
        {
            var geometry = RingMenuLayout.Place(centre, Map, rtl);

            Assert.True(geometry.IsFan);

            AssertInside(geometry, centre);
            AssertApart(geometry);
        }
    }

    [Fact]
    public void AFan_KeepsTheOrderOfThePlaces()
    {
        // at the left edge the arc opens to the right: going down it, the places come in their clockwise order
        var geometry = RingMenuLayout.Place(new Point(20, 300), Map, isRightToLeft: false);

        var downTheArc = Enum.GetValues<RingSlot>().OrderBy(s => geometry.OffsetOf(s).Y).ToArray();

        Assert.Equal(new[] { RingSlot.Left, RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight, RingSlot.Right, RingSlot.Bottom }, downTheArc);
    }

    // ---------------------------------------------------------------- the default of a group

    [Fact]
    public void TheDefault_IsTheFirstThatRemovesNothing_ThenTheOneUsedLast()
    {
        var delete = Action("delete", danger: true);
        var parts = Action("parts");
        var features = Action("features");

        var group = Group("split", delete, parts, features);

        var defaults = new EditMenuDefaults();

        Assert.Same(parts, defaults.DefaultOf(group));

        defaults.Used(group, features);

        Assert.Same(features, defaults.DefaultOf(group));

        // an action that removes is never remembered
        defaults.Used(group, delete);

        Assert.Same(features, defaults.DefaultOf(group));

        defaults.Clear();

        Assert.Same(parts, defaults.DefaultOf(group));
    }

    [Fact]
    public void TheDefault_IsKeptByIdAcrossMenus_AndFallsBackWhenTheActionIsNotOffered()
    {
        var defaults = new EditMenuDefaults();

        EditMenuItem Split(bool withFeatures) => withFeatures
            ? Group("split", Action("parts"), new EditMenuItem("features", null, () => { }) { Id = "f" })
            : Group("split", Action("parts"));

        var first = Split(true);

        defaults.Used(first, first.Children[1]);

        // the next right click builds new actions: the same id is the default again
        var next = Split(true);

        Assert.Equal("features", defaults.DefaultOf(next)!.Text);

        // where it is not offered, the first one
        Assert.Equal("parts", defaults.DefaultOf(Split(false))!.Text);
    }

    [Fact]
    public void AGroupOfRemovingActionsOnly_HasNoDefault()
    {
        var group = Group("remove", Action("a", danger: true), Action("b", danger: true));

        Assert.Null(new EditMenuDefaults().DefaultOf(group));
    }
}
