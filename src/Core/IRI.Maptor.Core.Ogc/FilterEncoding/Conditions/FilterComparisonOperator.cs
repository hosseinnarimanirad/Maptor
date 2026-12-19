namespace IRI.Maptor.Core.Ogc;

/// <summary>
/// The comparisons a <see cref="FilterCondition"/> can make. Unlike <see cref="ComparisonOperatorType"/> (the
/// names a service advertises in its filter capabilities) this is the list a person picks from, so the null
/// check comes as its two readings.
/// </summary>
public enum FilterComparisonOperator
{
    Equal,
    NotEqual,
    LessThan,
    GreaterThan,
    LessThanOrEqual,
    GreaterThanOrEqual,
    Like,
    IsNull,
    IsNotNull,
    Between
}
