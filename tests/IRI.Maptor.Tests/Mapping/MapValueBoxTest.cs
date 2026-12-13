using System;

using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The box of one value set on the map (<see cref="MapValueBox"/>), as the distance of an offset and as the angle of
/// a turn: it follows the pointer until a value is typed, takes Latin and Persian digits, steps as the wheel does
/// and says when a value cannot be used. No map.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapValueBoxTest
{
    // the box builds on Maptor's button style, which builds on the MahApps ones
    private static void Run(Action body) => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        body();
    });

    private static MapValueBox Distance(string? text = null)
    {
        var box = new MapValueBox("Distance", "m", "hint", "Other side");

        if (text is not null)
            box.ValueText = text;

        return box;
    }

    private static MapValueBox Angle() => new("Angle", "°", "hint", allowsNegative: true);

    [Fact]
    public void AnAngle_MayBeNegativeOrZero_AndTheWheelGoesBelowZero() => Run(() =>
    {
        var box = Angle();

        box.ValueText = "-30";

        Assert.Equal(-30, box.TypedValue);
        Assert.False(box.IsShownInvalid);

        box.ValueText = "0.5";

        box.StepBy(-1);

        Assert.Equal("0.00", box.ValueText);

        box.StepBy(-1);

        Assert.Equal(-1, box.TypedValue);

        box.ValueText = "x";

        Assert.Null(box.TypedValue);
        Assert.True(box.IsShownInvalid);
    });

    [Fact]
    public void TheDistance_FollowsThePointer_UntilAValueIsTyped_AndAgainOnceTheFieldIsEmptied() => Run(() =>
    {
        var box = Distance();

        var changes = 0;

        box.Changed = () => changes++;

        box.ShowValue(12.345);

        Assert.Equal("12.35", box.ValueText);
        Assert.False(box.HasTyped);
        Assert.Null(box.TypedValue);
        Assert.Equal(0, changes);

        box.ValueText = "7.5";

        Assert.True(box.HasTyped);
        Assert.Equal(7.5, box.TypedValue);
        Assert.Equal(1, changes);

        // the pointer no longer writes over what is typed
        box.ShowValue(40);

        Assert.Equal("7.5", box.ValueText);

        box.ValueText = string.Empty;

        Assert.False(box.HasTyped);
        Assert.Equal(2, changes);

        box.ShowValue(40);

        Assert.Equal("40.00", box.ValueText);
    });

    [Theory]
    [InlineData("۱۲٫۵", 12.5)]
    [InlineData("3,25", 3.25)]
    [InlineData(" 8 ", 8.0)]
    public void DigitsOfAnyKeyboard_AreRead(string text, double expected) => Run(() =>
    {
        var box = Distance(text);

        Assert.Equal(expected, box.TypedValue);
        Assert.False(box.IsShownInvalid);
    });

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-4")]
    public void WhatIsNoDistance_IsFramedAsNotUsable(string text) => Run(() =>
    {
        var box = Distance(text);

        Assert.True(box.HasTyped);
        Assert.Null(box.TypedValue);
        Assert.True(box.IsShownInvalid);
    });

    [Fact]
    public void TheWheel_GoesToTheNextWholeStep_AndNeverToZero() => Run(() =>
    {
        var box = Distance();

        box.ShowValue(60.37);

        box.StepBy(1);

        Assert.Equal("61.00", box.ValueText);
        Assert.True(box.HasTyped);

        box.StepBy(-1, 10);

        Assert.Equal("60.00", box.ValueText);

        box.ValueText = "0.5";

        box.StepBy(-1);

        Assert.Equal("0.5", box.ValueText);
    });

    [Fact]
    public void EnterAndTheButtons_AskTheirOwner() => Run(() =>
    {
        var box = Distance();

        var otherSide = 0;

        box.ButtonPressed = () => otherSide++;

        box.ButtonPressed.Invoke();

        Assert.Equal(1, otherSide);

        // the map says there is no room for the distance
        box.ShowValidity(false);

        Assert.True(box.IsShownInvalid);

        box.ClearTyped();

        Assert.False(box.IsShownInvalid);
    });
}
