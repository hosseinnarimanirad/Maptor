using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The SLD editor's scale range read as zoom levels: a level and a scale are two views of one limit, and a
/// limit typed as a level keeps that whole level inside the rule.
/// </summary>
public class SldScaleRangeLevelsTest
{
    private static double DenominatorOf(double level) => 1.0 / WebMercatorUtility.GetMapScaleAtFractionalLevel(level);

    [Fact]
    public void NoLimit_HasNoLevel()
    {
        var rule = new RuleViewModel();

        Assert.Null(rule.MinZoomLevel);
        Assert.Null(rule.MaxZoomLevel);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(14.3)]
    [InlineData(22)]
    public void LevelTyped_WritesTheScale_AndReadsBackAsTheSameLevel(double level)
    {
        var rule = new RuleViewModel { MinZoomLevel = level, MaxZoomLevel = level };

        Assert.Equal(level, rule.MinZoomLevel);
        Assert.Equal(level, rule.MaxZoomLevel);

        // a map standing exactly on the level is inside both limits: zoomed-in included, zoomed-out excluded
        Assert.True(rule.MinScale <= DenominatorOf(level));
        Assert.True(rule.MaxScale > DenominatorOf(level));
    }

    [Fact]
    public void ScaleTyped_ShowsItsLevelToOneDecimal_AndIsNotRewritten()
    {
        var rule = new RuleViewModel { MinScale = 5000, MaxScale = 500000 };

        Assert.Equal(16.9, rule.MinZoomLevel);
        Assert.Equal(10.2, rule.MaxZoomLevel);

        // the level box getting its own value back (as a binding does) must not move the scale
        rule.MinZoomLevel = 16.9;
        rule.MaxZoomLevel = 10.2;

        Assert.Equal(5000d, rule.MinScale);
        Assert.Equal(500000d, rule.MaxScale);
    }

    /// <summary>The scale tip in the SLD editor (SldEditorView.xaml) prints these four; they must be what the boxes say.</summary>
    [Theory]
    [InlineData(6, 9_244_649)]
    [InlineData(10, 577_791)]
    [InlineData(14, 36_112)]
    [InlineData(17, 4_514)]
    public void ScalesInTheTip_AreTheScalesOfTheirLevels(int level, double denominator)
    {
        Assert.Equal(denominator, System.Math.Round(DenominatorOf(level)));
        Assert.Equal(level, new RuleViewModel { MinScale = denominator }.MinZoomLevel);
    }

    [Fact]
    public void LevelCleared_ClearsTheScale()
    {
        var rule = new RuleViewModel { MinScale = 5000 };

        rule.MinZoomLevel = null;

        Assert.Null(rule.MinScale);
    }

    [Fact]
    public void UseMapScale_KeepsTheMapAsItIsInsideTheRule()
    {
        var editor = new SldEditorViewModel();
        var rule = new RuleViewModel();
        editor.Rules.Add(rule);
        editor.SelectedRule = rule;

        Assert.False(editor.UseMapScaleAsMinCommand.CanExecute(null));   // no map yet

        var mapScale = 1.0 / 36000.37;
        editor.MapScale.Update(mapScale, 35);

        editor.UseMapScaleAsMinCommand.Execute(null);
        Assert.Equal(36000d, rule.MinScale);

        rule.MinScale = null;
        editor.UseMapScaleAsMaxCommand.Execute(null);
        Assert.Equal(36001d, rule.MaxScale);
    }

    [Fact]
    public void MapScaleReadout_GivesTheGroundScaleAtTheLatitude()
    {
        var readout = new MapScaleReadout();

        Assert.False(readout.HasValue);

        readout.Update(1.0 / 10000, 60);

        Assert.True(readout.HasValue);
        Assert.Equal(10000d, readout.ScaleDenominator!.Value, 6);

        // at 60 degrees the ground scale denominator is half the Web Mercator one
        Assert.Contains("10,000", readout.Text);
        Assert.Contains("5,000", readout.Text);
    }
}
