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
    private static EditMenuItem Action(string text, int priority = 0, bool danger = false)
        => new(text, null, () => { }) { Priority = priority, IsDanger = danger };

    private static EditMenuItem Group(string text, params EditMenuItem[] children) => new(text, null, children);

    private static readonly Size Map = new(800, 600);

    // ---------------------------------------------------------------- which button where

    [Fact]
    public void UpToFive_AllGetAButton_InTheOrderGiven_AndNoMore()
    {
        var items = new[] { Action("a"), Action("b", priority: 9), Action("c") };

        var ring = RingMenuLayout.Arrange(items);

        Assert.Equal(new[] { "a", "b", "c" }, ring.Places.Select(p => p.Item.Text));
        Assert.Equal(new[] { RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight }, ring.Places.Select(p => p.Slot));
        Assert.Empty(ring.Overflow);
        Assert.Null(ring.MoreSlot);

        Assert.Null(RingMenuLayout.Arrange(Enumerable.Range(0, 5).Select(i => Action($"a{i}")).ToArray()).MoreSlot);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void TheButtons_StandSideBySide_TheSameOnBothSidesOfTheTop(int count)
    {
        var ring = RingMenuLayout.Arrange(Enumerable.Range(0, count).Select(i => Action($"a{i}")).ToArray());

        // from the top, in degrees: to the left below zero
        var fromTop = ring.Places.Select(p => RingMenuLayout.AngleOf(p.Slot, count) - 270).Select(a => a < -180 ? a + 360 : a).ToList();

        Assert.Equal(0, fromTop.Sum(), 6);

        // 45° from one to the next, from left to right
        for (var i = 1; i < fromTop.Count; i++)
            Assert.Equal(45, fromTop[i] - fromTop[i - 1], 6);
    }

    [Fact]
    public void FourButtons_StandAsTheOlderRingOfFour()
    {
        var geometry = RingMenuLayout.Place(new Point(400, 300), Map, isRightToLeft: false, buttonCount: 4);

        var ring = RingMenuLayout.Arrange(Enumerable.Range(0, 4).Select(i => Action($"a{i}")).ToArray());

        var at = ring.Places.Select(p => geometry.OffsetOf(p.Slot)).ToList();

        // two on each side of the place, the outer ones lower, all over it
        Assert.Equal(-at[0].X, at[3].X, 6);
        Assert.Equal(-at[1].X, at[2].X, 6);
        Assert.Equal(at[0].Y, at[3].Y, 6);
        Assert.Equal(at[1].Y, at[2].Y, 6);
        Assert.True(at[1].Y < at[0].Y && at[0].Y < 0);
    }

    [Fact]
    public void MoreThanFive_TheFourOfHighestPriorityKeepAButton_InTheOrderGiven_TheRestAreUnderMore()
    {
        var priorities = new[] { 5, 4, 0, 0, 0, 0, 10, 11 };

        var items = priorities.Select((p, i) => Action($"a{i}", priority: p)).ToArray();

        var ring = RingMenuLayout.Arrange(items);

        Assert.Equal(new[] { "a0", "a1", "a6", "a7" }, ring.Places.Select(p => p.Item.Text));
        Assert.Equal(new[] { "a2", "a3", "a4", "a5" }, ring.Overflow.Select(i => i.Text));

        // "More" at the right end of the five
        Assert.Equal(new[] { RingSlot.Left, RingSlot.UpperLeft, RingSlot.Top, RingSlot.UpperRight }, ring.Places.Select(p => p.Slot));
        Assert.Equal(RingSlot.Right, ring.MoreSlot);
    }

    [Fact]
    public void TwoOfOnePriority_AreNotParted_TheRingThenHasSix_AllOnTheArc()
    {
        // delete, continue line, extend to edge, show and copy coordinates, move, rotate
        var priorities = new[] { 100, 90, 85, 50, 40, 80, 80 };

        var items = priorities.Select((p, i) => Action($"a{i}", priority: p)).ToArray();

        var ring = RingMenuLayout.Arrange(items);

        Assert.Equal(new[] { "a0", "a1", "a2", "a5", "a6" }, ring.Places.Select(p => p.Item.Text));
        Assert.Equal(new[] { "a3", "a4" }, ring.Overflow.Select(i => i.Text));
        Assert.Equal(RingSlot.Bottom, ring.MoreSlot);

        // the sixth is not under the place: it follows the right one down the arc, as far below level as the first
        Assert.Equal(22.5, RingMenuLayout.AngleOf(RingSlot.Bottom, 6), 6);
        Assert.Equal(157.5, RingMenuLayout.AngleOf(RingSlot.Left, 6), 6);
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
