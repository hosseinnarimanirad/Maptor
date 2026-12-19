using System.Collections.Generic;

namespace IRI.Maptor.Core.Ogc;

/// <summary>A part of a filter as a person builds it: one condition, or a group of them.</summary>
public abstract class FilterNode { }

/// <summary>
/// One condition of a filter: field, comparison, value. Holds what was typed, nothing else; turning it into
/// an OGC filter and back is <see cref="OgcFilterConditions"/>.
/// </summary>
public class FilterCondition : FilterNode
{
    public string? PropertyName { get; set; }

    public FilterComparisonOperator Operator { get; set; } = FilterComparisonOperator.Equal;

    /// <summary>The value compared with; the lower limit of <see cref="FilterComparisonOperator.Between"/>; unused by the null checks.</summary>
    public string? Value { get; set; }

    /// <summary>The upper limit of <see cref="FilterComparisonOperator.Between"/>.</summary>
    public string? UpperValue { get; set; }

    // The pattern characters of Like. A filter read from a file keeps its own (many files use %), so the
    // pattern in Value means the same after saving.
    public string WildCard { get; set; } = "*";

    public string SingleChar { get; set; } = "?";

    public string EscapeChar { get; set; } = "\\";

    public bool MatchCase { get; set; } = true;
}

/// <summary>How the parts of a <see cref="FilterConditionGroup"/> are joined.</summary>
public enum FilterConditionJoin
{
    /// <summary>Every part must hold (And).</summary>
    All,

    /// <summary>One part is enough (Or).</summary>
    Any
}

/// <summary>
/// Conditions joined by All or Any, in the order they were written. The filter of a rule is one group; its
/// items may be groups themselves, one level deep (<see cref="OgcFilterConditions.TryRead"/> reads no deeper).
/// </summary>
public class FilterConditionGroup : FilterNode
{
    public FilterConditionJoin Join { get; set; } = FilterConditionJoin.All;

    public List<FilterNode> Items { get; set; } = new List<FilterNode>();
}
