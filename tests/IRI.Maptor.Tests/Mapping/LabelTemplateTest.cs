using System.Collections.Generic;

using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Core.Spatial.Labeling;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>A label's text from a template of fixed text and fields, its line breaks, and its SLD form.</summary>
public class LabelTemplateTest
{
    private static readonly Dictionary<string, object> _tower = new()
    {
        ["number"] = 152,
        ["line"] = "North",
        ["length"] = 12.345,
        ["note"] = "",
    };

    [Theory]
    [InlineData("{number} / {line}", "152 / North")]
    [InlineData("{length:0.0} km", "12.3 km")]
    [InlineData("Tower {number}", "Tower 152")]
    [InlineData("{{{number}}}", "{152}")]
    [InlineData("{number}\\n{line}", "152\nNorth")]
    public void Format_WritesFieldsAndFixedText(string template, string expected)
    {
        Assert.Equal(expected, LabelTemplate.Parse(template).Format(_tower));
    }

    [Fact]
    public void Format_LeavesOutAFieldWithoutAValue_AndTheSeparatorItLeavesHanging()
    {
        Assert.Equal("152", LabelTemplate.Parse("{number} / {note}").Format(_tower));
        Assert.Equal("152", LabelTemplate.Parse("{missing} - {number}").Format(_tower));
    }

    [Fact]
    public void Format_IsEmpty_WhenNoFieldHasAValue()
    {
        Assert.Equal(string.Empty, LabelTemplate.Parse("({note}) {missing} kV").Format(_tower));
    }

    [Fact]
    public void Format_ChangesFieldValuesOnly_ThroughTheConverter()
    {
        Assert.Equal("Tower [152]", LabelTemplate.Parse("Tower {number}").Format(_tower, value => "[" + value + "]"));
    }

    [Theory]
    [InlineData("name", false)]
    [InlineData("{name}", true)]
    [InlineData(null, false)]
    public void IsTemplate_TellsAFieldNameFromATemplate(string? text, bool expected)
    {
        Assert.Equal(expected, LabelTemplate.IsTemplate(text));
    }

    [Fact]
    public void Parse_AndToString_GiveTheTemplateBack()
    {
        const string template = "{number} / {length:0.0} km {{x}}";

        Assert.Equal(template, LabelTemplate.Parse(template).ToString());
    }

    // every letter 10 wide
    private static double Width(string text) => text.Length * 10;

    [Fact]
    public void Wrap_BreaksAtSpaces_WhenALineWouldPassTheWidth()
    {
        Assert.Equal("North 400 kV\nsubstation", LabelTextWrapper.Wrap("North 400 kV substation", 130, Width));
    }

    [Fact]
    public void Wrap_KeepsAShortText_AndALongWordWhole()
    {
        Assert.Equal("Tower 152", LabelTextWrapper.Wrap("Tower 152", 130, Width));
        Assert.Equal("a\nSupercalifragilistic\nb", LabelTextWrapper.Wrap("a Supercalifragilistic b", 50, Width));
    }

    [Fact]
    public void Wrap_KeepsTheLineBreaksAlreadyThere()
    {
        Assert.Equal("Tower\n152", LabelTextWrapper.Wrap("Tower\n152", 500, Width));
    }

    [Fact]
    public void Sld_APlainField_IsOnePropertyName_AndNoVendorOption()
    {
        var symbolizer = new TextSymbolizer();

        SldLabelTemplate.Write(symbolizer, "name");

        Assert.Equal("name", symbolizer.Label.PropertyName);
        Assert.Single(symbolizer.Label.Items);
        Assert.DoesNotContain(symbolizer.VendorOptions, option => option.Name == SldLabelTemplate.VendorOptionName);
        Assert.Equal("name", SldLabelTemplate.Read(symbolizer));
    }

    [Fact]
    public void Sld_ATemplate_IsMixedContent_AndIsReadBackWhole()
    {
        const string template = "{number} / {length:0.0} km";

        var symbolizer = new TextSymbolizer();

        SldLabelTemplate.Write(symbolizer, template);

        // text and properties in order, as other tools read a label
        Assert.Equal(4, symbolizer.Label.Items.Length);
        Assert.Equal("number", Assert.IsType<LabelPropertyName>(symbolizer.Label.Items[0]).Name);
        Assert.Equal(" / ", symbolizer.Label.Items[1]);

        Assert.Equal(template, SldLabelTemplate.Read(symbolizer));
    }

    [Fact]
    public void Sld_MixedContentWithoutTheVendorOption_BecomesATemplate()
    {
        var symbolizer = new TextSymbolizer
        {
            Label = new Label { Items = [new LabelPropertyName { Name = "voltage" }, " kV"] },
        };

        Assert.Equal("{voltage} kV", SldLabelTemplate.Read(symbolizer));
    }

    [Fact]
    public void Sld_ALabelOfTextAndProperties_SurvivesXml()
    {
        var symbolizer = new TextSymbolizer();

        SldLabelTemplate.Write(symbolizer, "{number} / {line}");

        var serializer = new System.Xml.Serialization.XmlSerializer(typeof(TextSymbolizer));

        using var writer = new System.IO.StringWriter();

        serializer.Serialize(writer, symbolizer);

        var read = (TextSymbolizer)serializer.Deserialize(new System.IO.StringReader(writer.ToString()))!;

        // without the vendor option: what another tool would have written
        read.VendorOptions.Clear();

        Assert.Equal("{number} / {line}", SldLabelTemplate.Read(read));
    }
}
