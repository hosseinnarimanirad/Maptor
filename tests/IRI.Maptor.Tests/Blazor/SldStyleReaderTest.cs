using System.Collections.Generic;
using System.Linq;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Blazor.Rendering;

namespace IRI.Maptor.Tests.Blazor;

public class SldStyleReaderTest
{
    private const int WebMercatorSrid = 3857;

    private const string LinesByVoltage = """
        <?xml version="1.0" encoding="UTF-8"?>
        <StyledLayerDescriptor version="1.0.0" xmlns="http://www.opengis.net/sld" xmlns:ogc="http://www.opengis.net/ogc">
          <NamedLayer>
            <Name>lines</Name>
            <UserStyle>
              <Name>by voltage</Name>
              <FeatureTypeStyle>
                <Rule>
                  <ogc:Filter>
                    <ogc:PropertyIsEqualTo>
                      <ogc:PropertyName>kv</ogc:PropertyName>
                      <ogc:Literal>400</ogc:Literal>
                    </ogc:PropertyIsEqualTo>
                  </ogc:Filter>
                  <MaxScaleDenominator>1000000</MaxScaleDenominator>
                  <LineSymbolizer>
                    <Stroke>
                      <CssParameter name="stroke">#ff0000</CssParameter>
                      <CssParameter name="stroke-width">3</CssParameter>
                      <CssParameter name="stroke-dasharray">4 2</CssParameter>
                    </Stroke>
                  </LineSymbolizer>
                </Rule>
                <Rule>
                  <ElseFilter/>
                  <LineSymbolizer>
                    <Stroke>
                      <CssParameter name="stroke">#0000ff</CssParameter>
                      <CssParameter name="stroke-opacity">0.5</CssParameter>
                    </Stroke>
                  </LineSymbolizer>
                </Rule>
              </FeatureTypeStyle>
            </UserStyle>
          </NamedLayer>
        </StyledLayerDescriptor>
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("this is not an SLD")]
    public void Read_WithoutAReadableDocument_GivesNoRules(string? sld)
    {
        Assert.Null(SldStyleReader.Read(sld));
    }

    [Fact]
    public void Read_TurnsEachSymbolizerIntoARule()
    {
        var rules = SldStyleReader.Read(LinesByVoltage);

        Assert.NotNull(rules);
        Assert.Equal(2, rules.Count);

        Assert.Equal("#ff0000", rules[0].Stroke);
        Assert.Equal("transparent", rules[0].Fill);
        Assert.Equal(3, rules[0].LineWidth);
        Assert.Equal(new double[] { 4, 2 }, rules[0].Dash);
        Assert.False(rules[0].IsElse);
        Assert.NotNull(rules[0].Filter);

        Assert.Equal("rgba(0,0,255,0.5)", rules[1].Stroke);
        Assert.Null(rules[1].Dash);
        Assert.True(rules[1].IsElse);
    }

    [Fact]
    public void Rule_DrawsOnlyInsideItsScaleRange()
    {
        var rule = SldStyleReader.Read(LinesByVoltage)![0];

        Assert.True(rule.IsInScaleRange(500_000));
        Assert.False(rule.IsInScaleRange(1_000_000));
        Assert.False(rule.IsInScaleRange(2_000_000));
    }

    [Fact]
    public void Layer_SortsItsFeaturesIntoTheRulesThatDrawThem()
    {
        var layer = new MapVectorLayer
        {
            Id = "lines",
            Title = "lines",
            IsVisible = true,
            Rules = SldStyleReader.Read(LinesByVoltage),
            Features = FeatureSet<Point>.Create("lines", new List<Feature<Point>>
            {
                LineWith(kv: 400),
                LineWith(kv: 230),
                LineWith(kv: 400),
            }),
        };

        var ruleFeatures = layer.RuleFeatures;

        Assert.Equal(new[] { 0, 2 }, ruleFeatures[0]);

        // The "everything else" rule gets exactly the features no filter accepted.
        Assert.Equal(new[] { 1 }, ruleFeatures[1]);
    }

    [Fact]
    public void Projector_DrawsOneCommandPerRuleInScale()
    {
        var viewport = new MapViewport(centerLongitude: 2.35, centerLatitude: 48.85, zoomLevel: 14);

        viewport.Resize(800, 600);

        var a = viewport.ScreenToWebMercator(100, 100);
        var b = viewport.ScreenToWebMercator(300, 200);

        var layer = new MapVectorLayer
        {
            Id = "lines",
            Title = "lines",
            IsVisible = true,
            Rules = SldStyleReader.Read(LinesByVoltage),
            Features = FeatureSet<Point>.Create("lines", new List<Feature<Point>>
            {
                LineWith(kv: 400, a, b),
                LineWith(kv: 230, a, b),
            }),
        };

        var commands = VectorProjector.Project([layer], viewport);

        Assert.Equal(new[] { "#ff0000", "rgba(0,0,255,0.5)" }, commands.Select(command => command.Stroke));
        Assert.All(commands, command => Assert.Single(command.Paths));
    }

    [Fact]
    public void Projector_WritesLabelsFromTheLabelColumn_AndKeepsThemApart()
    {
        var viewport = new MapViewport(centerLongitude: 2.35, centerLatitude: 48.85, zoomLevel: 14);

        viewport.Resize(800, 600);

        var here = viewport.ScreenToWebMercator(200, 200);
        var sameSpot = viewport.ScreenToWebMercator(201, 200);
        var farAway = viewport.ScreenToWebMercator(600, 400);

        var layer = new MapVectorLayer
        {
            Id = "towers",
            Title = "towers",
            IsVisible = true,
            Labels = new MapLabelStyle("name", SizePixels: 12, Color: "#FF000000", MinZoomLevel: 10, MaxZoomLevel: null),
            Features = FeatureSet<Point>.Create("towers", new List<Feature<Point>>
            {
                PointWith("T-1", here),
                PointWith("T-2", sameSpot),
                PointWith("T-3", farAway),
            }),
        };

        var labels = VectorProjector.Project([layer], viewport).Single(command => command.Labels is not null).Labels!;

        // a point label that does not fit takes another place around its point (VectorLabelProjector, since the
        // labels step 6-7): T-2 is written beside T-1, not on it
        Assert.Equal(new[] { "T-1", "T-2", "T-3" }, labels.Items.Select(item => item.Text));

        var height = labels.Size * 1.3;

        for (var i = 0; i < labels.Items.Count; i++)
        {
            for (var j = 0; j < labels.Items.Count; j++)
            {
                if (i == j)
                    continue;

                var (a, b) = (labels.Items[i], labels.Items[j]);

                var width = VectorLabelProjector.EstimateWidth(a.Text, labels.Size);

                Assert.False(
                    System.Math.Abs(a.X - b.X) < width && System.Math.Abs(a.Y - b.Y) < height,
                    $"{a.Text} at ({a.X}, {a.Y}) is written over {b.Text} at ({b.X}, {b.Y})");
            }
        }

        // with no place left around a crowded spot, the rest are left out
        layer.Features = FeatureSet<Point>.Create("towers", Enumerable.Range(1, 30).Select(i => PointWith($"T-{i}", here)).ToList());

        var crowded = VectorProjector.Project([layer], viewport).Single(command => command.Labels is not null).Labels!;

        Assert.InRange(crowded.Items.Count, 1, 29);

        layer.IsLabelVisible = false;

        Assert.DoesNotContain(VectorProjector.Project([layer], viewport), command => command.Labels is not null);
    }

    private static Feature<Point> LineWith(int kv, Point? from = null, Point? to = null)
    {
        var line = Geometry<Point>.CreatePointOrLineString(
            new List<Point> { from ?? new Point(0, 0), to ?? new Point(100, 100) },
            WebMercatorSrid);

        return new Feature<Point>(line, new Dictionary<string, object> { ["kv"] = kv });
    }

    private static Feature<Point> PointWith(string name, Point position) =>
        new(Geometry<Point>.Create(position.X, position.Y, WebMercatorSrid), new Dictionary<string, object> { ["name"] = name });
}
