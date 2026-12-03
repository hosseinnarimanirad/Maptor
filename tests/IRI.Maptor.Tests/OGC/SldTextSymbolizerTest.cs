using System.Linq;
using System.Windows;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.OGC;

/// <summary>
/// What an SLD TextSymbolizer becomes on the map: the weight, style, halo and placement it asks
/// for used to be read and dropped.
/// </summary>
public class SldTextSymbolizerTest
{
    private static TextSymbolizer Create(string weight = "bold", string style = "italic")
    {
        var font = new Font();

        font.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_FontFamily, Value = "Arial" });
        font.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_FontSize, Value = "14" });

        if (style is not null)
            font.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_FontStyle, Value = style });

        if (weight is not null)
            font.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_FontWeight, Value = weight });

        var fill = new Fill();

        fill.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_Fill, Value = "#102030" });

        return new TextSymbolizer { Label = new Label { PropertyName = "name" }, Font = font, Fill = fill };
    }

    private static LabelSymbolizer Parse(TextSymbolizer symbolizer) => Assert.IsType<LabelSymbolizer>(SldExtensions.Parse(symbolizer));

    [Fact]
    public void WeightAndStyle_AreKept()
    {
        var label = Parse(Create("bold", "italic"));

        Assert.Equal(FontWeights.Bold, label.Param!.FontWeight);
        Assert.Equal(FontStyles.Italic, label.Param.FontStyle);
        Assert.Equal("name", label.LabelAttribute);

        var normal = Parse(Create("normal", "normal"));

        Assert.Equal(FontWeights.Normal, normal.Param!.FontWeight);
        Assert.Equal(FontStyles.Normal, normal.Param.FontStyle);
    }

    /// <summary>A font that does not say its weight keeps the render strategy's own, as before.</summary>
    [Fact]
    public void WeightThatIsNotSaid_StaysUnsaid()
    {
        Assert.Null(Parse(Create(weight: null!)).Param!.FontWeight);
    }

    [Fact]
    public void Halo_IsRead_AndThereIsNoneWithoutTheElement()
    {
        Assert.Equal(0, Parse(Create()).Param!.HaloRadius);

        var withHalo = Create();

        withHalo.Halo = new Halo { Radius = new ParameterValueType { Value = "2.5" }, Fill = new Fill() };
        withHalo.Halo.Fill.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_Fill, Value = "#FF0000" });
        withHalo.Halo.Fill.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_FillOpacity, Value = "0.5" });

        var param = Parse(withHalo).Param!;

        Assert.Equal(2.5, param.HaloRadius);

        var halo = Assert.IsType<SolidColorBrush>(param.Halo);

        Assert.Equal(255, halo.Color.R);
        Assert.Equal(0, halo.Color.G);

        // half transparent, whether the brush holds that in its colour or in its opacity
        Assert.InRange(halo.Color.A * halo.Opacity, 126, 129);

        // SLD's defaults: radius 1, white
        var bare = Create();

        bare.Halo = new Halo();

        Assert.Equal(1, Parse(bare).Param!.HaloRadius);
        Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(Parse(bare).Param!.Halo).Color);
    }

    [Fact]
    public void Placement_IsAutomatic_UntilTheSldSaysOtherwise()
    {
        Assert.Null(Parse(Create()).Param!.LabelPlacement);

        var symbolizer = Create();

        symbolizer.LabelPlacement = new LabelPlacement
        {
            PointPlacement = new PointPlacement
            {
                AnchorPoint = new AnchorPoint { AnchorPointX = new ParameterValueType { Value = "0.5" }, AnchorPointY = new ParameterValueType { Value = "0" } },
                Displacement = new Displacement { DisplacementX = new ParameterValueType { Value = "3" }, DisplacementY = new ParameterValueType { Value = "8" } },
            }
        };

        symbolizer.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorConflictResolution, Value = "false" });
        symbolizer.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorSpaceAround, Value = "6" });
        symbolizer.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorOtherPositions, Value = "true" });

        var placement = Parse(symbolizer).Param!.LabelPlacement!;

        Assert.False(placement.AutoPosition);
        Assert.Equal(0.5, placement.AnchorX);
        Assert.Equal(0, placement.AnchorY);
        Assert.Equal(3, placement.DisplacementX);
        Assert.Equal(8, placement.DisplacementY);
        Assert.True(placement.AllowOverlap);
        Assert.True(placement.TryOtherPositions);
        Assert.Equal(6, placement.Margin);
    }

    /// <summary>A PointPlacement with no AnchorPoint has SLD's default: the middle of the label's left edge.</summary>
    [Fact]
    public void Placement_WithoutAnAnchor_UsesTheSldDefault()
    {
        var symbolizer = Create();

        symbolizer.LabelPlacement = new LabelPlacement { PointPlacement = new PointPlacement() };

        var placement = Parse(symbolizer).Param!.LabelPlacement!;

        Assert.Equal(0, placement.AnchorX);
        Assert.Equal(0.5, placement.AnchorY);
    }

    /// <summary>The label point used to be read with AsPoint(), which throws for anything but a point.</summary>
    [Fact]
    public void LabelPoint_IsFoundForALineAndAPolygon()
    {
        var position = Parse(Create()).Param!.PositionFunc!;

        var line = Geometry<Point>.CreatePointOrLineString([new Point(0, 0), new Point(10, 0)], 0);

        var polygon = Geometry<Point>.CreatePolygon([new Point(0, 0), new Point(10, 0), new Point(10, 10), new Point(0, 10)], 0);

        Assert.Equal(5, position(line).X);
        Assert.Equal(5, position(polygon).Y);
        Assert.Equal(7, position(Geometry<Point>.Create(7, 3)).X);
    }

    [Fact]
    public void SymbolizerToSldAndBack_KeepsWeightStyleHaloAndPlacement()
    {
        var symbolizer = Create("bold", "italic");

        symbolizer.Halo = new Halo { Radius = new ParameterValueType { Value = "2" }, Fill = new Fill() };
        symbolizer.Halo.Fill.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_Fill, Value = "#00FF00" });

        symbolizer.LabelPlacement = new LabelPlacement
        {
            PointPlacement = new PointPlacement
            {
                AnchorPoint = new AnchorPoint { AnchorPointX = new ParameterValueType { Value = "1" }, AnchorPointY = new ParameterValueType { Value = "0.5" } },
            }
        };

        symbolizer.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorConflictResolution, Value = "false" });

        ISymbolizer[] runtime = [Parse(symbolizer)];

        // through XML as well, as a saved project does
        var sld = SldHelper.Parse(SldHelper.Serialize(runtime.ParseToSld()))!;

        var back = Assert.IsType<LabelSymbolizer>(Assert.Single(sld.ParseToSymbolizers()));

        Assert.Equal("name", back.LabelAttribute);
        Assert.Equal(FontWeights.Bold, back.Param!.FontWeight);
        Assert.Equal(FontStyles.Italic, back.Param.FontStyle);
        Assert.Equal(2, back.Param.HaloRadius);
        Assert.Equal(Colors.Lime, Assert.IsType<SolidColorBrush>(back.Param.Halo).Color);
        Assert.False(back.Param.LabelPlacement!.AutoPosition);
        Assert.Equal(1, back.Param.LabelPlacement.AnchorX);
        Assert.True(back.Param.LabelPlacement.AllowOverlap);
    }

    /// <summary>The editor shows the placement in its fields and writes it back; an option it does not know is kept.</summary>
    [Fact]
    public void Editor_ReadsAndWritesThePlacement_AndKeepsWhatItDoesNotKnow()
    {
        var symbolizer = Create();

        symbolizer.LabelPlacement = new LabelPlacement
        {
            PointPlacement = new PointPlacement
            {
                AnchorPoint = new AnchorPoint { AnchorPointX = new ParameterValueType { Value = "0.5" }, AnchorPointY = new ParameterValueType { Value = "0" } },
            }
        };

        symbolizer.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorOtherPositions, Value = "true" });
        symbolizer.VendorOptions.Add(new VendorOption { Name = "autoWrap", Value = "60" });

        var editor = new TextSymbolizerViewModel();

        editor.FromSymbolizer(symbolizer);

        Assert.True(editor.IsFixedPosition);
        Assert.Equal(LabelAnchorCell.Above, editor.Anchor);
        Assert.True(editor.TryOtherSides);

        editor.Anchor = LabelAnchorCell.BelowRight;
        editor.PriorityField = "voltage";

        var saved = Assert.IsType<TextSymbolizer>(editor.ToSymbolizer());

        // below and to the right of the point: the label's upper-left corner is on it
        Assert.Equal("0", saved.LabelPlacement.PointPlacement.AnchorPoint.AnchorPointX.Value);
        Assert.Equal("1", saved.LabelPlacement.PointPlacement.AnchorPoint.AnchorPointY.Value);

        Assert.Equal("60", Assert.Single(saved.VendorOptions, option => option.Name == "autoWrap").Value);
        Assert.Equal("true", Assert.Single(saved.VendorOptions, option => option.Name == SldExtensions.VendorOtherPositions).Value);
        Assert.Equal("voltage", Assert.Single(saved.VendorOptions, option => option.Name == SldExtensions.VendorPriority).Value);
    }

    /// <summary>A style whose placement was never touched gets nothing about placement written into it.</summary>
    [Fact]
    public void Editor_WritesNoPlacement_WhenEverythingIsAtItsDefault()
    {
        var editor = new TextSymbolizerViewModel();

        editor.FromSymbolizer(Create());

        var saved = Assert.IsType<TextSymbolizer>(editor.ToSymbolizer());

        Assert.Null(saved.LabelPlacement);
        Assert.Empty(saved.VendorOptions);
    }

    /// <summary>An SLD anchor that is on none of the nine cells survives the editor untouched.</summary>
    [Fact]
    public void Editor_KeepsAnAnchorThatIsOnNoCell()
    {
        var symbolizer = Create();

        symbolizer.LabelPlacement = new LabelPlacement
        {
            PointPlacement = new PointPlacement
            {
                AnchorPoint = new AnchorPoint { AnchorPointX = new ParameterValueType { Value = "0.3" }, AnchorPointY = new ParameterValueType { Value = "0.5" } },
            }
        };

        var editor = new TextSymbolizerViewModel();

        editor.FromSymbolizer(symbolizer);

        Assert.Equal(LabelAnchorCell.Custom, editor.Anchor);

        var saved = Assert.IsType<TextSymbolizer>(editor.ToSymbolizer());

        Assert.Equal("0.3", saved.LabelPlacement.PointPlacement.AnchorPoint.AnchorPointX.Value);
    }

    [Fact]
    public void LinePlacement_AndTheLineVendorOptions_AreRead()
    {
        var symbolizer = Create();

        symbolizer.LabelPlacement = new LabelPlacement { LinePlacement = new LinePlacement() };

        var placement = Parse(symbolizer).Param!.LabelPlacement!;

        Assert.True(placement.AutoPosition);
        Assert.True(placement.FollowLine);

        var level = Create();

        level.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorFollowLine, Value = "false" });
        level.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorPriority, Value = "voltage" });
        level.VendorOptions.Add(new VendorOption { Name = SldExtensions.VendorLineRepeatDistance, Value = "0" });

        placement = Parse(level).Param!.LabelPlacement!;

        Assert.True(placement.AutoPosition);
        Assert.False(placement.FollowLine);
        Assert.Equal("voltage", placement.PriorityAttribute);
        Assert.Equal(0, placement.LineRepeatDistance);

        ISymbolizer[] runtime = [Parse(level)];

        var back = Assert.IsType<LabelSymbolizer>(Assert.Single(SldHelper.Parse(SldHelper.Serialize(runtime.ParseToSld()))!.ParseToSymbolizers()));

        Assert.False(back.Param!.LabelPlacement!.FollowLine);
        Assert.Equal("voltage", back.Param.LabelPlacement.PriorityAttribute);
        Assert.Equal(0, back.Param.LabelPlacement.LineRepeatDistance);
    }
}
