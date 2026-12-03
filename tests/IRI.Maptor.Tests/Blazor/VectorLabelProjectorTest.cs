using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Blazor.Rendering;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Blazor;

/// <summary>The web map's label widths as estimated without a browser, and the SLD's say in a label style.</summary>
public class VectorLabelProjectorTest
{
    [Fact]
    public void EstimateWidth_GrowsWithTheTextAndTheSize()
    {
        Assert.True(VectorLabelProjector.EstimateWidth("Tower 152", 12) > VectorLabelProjector.EstimateWidth("Tower", 12));
        Assert.True(VectorLabelProjector.EstimateWidth("Tower", 24) > VectorLabelProjector.EstimateWidth("Tower", 12));
    }

    [Fact]
    public void EstimateWidth_CountsJoinedScriptsNarrower_AndMarksAsNothing()
    {
        // the same number of letters
        Assert.True(VectorLabelProjector.EstimateWidth("پستبر", 12) < VectorLabelProjector.EstimateWidth("TOWER", 12));

        Assert.Equal(VectorLabelProjector.EstimateWidth("بر", 12), VectorLabelProjector.EstimateWidth("بَر", 12));
    }

    [Fact]
    public void ApplyLabelOptions_TakesTheTextAndThePlacementFromTheSld()
    {
        const string sld = """
            <StyledLayerDescriptor version="1.0.0" xmlns="http://www.opengis.net/sld" xmlns:ogc="http://www.opengis.net/ogc">
              <NamedLayer><Name>towers</Name><UserStyle><FeatureTypeStyle><Rule>
                <TextSymbolizer>
                  <Label><ogc:PropertyName>voltage</ogc:PropertyName> kV</Label>
                  <VendorOption name="autoWrap">80</VendorOption>
                  <VendorOption name="maptor:priority">voltage</VendorOption>
                </TextSymbolizer>
              </Rule></FeatureTypeStyle></UserStyle></NamedLayer>
            </StyledLayerDescriptor>
            """;

        var style = SldStyleReader.ApplyLabelOptions(new MapLabelStyle("name", 12, null, null, null), sld);

        Assert.Equal("{voltage} kV", style!.Column);
        Assert.Equal(80, style.Placement!.WrapWidth);
        Assert.Equal("voltage", style.Placement.PriorityAttribute);
        Assert.Equal(12, style.SizePixels);
    }

    [Fact]
    public void ApplyLabelOptions_LeavesTheStyleAlone_WithoutATextSymbolizer()
    {
        var style = new MapLabelStyle("name", 12, null, null, null);

        Assert.Same(style, SldStyleReader.ApplyLabelOptions(style, "<not-an-sld/>"));
        Assert.Same(style, SldStyleReader.ApplyLabelOptions(style, null));
    }
}
