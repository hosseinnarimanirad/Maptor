using System;

using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The distance box of an offset (<see cref="OffsetBox"/>): it follows the pointer until a value is typed, takes
/// Latin and Persian digits, steps as the wheel does and says when a value is no distance. No map.
/// </summary>
[Collection(WpfCollection.Name)]
public class OffsetBoxTest
{
    // the box builds on Maptor's button style, which builds on the MahApps ones
    private static void Run(Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        body();
    });

    [Fact]
    public void TheDistance_FollowsThePointer_UntilAValueIsTyped_AndAgainOnceTheFieldIsEmptied() => Run(() =>
    {
        var box = new OffsetBox();

        var changes = 0;

        box.Changed = () => changes++;

        box.ShowDistance(12.345);

        Assert.Equal("12.35", box.DistanceText);
        Assert.False(box.HasTyped);
        Assert.Null(box.TypedMetres);
        Assert.Equal(0, changes);

        box.DistanceText = "7.5";

        Assert.True(box.HasTyped);
        Assert.Equal(7.5, box.TypedMetres);
        Assert.Equal(1, changes);

        // the pointer no longer writes over what is typed
        box.ShowDistance(40);

        Assert.Equal("7.5", box.DistanceText);

        box.DistanceText = string.Empty;

        Assert.False(box.HasTyped);
        Assert.Equal(2, changes);

        box.ShowDistance(40);

        Assert.Equal("40.00", box.DistanceText);
    });

    [Theory]
    [InlineData("۱۲٫۵", 12.5)]
    [InlineData("3,25", 3.25)]
    [InlineData(" 8 ", 8.0)]
    public void DigitsOfAnyKeyboard_AreRead(string text, double expected) => Run(() =>
    {
        var box = new OffsetBox { DistanceText = text };

        Assert.Equal(expected, box.TypedMetres);
        Assert.False(box.IsShownInvalid);
    });

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-4")]
    public void WhatIsNoDistance_IsFramedAsNotUsable(string text) => Run(() =>
    {
        var box = new OffsetBox { DistanceText = text };

        Assert.True(box.HasTyped);
        Assert.Null(box.TypedMetres);
        Assert.True(box.IsShownInvalid);
    });

    [Fact]
    public void TheWheel_GoesToTheNextWholeStep_AndNeverToZero() => Run(() =>
    {
        var box = new OffsetBox();

        box.ShowDistance(60.37);

        box.StepBy(1);

        Assert.Equal("61.00", box.DistanceText);
        Assert.True(box.HasTyped);

        box.StepBy(-1, 10);

        Assert.Equal("60.00", box.DistanceText);

        box.DistanceText = "0.5";

        box.StepBy(-1);

        Assert.Equal("0.5", box.DistanceText);
    });

    [Fact]
    public void EnterAndTheButtons_AskTheirOwner() => Run(() =>
    {
        var box = new OffsetBox();

        var otherSide = 0;

        box.OtherSide = () => otherSide++;

        box.OtherSide.Invoke();

        Assert.Equal(1, otherSide);

        // the map says there is no room for the distance
        box.ShowValidity(false);

        Assert.True(box.IsShownInvalid);

        box.ClearTyped();

        Assert.False(box.IsShownInvalid);
    });
}
