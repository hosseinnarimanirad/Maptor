using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Labeling;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The rules of where a label goes and when it is left out (<see cref="LabelPlacer"/>). Screen
/// pixels, Y downwards.
/// </summary>
public class LabelPlacerTest
{
    private static readonly LabelPlacementOptions Automatic = new();

    private static bool Overlap(BoundingBox a, BoundingBox b)
        => a.XMin < b.XMax && b.XMin < a.XMax && a.YMin < b.YMax && b.YMin < a.YMax;

    [Fact]
    public void LineOrPolygon_IsCentredOnItsLabelPoint()
    {
        var placer = new LabelPlacer(1000, 1000);

        Assert.True(placer.TryPlace(500, 300, 80, 20, Automatic, pointDistance: null, out var box));

        Assert.Equal(460, box.XMin);
        Assert.Equal(540, box.XMax);
        Assert.Equal(290, box.YMin);
        Assert.Equal(310, box.YMax);
    }

    [Fact]
    public void LineOrPolygon_OnATakenPlace_IsLeftOut()
    {
        var placer = new LabelPlacer(1000, 1000);

        Assert.True(placer.TryPlace(500, 300, 80, 20, Automatic, null, out _));

        Assert.False(placer.TryPlace(510, 305, 80, 20, Automatic, null, out _));

        Assert.Equal(1, placer.PlacedCount);
    }

    [Fact]
    public void Point_IsLabelledBesideIt_ClearOfTheSymbol()
    {
        var placer = new LabelPlacer(1000, 1000);

        Assert.True(placer.TryPlace(500, 300, 80, 20, Automatic, pointDistance: 6, out var box));

        // above and to the right, 6 px from the point on both axes
        Assert.Equal(506, box.XMin);
        Assert.Equal(294, box.YMax);
    }

    [Fact]
    public void Point_WhoseFirstSideIsTaken_GetsAnotherSide()
    {
        var placer = new LabelPlacer(1000, 1000);

        var boxes = new List<BoundingBox>();

        // four labels on one point: one per corner, none on another
        for (var i = 0; i < 4; i++)
        {
            Assert.True(placer.TryPlace(500, 300, 60, 16, Automatic, 6, out var box));

            Assert.DoesNotContain(boxes, other => Overlap(other, box));

            boxes.Add(box);
        }

        // the sides between the corners have no room left for a label this size
        Assert.False(placer.TryPlace(500, 300, 60, 16, Automatic, 6, out _));
    }

    [Fact]
    public void FixedPosition_FollowsTheSldAnchorAndDisplacement()
    {
        var placer = new LabelPlacer(1000, 1000);

        // anchor 0,0: the label's lower-left corner on the point; then 10 right and 5 up
        var options = LabelPlacementOptions.CreateFixed(0, 0, displacementX: 10, displacementY: 5);

        Assert.True(placer.TryPlace(500, 300, 80, 20, options, 6, out var box));

        Assert.Equal(510, box.XMin);
        Assert.Equal(295, box.YMax);
    }

    [Fact]
    public void FixedPosition_WhenTaken_IsLeftOut_UnlessOtherPositionsAreAllowed()
    {
        var placer = new LabelPlacer(1000, 1000);

        var options = LabelPlacementOptions.CreateFixed(0.5, 0.5);

        Assert.True(placer.TryPlace(500, 300, 80, 20, options, 20, out var first));
        Assert.False(placer.TryPlace(500, 300, 80, 20, options, 20, out _));

        options.TryOtherPositions = true;

        Assert.True(placer.TryPlace(500, 300, 80, 20, options, 20, out var second));
        Assert.False(Overlap(first, second));
    }

    [Fact]
    public void AllowOverlap_IsDrawnWhereAsked_AndKeepsNothingAway()
    {
        var placer = new LabelPlacer(1000, 1000);

        var exact = LabelPlacementOptions.CreateExact();

        Assert.True(placer.TryPlace(500, 300, 80, 20, exact, null, out var first));
        Assert.True(placer.TryPlace(500, 300, 80, 20, exact, null, out var second));

        Assert.Equal(first.XMin, second.XMin);
        Assert.Equal(0, placer.PlacedCount);

        Assert.True(placer.TryPlace(500, 300, 80, 20, Automatic, null, out _));
    }

    [Fact]
    public void Margin_KeepsLabelsApart()
    {
        var placer = new LabelPlacer(1000, 1000);

        var options = new LabelPlacementOptions { Margin = 10 };

        Assert.True(placer.TryPlace(500, 300, 80, 20, options, null, out _));

        // 5 px to the right of the first one's edge: clear of it, but inside its margin
        Assert.False(placer.TryPlace(585, 300, 80, 20, options, null, out _));

        Assert.True(placer.TryPlace(591, 300, 80, 20, options, null, out _));
    }

    [Fact]
    public void LabelOutsideThePicture_IsLeftOut()
    {
        var placer = new LabelPlacer(1000, 1000);

        Assert.False(placer.TryPlace(2000, 300, 80, 20, Automatic, null, out _));
        Assert.False(placer.TryPlace(2000, 300, 80, 20, LabelPlacementOptions.CreateExact(), null, out _));

        // partly inside is still drawn
        Assert.True(placer.TryPlace(1010, 300, 80, 20, Automatic, null, out _));
    }

    /// <summary>
    /// The renderers skip reading and measuring a text when <see cref="LabelPlacer.CanPlace"/> says
    /// no, so it may never say no to a label that would have been placed.
    /// </summary>
    [Fact]
    public void CanPlace_NeverRefusesALabelThatFits()
    {
        var random = new Random(20261203);

        var placer = new LabelPlacer(800, 600);

        var options = new[] { Automatic, LabelPlacementOptions.CreateFixed(0, 0.5), new LabelPlacementOptions { AutoPosition = false, TryOtherPositions = true } };

        var refused = 0;

        for (var i = 0; i < 20000; i++)
        {
            var x = random.NextDouble() * 800;
            var y = random.NextDouble() * 600;
            var width = 20 + random.NextDouble() * 100;
            var option = options[i % options.Length];
            double? distance = i % 2 == 0 ? 5 : null;

            var canPlace = placer.CanPlace(x, y, 4, 14, option, distance);

            var placed = placer.TryPlace(x, y, width, 16, option, distance, out _);

            if (!canPlace)
            {
                refused++;

                Assert.False(placed);
            }
        }

        // the test means something only when the cheap answer is used
        Assert.True(refused > 1000);
    }
}
