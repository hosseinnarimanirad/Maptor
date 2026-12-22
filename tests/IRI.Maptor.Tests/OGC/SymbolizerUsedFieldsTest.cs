using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.OGC;

// What a layer is drawn with: every symbolizer names the attributes it reads (a rule's filter, a label's text),
// and a layer whose source holds only those attributes for the map asks for their union. A filter given as code
// cannot say what it reads, and then the answer is "every attribute".
public class SymbolizerUsedFieldsTest
{
    private static OgcFilter Equal(string field, string value) => new()
    {
        Predicate = new OgcPropertyIsEqualTo { Expressions = { new OgcPropertyName { Value = field }, new OgcLiteral { Value = value } } },
    };

    private static LineSymbolizer Line() => new()
    {
        Stroke = new Stroke { CssParameters = { new CssParameter { Name = SldHelper.CssParameter_Stroke, Value = "#ff0000" } } },
    };

    private static List<Field> Fields(params string[] names) => names.Select(name => new Field { Name = name }).ToList();

    [Fact]
    public void AFilter_NamesTheFieldsItCompares()
    {
        var filter = OgcFilterConditions.ToFilter(new FilterConditionGroup
        {
            Items =
            {
                new FilterCondition { PropertyName = "Voltage", Operator = FilterComparisonOperator.Equal, Value = "400" },
                new FilterConditionGroup
                {
                    Join = FilterConditionJoin.Any,
                    Items =
                    {
                        new FilterCondition { PropertyName = "Status", Operator = FilterComparisonOperator.Equal, Value = "In service" },
                        new FilterCondition { PropertyName = "voltage", Operator = FilterComparisonOperator.Equal, Value = "230" },
                    },
                },
            },
        });

        Assert.True(OgcFilterConditions.TryReadFields(filter, out var fields));
        Assert.Equal(new[] { "Status", "Voltage" }, fields.OrderBy(f => f));

        Assert.True(OgcFilterConditions.TryReadFields(null, out var none));
        Assert.Empty(none);
    }

    [Fact]
    public void RulesOfAnSld_GiveTheirSymbolizersTheFilterFields_AndTheElseRuleAllOfThem()
    {
        var style = new FeatureTypeStyle
        {
            Rules =
            {
                new Rule { Name = "pe", Filter = Equal("Material", "PE"), Symbolizers = { Line() } },
                new Rule { Name = "old", Filter = Equal("Age", "Old"), Symbolizers = { Line() } },
                new Rule { Name = "all", Symbolizers = { Line() } },
                new Rule { Name = "other", ElseFilter = new ElseFilter(), Symbolizers = { Line() } },
            },
        };

        var symbolizers = style.Parse();

        Assert.Equal(new[] { "Material" }, symbolizers[0].UsedFields);
        Assert.Equal(new[] { "Age" }, symbolizers[1].UsedFields);
        Assert.Empty(symbolizers[2].UsedFields!);
        Assert.Equal(new[] { "Age", "Material" }, symbolizers[3].UsedFields!.OrderBy(f => f));
    }

    [Fact]
    public void ALabel_NamesItsField_OrTheFieldsOfItsTemplate()
    {
        Assert.Equal(new[] { "Name" }, new LabelSymbolizer(null!, "Name").UsedFields);
        Assert.Equal(new[] { "Number", "Line" }, new LabelSymbolizer(null!, "{Number} / {Line}").UsedFields);
        Assert.Equal(new[] { MapTextSld.LabelAttribute }, new LabelSymbolizer(null!).UsedFields);
    }

    [Fact]
    public void TheDrawColumns_AreTheUnion_AmongTheLayersFields()
    {
        var style = new FeatureTypeStyle { Rules = { new Rule { Filter = Equal("material", "PE"), Symbolizers = { Line() } } } };

        var symbolizers = style.Parse();

        symbolizers.Add(new LabelSymbolizer(null!, "Name"));
        symbolizers.Add(new LabelSymbolizer(null!));

        // the fields' own spelling and order; a field the layer does not have ("Label") is left out
        Assert.Equal(new[] { "Id", "Name", "Material" }.Skip(1), DrawColumns.Of(symbolizers, Fields("Id", "Name", "Material", "Owner")));

        Assert.Empty(DrawColumns.Of(new List<ISymbolizer>(), Fields("Id", "Name"))!);
    }

    [Fact]
    public void AFilterGivenAsCode_OrUnknownFields_MeanEveryAttribute()
    {
        var symbolizers = new FeatureTypeStyle { Rules = { new Rule { Symbolizers = { Line() } } } }.Parse();

        Assert.NotNull(DrawColumns.Of(symbolizers, Fields("Id", "Name")));
        Assert.Null(DrawColumns.Of(symbolizers, null));

        symbolizers[0].IsFilterPassed = feature => feature.Id > 10;

        Assert.Null(symbolizers[0].UsedFields);
        Assert.Null(DrawColumns.Of(symbolizers, Fields("Id", "Name")));
    }
}
