using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The scale gate of a rule on the WPF map. The render strategies pass the map scale as a fraction
/// (1 / 5,000) and a rule's limits are denominators (5,000); the gate used to compare the two as they
/// were, so a rule with a zoomed-in limit never drew and a zoomed-out limit did nothing.
/// </summary>
public class SymbolizerScaleRangeTest
{
    private static SimpleSymbolizer Create(double? min, double? max)
    {
        return new SimpleSymbolizer(null!) { MinScaleDenominator = min, MaxScaleDenominator = max };
    }

    [Theory]
    [InlineData(1_000, false)]      // closer in than the zoomed-in limit
    [InlineData(5_000, true)]       // the zoomed-in limit itself is included
    [InlineData(20_000, true)]
    [InlineData(49_999, true)]
    [InlineData(50_001, false)]     // from the zoomed-out limit on, no (1 / (1 / 50,000) is not exactly 50,000)
    [InlineData(200_000, false)]
    public void BothLimits_DrawOnlyBetweenThem(double mapScaleDenominator, bool expected)
    {
        Assert.Equal(expected, Create(5_000, 50_000).IsInScaleRange(1.0 / mapScaleDenominator));
    }

    [Theory]
    [InlineData(1_000, false)]
    [InlineData(5_000, true)]
    [InlineData(100_000_000, true)]
    public void ZoomedInLimitOnly_DrawsFromItOutwards(double mapScaleDenominator, bool expected)
    {
        Assert.Equal(expected, Create(5_000, null).IsInScaleRange(1.0 / mapScaleDenominator));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(49_999, true)]
    [InlineData(50_001, false)]
    public void ZoomedOutLimitOnly_DrawsFromItInwards(double mapScaleDenominator, bool expected)
    {
        Assert.Equal(expected, Create(null, 50_000).IsInScaleRange(1.0 / mapScaleDenominator));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0d, 0d)]
    [InlineData(-1d, -1d)]
    public void NoLimit_OrANonPositiveOne_DrawsAtEveryScale(double? min, double? max)
    {
        var symbolizer = Create(min, max);

        Assert.True(symbolizer.IsInScaleRange(1.0 / 100));
        Assert.True(symbolizer.IsInScaleRange(1.0 / 100_000_000));
    }
}
