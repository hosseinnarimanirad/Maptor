using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Serialization;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Core.Spatial.Primitives;

using Point = IRI.Maptor.Core.Common.Primitives.Point;
using Op = IRI.Maptor.Core.Ogc.FilterComparisonOperator;

namespace IRI.Maptor.Tests.OGC;

// The conditions a person builds in the rule filter editor (field, comparison, value; And/Or; one level of
// groups) and the OGC filter they are saved as.
public class OgcFilterConditionsTest
{
    private static FilterCondition C(string? field, Op op, string? value = null, string? upper = null)
        => new() { PropertyName = field, Operator = op, Value = value, UpperValue = upper };

    private static FilterConditionGroup G(FilterConditionJoin join, params FilterNode[] items)
        => new() { Join = join, Items = items.ToList() };

    private static FilterConditionGroup All(params FilterNode[] items) => G(FilterConditionJoin.All, items);

    private static FilterConditionGroup Any(params FilterNode[] items) => G(FilterConditionJoin.Any, items);

    private static Feature<Point> F(object? voltage, object? status)
        => new(null!, new Dictionary<string, object> { ["Voltage"] = voltage!, ["Status"] = status! });

    // a tree as one line, to compare two of them
    private static string Text(FilterNode node) => node switch
    {
        FilterCondition c => $"{c.PropertyName} {c.Operator} {c.Value}|{c.UpperValue}",
        FilterConditionGroup g => $"{g.Join}({string.Join(", ", g.Items.Select(Text))})",
        _ => "?",
    };

    private static FilterConditionGroup Read(OgcFilter? filter)
    {
        Assert.True(OgcFilterConditions.TryRead(filter, out var group));
        return group!;
    }

    private static OgcFilter ThroughXml(OgcFilter filter)
    {
        var serializer = new XmlSerializer(typeof(OgcFilter));
        using var writer = new StringWriter();
        serializer.Serialize(writer, filter);
        using var reader = new StringReader(writer.ToString());
        return (OgcFilter)serializer.Deserialize(reader)!;
    }

    [Theory]
    [InlineData(Op.Equal, typeof(OgcPropertyIsEqualTo))]
    [InlineData(Op.NotEqual, typeof(OgcPropertyIsNotEqualTo))]
    [InlineData(Op.LessThan, typeof(OgcPropertyIsLessThan))]
    [InlineData(Op.GreaterThan, typeof(OgcPropertyIsGreaterThan))]
    [InlineData(Op.LessThanOrEqual, typeof(OgcPropertyIsLessThanOrEqualTo))]
    [InlineData(Op.GreaterThanOrEqual, typeof(OgcPropertyIsGreaterThanOrEqualTo))]
    [InlineData(Op.Like, typeof(OgcPropertyIsLike))]
    [InlineData(Op.IsNull, typeof(OgcPropertyIsNull))]
    [InlineData(Op.IsNotNull, typeof(OgcNot))]
    [InlineData(Op.Between, typeof(OgcPropertyIsBetween))]
    public void OneCondition_IsWrittenBare_AndReadBack(Op op, Type written)
    {
        var hasValue = op != Op.IsNull && op != Op.IsNotNull;
        var conditions = All(C("Voltage", op, hasValue ? "230" : null, op == Op.Between ? "400" : null));

        var filter = OgcFilterConditions.ToFilter(conditions)!;

        Assert.IsType(written, filter.Predicate);
        Assert.Equal(Text(conditions), Text(Read(filter)));
        Assert.Equal(Text(conditions), Text(Read(ThroughXml(filter))));
    }

    [Fact]
    public void Group_IsWrittenAsAndOrOr()
    {
        var both = new[] { C("Voltage", Op.Equal, "400"), C("Status", Op.Equal, "active") };

        Assert.IsType<OgcAnd>(OgcFilterConditions.ToFilter(All(both))!.Predicate);
        Assert.IsType<OgcOr>(OgcFilterConditions.ToFilter(Any(both))!.Predicate);
    }

    [Fact]
    public void NestedGroup_KeepsItsPlaceAndJoin()
    {
        var conditions = All(
            C("Voltage", Op.GreaterThanOrEqual, "230"),
            Any(C("Status", Op.Equal, "active"), C("Status", Op.Equal, "planned")),
            C("Voltage", Op.LessThan, "765"));

        var filter = ThroughXml(OgcFilterConditions.ToFilter(conditions)!);

        Assert.Equal("All(Voltage GreaterThanOrEqual 230|, Any(Status Equal active|, Status Equal planned|), Voltage LessThan 765|)", Text(Read(filter)));
    }

    [Fact]
    public void EmptyRowsAndGroups_AreLeftOut()
    {
        var conditions = All(
            C(" ", Op.Equal, "x"),
            Any(C(null, Op.Equal, "y")),
            Any(C("Status", Op.Equal, "active"), C("", Op.Equal, "z")));

        var filter = OgcFilterConditions.ToFilter(conditions)!;

        // one condition is left: no And, no Or around it
        Assert.IsType<OgcPropertyIsEqualTo>(filter.Predicate);
        Assert.Equal("All(Status Equal active|)", Text(Read(filter)));
    }

    [Fact]
    public void NothingToSay_IsNoFilter()
    {
        Assert.Null(OgcFilterConditions.ToFilter(null));
        Assert.Null(OgcFilterConditions.ToFilter(All()));
        Assert.Null(OgcFilterConditions.ToFilter(All(C(null, Op.Equal, "x"), Any())));
    }

    [Fact]
    public void Like_KeepsThePatternCharactersOfTheFile()
    {
        var filter = new OgcFilter
        {
            Predicate = new OgcPropertyIsLike
            {
                Expressions = { new OgcPropertyName { Value = "Status" }, new OgcLiteral { Value = "act%" } },
                WildCard = "%",
                SingleChar = "_",
                EscapeChar = "!",
                MatchCase = false,
            },
        };

        var written = (OgcPropertyIsLike)OgcFilterConditions.ToFilter(Read(filter))!.Predicate;

        Assert.Equal("%", written.WildCard);
        Assert.Equal("_", written.SingleChar);
        Assert.Equal("!", written.EscapeChar);
        Assert.False(written.MatchCase);
        Assert.True(new OgcFilter { Predicate = written }.ParseFilter()(F(400, "ACTIVE")));
    }

    public static IEnumerable<object?[]> NotConditions()
    {
        static OgcPropertyIsEqualTo Equal() => new() { Expressions = { new OgcPropertyName { Value = "Status" }, new OgcLiteral { Value = "active" } } };

        yield return new object?[] { "no filter", null };
        yield return new object?[] { "empty filter", new OgcFilter() };
        yield return new object?[] { "spatial", new OgcFilter { Predicate = new OgcBBOX() } };
        yield return new object?[] { "not", new OgcFilter { Predicate = new OgcNot { Predicate = Equal() } } };
        yield return new object?[] { "spatial inside and", new OgcFilter { Predicate = new OgcAnd { Predicates = { Equal(), new OgcBBOX() } } } };
        yield return new object?[] { "empty and", new OgcFilter { Predicate = new OgcAnd() } };
        yield return new object?[] { "two levels of groups", new OgcFilter { Predicate = new OgcAnd { Predicates = { Equal(), new OgcOr { Predicates = { Equal(), new OgcAnd { Predicates = { Equal(), Equal() } } } } } } } };
        yield return new object?[] { "value before field", new OgcFilter { Predicate = new OgcPropertyIsEqualTo { Expressions = { new OgcLiteral { Value = "active" }, new OgcPropertyName { Value = "Status" } } } } };
        yield return new object?[] { "function", new OgcFilter { Predicate = new OgcPropertyIsEqualTo { Expressions = { new OgcFunction(), new OgcLiteral { Value = "active" } } } } };
        yield return new object?[] { "ignores case", new OgcFilter { Predicate = new OgcPropertyIsEqualTo { MatchCase = false, Expressions = { new OgcPropertyName { Value = "Status" }, new OgcLiteral { Value = "active" } } } } };
    }

    [Theory]
    [MemberData(nameof(NotConditions))]
    public void WhatConditionsCannotSay_IsNotRead(string what, OgcFilter? filter)
    {
        Assert.False(OgcFilterConditions.TryRead(filter, out var group), what);
        Assert.Null(group);
    }

    [Fact]
    public void WrittenFilter_PassesTheFeaturesTheConditionsDescribe()
    {
        // 230 or more, and (active or planned), and a status at all
        var conditions = All(
            C("Voltage", Op.GreaterThanOrEqual, "230"),
            Any(C("Status", Op.Equal, "active"), C("Status", Op.Like, "plan*")),
            C("Status", Op.IsNotNull));

        var passes = ThroughXml(OgcFilterConditions.ToFilter(conditions)!).ParseFilter();

        Assert.True(passes(F(400, "active")));
        Assert.True(passes(F(230, "planned")));
        Assert.False(passes(F(132, "active")));
        Assert.False(passes(F(400, "retired")));
        Assert.False(passes(F(400, null)));

        var between = OgcFilterConditions.ToFilter(Any(C("Voltage", Op.Between, "100", "200"), C("Status", Op.IsNull)))!.ParseFilter();

        Assert.True(between(F(132, "active")));
        Assert.True(between(F(400, null)));
        Assert.False(between(F(400, "active")));
    }
}
