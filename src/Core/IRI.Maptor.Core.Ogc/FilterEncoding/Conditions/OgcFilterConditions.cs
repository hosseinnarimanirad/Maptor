using System;
using System.Collections.Generic;
using System.Linq;

namespace IRI.Maptor.Core.Ogc;

/// <summary>
/// Converts between an <see cref="OgcFilter"/> and the conditions a person builds
/// (<see cref="FilterConditionGroup"/>): comparisons of a field with a value, joined by And/Or, with one level
/// of groups inside. A filter with anything else (spatial, Not other than "is not null", deeper nesting, a
/// function or arithmetic) is not read, so its owner can keep it as it is.
/// </summary>
public static class OgcFilterConditions
{
    /// <summary>The conditions of <paramref name="filter"/>; false when it is empty or holds something conditions cannot say.</summary>
    public static bool TryRead(OgcFilter? filter, out FilterConditionGroup? group)
    {
        group = filter?.Predicate switch
        {
            null => null,
            OgcAnd allOf => ReadGroup(FilterConditionJoin.All, allOf.Predicates, isNested: false),
            OgcOr anyOf => ReadGroup(FilterConditionJoin.Any, anyOf.Predicates, isNested: false),
            var single => ReadCondition(single) is { } condition ? new FilterConditionGroup { Items = { condition } } : null,
        };

        return group != null;
    }

    /// <summary>
    /// The fields <paramref name="filter"/> compares (none for no filter); false when it holds something
    /// conditions cannot say, so its fields are not known.
    /// </summary>
    public static bool TryReadFields(OgcFilter? filter, out IReadOnlyCollection<string> fields)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        fields = names;

        if (filter?.Predicate is null)
            return true;

        if (!TryRead(filter, out var group) || group is null)
            return false;

        CollectFields(group, names);

        return true;
    }

    private static void CollectFields(FilterNode node, HashSet<string> names)
    {
        if (node is FilterCondition condition && !string.IsNullOrWhiteSpace(condition.PropertyName))
            names.Add(condition.PropertyName!);

        if (node is FilterConditionGroup group)
        {
            foreach (var item in group.Items)
                CollectFields(item, names);
        }
    }

    /// <summary>
    /// The filter of <paramref name="group"/>, or null when it says nothing. A condition without a field and
    /// a group without conditions are left out; what is left alone in its group is written without the group,
    /// so one condition is a bare comparison.
    /// </summary>
    public static OgcFilter? ToFilter(FilterConditionGroup? group)
    {
        var predicate = group is null ? null : WriteGroup(group);

        return predicate is null ? null : new OgcFilter { Predicate = predicate };
    }

    #region Reading

    private static FilterConditionGroup? ReadGroup(FilterConditionJoin join, List<OgcFilterBase>? predicates, bool isNested)
    {
        if (predicates is null || predicates.Count == 0)
            return null;

        var result = new FilterConditionGroup { Join = join };

        foreach (var predicate in predicates)
        {
            FilterNode? node = predicate switch
            {
                OgcAnd allOf when !isNested => ReadGroup(FilterConditionJoin.All, allOf.Predicates, isNested: true),
                OgcOr anyOf when !isNested => ReadGroup(FilterConditionJoin.Any, anyOf.Predicates, isNested: true),
                LogicalOperator _ => null,
                _ => ReadCondition(predicate),
            };

            if (node is null)
                return null;

            result.Items.Add(node);
        }

        return result;
    }

    private static FilterCondition? ReadCondition(OgcFilterBase? predicate)
    {
        switch (predicate)
        {
            case OgcPropertyIsEqualTo p when p.MatchCase:
                return ReadComparison(FilterComparisonOperator.Equal, p.Expressions);

            case OgcPropertyIsNotEqualTo p when p.MatchCase:
                return ReadComparison(FilterComparisonOperator.NotEqual, p.Expressions);

            case OgcPropertyIsLessThan p:
                return ReadComparison(FilterComparisonOperator.LessThan, p.Expressions);

            case OgcPropertyIsGreaterThan p:
                return ReadComparison(FilterComparisonOperator.GreaterThan, p.Expressions);

            case OgcPropertyIsLessThanOrEqualTo p:
                return ReadComparison(FilterComparisonOperator.LessThanOrEqual, p.Expressions);

            case OgcPropertyIsGreaterThanOrEqualTo p:
                return ReadComparison(FilterComparisonOperator.GreaterThanOrEqual, p.Expressions);

            case OgcPropertyIsLike p:
                var like = ReadComparison(FilterComparisonOperator.Like, p.Expressions);

                if (like != null)
                {
                    like.WildCard = p.WildCard ?? like.WildCard;
                    like.SingleChar = p.SingleChar ?? like.SingleChar;
                    like.EscapeChar = p.EscapeChar ?? like.EscapeChar;
                    like.MatchCase = p.MatchCase;
                }

                return like;

            case OgcPropertyIsNull p when p.Expression is OgcPropertyName name:
                return new FilterCondition { PropertyName = name.Value, Operator = FilterComparisonOperator.IsNull };

            case OgcNot negation when negation.Predicate is OgcPropertyIsNull p && p.Expression is OgcPropertyName name:
                return new FilterCondition { PropertyName = name.Value, Operator = FilterComparisonOperator.IsNotNull };

            case OgcPropertyIsBetween p when p.Expression is OgcPropertyName name
                                             && p.LowerBoundary?.Expression is OgcLiteral lower
                                             && p.UpperBoundary?.Expression is OgcLiteral upper:
                return new FilterCondition
                {
                    PropertyName = name.Value,
                    Operator = FilterComparisonOperator.Between,
                    Value = lower.Value,
                    UpperValue = upper.Value,
                };

            default:
                return null;
        }
    }

    // field first, then the value as written: the only shape a condition row can show
    private static FilterCondition? ReadComparison(FilterComparisonOperator @operator, List<OgcExpression>? expressions)
    {
        if (expressions is null || expressions.Count != 2 || !(expressions[0] is OgcPropertyName name) || !(expressions[1] is OgcLiteral literal))
            return null;

        return new FilterCondition { PropertyName = name.Value, Operator = @operator, Value = literal.Value };
    }

    #endregion

    #region Writing

    private static OgcFilterBase? WriteGroup(FilterConditionGroup group)
    {
        var parts = group.Items
            .Select(item => item switch
            {
                FilterCondition condition => WriteCondition(condition),
                FilterConditionGroup inner => WriteGroup(inner),
                _ => null,
            })
            .Where(part => part != null)
            .Select(part => part!)
            .ToList();

        if (parts.Count == 0)
            return null;

        if (parts.Count == 1)
            return parts[0];

        return group.Join == FilterConditionJoin.Any
            ? new OgcOr { Predicates = parts }
            : (OgcFilterBase)new OgcAnd { Predicates = parts };
    }

    private static OgcFilterBase? WriteCondition(FilterCondition condition)
    {
        if (string.IsNullOrWhiteSpace(condition.PropertyName))
            return null;

        var property = new OgcPropertyName { Value = condition.PropertyName };
        var literal = new OgcLiteral { Value = condition.Value };

        switch (condition.Operator)
        {
            case FilterComparisonOperator.NotEqual:
                return new OgcPropertyIsNotEqualTo { Expressions = { property, literal } };

            case FilterComparisonOperator.LessThan:
                return new OgcPropertyIsLessThan { Expressions = { property, literal } };

            case FilterComparisonOperator.GreaterThan:
                return new OgcPropertyIsGreaterThan { Expressions = { property, literal } };

            case FilterComparisonOperator.LessThanOrEqual:
                return new OgcPropertyIsLessThanOrEqualTo { Expressions = { property, literal } };

            case FilterComparisonOperator.GreaterThanOrEqual:
                return new OgcPropertyIsGreaterThanOrEqualTo { Expressions = { property, literal } };

            case FilterComparisonOperator.Like:
                return new OgcPropertyIsLike
                {
                    Expressions = { property, literal },
                    WildCard = condition.WildCard,
                    SingleChar = condition.SingleChar,
                    EscapeChar = condition.EscapeChar,
                    MatchCase = condition.MatchCase,
                };

            case FilterComparisonOperator.IsNull:
                return new OgcPropertyIsNull { Expression = property };

            case FilterComparisonOperator.IsNotNull:
                return new OgcNot { Predicate = new OgcPropertyIsNull { Expression = property } };

            case FilterComparisonOperator.Between:
                return new OgcPropertyIsBetween
                {
                    Expression = property,
                    LowerBoundary = new LowerBoundary { Expression = literal },
                    UpperBoundary = new UpperBoundary { Expression = new OgcLiteral { Value = condition.UpperValue } },
                };

            default:
                return new OgcPropertyIsEqualTo { Expressions = { property, literal } };
        }
    }

    #endregion
}
