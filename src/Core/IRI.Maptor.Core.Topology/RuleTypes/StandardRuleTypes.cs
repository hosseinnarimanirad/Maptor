using IRI.Maptor.Core.Topology.Fixes;
using IRI.Maptor.Core.Topology.FixTypes;
using IRI.Maptor.Core.Topology.Rules;

namespace IRI.Maptor.Core.Topology.RuleTypes;

/// <summary>The rule types and fix types that come with the library.</summary>
public static class StandardRuleTypes
{
    /// <summary>A new instance of every standard rule type.</summary>
    public static IReadOnlyList<ITopologyRuleType> All() => new ITopologyRuleType[]
    {
        new GeometryValidRuleType(),
        new DistinctPointsRuleType(),
        new PointOnLineRuleType(),
        new LineEndCoveredRuleType(),
        new LineCarriesPointsRuleType(),
        new PointOnOneLineRuleType(),
        new SequenceAlongLineRuleType(),
        new LineEndsConnectRuleType(),
        new PartsJoinRuleType(),
        new DistinctLinesRuleType(),
        new TouchAndReturnRuleType(),
        new LineNoSelfIntersectRuleType(),
        new PolygonsNoOverlapRuleType(),
        new PolygonsNoGapRuleType(),
    };

    /// <summary>A new instance of every standard fix type.</summary>
    public static IReadOnlyList<ITopologyFixType> AllFixes() => new ITopologyFixType[]
    {
        new PointOntoLineFix(),
        new SnapLineEndsFix(),
        new TrimOvershootFix(),
        new ExtendUndershootFix(),
        new DeleteDuplicateFix(DeleteDuplicateFix.PointsTypeId, DistinctPointsRuleType.TypeId, DistinctPointsRuleType.SamePlace, DistinctPointsRuleType.Close),
        new DeleteDuplicateFix(DeleteDuplicateFix.LinesTypeId, DistinctLinesRuleType.TypeId, DistinctLinesRuleType.WholeLine),
        new CutOverlapFix(),
        new DeleteDuplicateFix(DeleteDuplicateFix.PolygonsTypeId, PolygonsNoOverlapRuleType.TypeId, PolygonsNoOverlapRuleType.Duplicate),
        new GiveGapFix(),
    };

    /// <summary>A catalog with every standard rule type and fix type registered.</summary>
    public static TopologyRuleCatalog CreateCatalog()
    {
        var catalog = new TopologyRuleCatalog(All());

        foreach (var fix in AllFixes())
            catalog.RegisterFix(fix);

        return catalog;
    }
}