using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Topology.RuleTypes;
using IRI.Maptor.Presentation.Wpf.Controls;

namespace IRI.Maptor.Presentation.Wpf.Topology;

/// <summary>One kind of a rule as its guide shows it: the figure, how the kind is reported now, its name and what it means.</summary>
public sealed record TopologyRuleGuideCard(TopologyGuideCase Case, TopologyGuideBadge Badge, string Title, string Text);

/// <summary>What the lamp beside a rule opens: the rule's name, what it checks, and a card per kind it reports.</summary>
public sealed record TopologyRuleGuidePage(string Title, string Summary, IReadOnlyList<TopologyRuleGuideCard> Cards);

/// <summary>
/// Builds the guide of a rule from the Rules panel's rows (2026-12-09). The texts are resource keys:
/// <c>topology_ruleGuide_{ruleType}</c> for the rule and <c>topology_kindGuide_{ruleType}_{kind}</c> for a kind; an
/// app that words a rule itself may add <c>{prefix}_guide</c> and <c>{prefix}_{kind}_guide</c>. The figures are the
/// guide pages' own (<see cref="TopologyCaseFigure"/>).
/// </summary>
public static class TopologyRuleGuide
{
    private static readonly Dictionary<string, TopologyGuideCase> Cases = new(StringComparer.Ordinal)
    {
        [Key(GeometryValidRuleType.TypeId, "NoGeometry")] = TopologyGuideCase.GeometryInvalid,
        [Key(GeometryValidRuleType.TypeId, "ClosedRing")] = TopologyGuideCase.GeometryClosedRing,
        [Key(GeometryValidRuleType.TypeId, "RepeatedPoint")] = TopologyGuideCase.GeometryRepeatedPoint,
        [Key(GeometryValidRuleType.TypeId, "TooFewPoints")] = TopologyGuideCase.GeometryTooFewPoints,
        [Key(GeometryValidRuleType.TypeId, "ZeroAreaRing")] = TopologyGuideCase.GeometryZeroAreaRing,
        [Key(GeometryValidRuleType.TypeId, "InvalidCoordinate")] = TopologyGuideCase.GeometryInvalidCoordinate,
        [Key(GeometryValidRuleType.TypeId, "CoordinateOutOfRange")] = TopologyGuideCase.GeometryOutOfRange,
        [Key(GeometryValidRuleType.TypeId, "WrongRingOrientation")] = TopologyGuideCase.GeometryWrongOrientation,
        [Key(GeometryValidRuleType.TypeId, GeometryValidRuleType.RingSelfIntersection)] = TopologyGuideCase.GeometryRingCrossing,

        [Key(DistinctPointsRuleType.TypeId, DistinctPointsRuleType.SamePlace)] = TopologyGuideCase.PointsSamePlace,
        [Key(DistinctPointsRuleType.TypeId, DistinctPointsRuleType.Close)] = TopologyGuideCase.PointsClose,
        [Key(DistinctPointsRuleType.TypeId, DistinctPointsRuleType.Chain)] = TopologyGuideCase.PointsChain,

        [Key(PointOnLineRuleType.TypeId, PointOnLineRuleType.NearLine)] = TopologyGuideCase.PointNearLine,
        [Key(PointOnLineRuleType.TypeId, PointOnLineRuleType.FarFromLines)] = TopologyGuideCase.PointFarFromLines,
        [Key(LineEndCoveredRuleType.TypeId, LineEndCoveredRuleType.Start)] = TopologyGuideCase.LineEndNotCovered,
        [Key(LineEndCoveredRuleType.TypeId, LineEndCoveredRuleType.End)] = TopologyGuideCase.LineEndNotCovered,
        [Key(LineCarriesPointsRuleType.TypeId, LineCarriesPointsRuleType.TooFewPoints)] = TopologyGuideCase.LineTooFewPoints,
        [Key(PointOnOneLineRuleType.TypeId, PointOnOneLineRuleType.OnSeveralLines)] = TopologyGuideCase.PointOnSeveralLines,

        [Key(SequenceAlongLineRuleType.TypeId, SequenceAlongLineRuleType.Missing)] = TopologyGuideCase.SequenceMissing,
        [Key(SequenceAlongLineRuleType.TypeId, SequenceAlongLineRuleType.Duplicate)] = TopologyGuideCase.SequenceDuplicate,
        [Key(SequenceAlongLineRuleType.TypeId, SequenceAlongLineRuleType.OutOfOrder)] = TopologyGuideCase.SequenceOutOfOrder,
        [Key(SequenceAlongLineRuleType.TypeId, SequenceAlongLineRuleType.Gap)] = TopologyGuideCase.SequenceGap,
        [Key(SequenceAlongLineRuleType.TypeId, SequenceAlongLineRuleType.DirectionUndecided)] = TopologyGuideCase.SequenceDirectionUndecided,

        [Key(LineEndsConnectRuleType.TypeId, LineEndsConnectRuleType.UnsnappedEnd)] = TopologyGuideCase.EndUnsnapped,
        [Key(LineEndsConnectRuleType.TypeId, LineEndsConnectRuleType.Overshoot)] = TopologyGuideCase.EndOvershoot,
        [Key(LineEndsConnectRuleType.TypeId, LineEndsConnectRuleType.Undershoot)] = TopologyGuideCase.EndUndershoot,
        [Key(LineEndsConnectRuleType.TypeId, LineEndsConnectRuleType.FreeEnd)] = TopologyGuideCase.EndFree,
        [Key(LineEndsConnectRuleType.TypeId, LineEndsConnectRuleType.Chain)] = TopologyGuideCase.EndChain,

        [Key(PartsJoinRuleType.TypeId, PartsJoinRuleType.Gap)] = TopologyGuideCase.PartsGap,
        [Key(PartsJoinRuleType.TypeId, PartsJoinRuleType.DetachedPart)] = TopologyGuideCase.PartsDetached,
        [Key(PartsJoinRuleType.TypeId, PartsJoinRuleType.Branch)] = TopologyGuideCase.PartsBranch,
        [Key(PartsJoinRuleType.TypeId, PartsJoinRuleType.OutOfOrder)] = TopologyGuideCase.PartsOutOfOrder,
        [Key(PartsJoinRuleType.TypeId, PartsJoinRuleType.ReversedPart)] = TopologyGuideCase.PartsReversed,

        [Key(DistinctLinesRuleType.TypeId, DistinctLinesRuleType.WholeLine)] = TopologyGuideCase.LinesDuplicate,
        [Key(DistinctLinesRuleType.TypeId, DistinctLinesRuleType.SharedStretch)] = TopologyGuideCase.LinesSharedStretch,
        [Key(TouchAndReturnRuleType.TypeId, TouchAndReturnRuleType.TouchAndReturn)] = TopologyGuideCase.TouchAndReturn,
        [Key(LineNoSelfIntersectRuleType.TypeId, LineNoSelfIntersectRuleType.Crosses)] = TopologyGuideCase.LineSelfCross,
        [Key(LineNoSelfIntersectRuleType.TypeId, LineNoSelfIntersectRuleType.Overlaps)] = TopologyGuideCase.LineSelfOverlap,

        [Key(PolygonsNoOverlapRuleType.TypeId, PolygonsNoOverlapRuleType.Duplicate)] = TopologyGuideCase.PolygonsDuplicate,
        [Key(PolygonsNoOverlapRuleType.TypeId, PolygonsNoOverlapRuleType.Inside)] = TopologyGuideCase.PolygonInside,
        [Key(PolygonsNoOverlapRuleType.TypeId, PolygonsNoOverlapRuleType.Overlap)] = TopologyGuideCase.PolygonsOverlap,
        [Key(PolygonsNoOverlapRuleType.TypeId, PolygonsNoOverlapRuleType.ThinOverlap)] = TopologyGuideCase.PolygonsThinOverlap,
        [Key(PolygonsNoGapRuleType.TypeId, PolygonsNoGapRuleType.Sliver)] = TopologyGuideCase.PolygonsSliver,
        [Key(PolygonsNoGapRuleType.TypeId, PolygonsNoGapRuleType.EnclosedGap)] = TopologyGuideCase.PolygonsEnclosedGap,
    };

    private static string Key(string ruleTypeId, string kind) => ruleTypeId + "/" + kind;

    /// <summary>The figure of a kind; <see cref="TopologyGuideCase.None"/> for a kind the library has no figure for.</summary>
    public static TopologyGuideCase CaseOf(string ruleTypeId, string kind)
        => Cases.TryGetValue(Key(ruleTypeId, kind), out var guideCase) ? guideCase : TopologyGuideCase.None;

    /// <summary>The resource key of what a rule type checks.</summary>
    public static string SummaryKey(string ruleTypeId) => $"topology_ruleGuide_{ruleTypeId}";

    /// <summary>The resource key of what a kind means.</summary>
    public static string KindKey(string ruleTypeId, string kind) => $"topology_kindGuide_{ruleTypeId}_{kind}";

    /// <summary>
    /// The guide of the rule the rows stand for: one rule, or the same rule on several layers (then every kind that
    /// can occur on any of them is shown, once, as the first row with it reports it).
    /// </summary>
    public static TopologyRuleGuidePage? For(IReadOnlyList<TopologyRuleRow> rows)
    {
        if (rows is null || rows.Count == 0)
            return null;

        var rule = rows[0].Rule;
        var prefix = rule.MessageKeyPrefix;

        var summary = TopologyMessages.Text(prefix is null ? null : prefix + "_guide")
                      ?? TopologyMessages.Text(SummaryKey(rule.RuleTypeId))
                      ?? string.Empty;

        var cards = new List<TopologyRuleGuideCard>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var kind in rows.SelectMany(r => r.Kinds))
        {
            if (!seen.Add(kind.Kind))
                continue;

            var text = TopologyMessages.Text(prefix is null ? null : $"{prefix}_{kind.Kind}_guide")
                       ?? TopologyMessages.Text(KindKey(rule.RuleTypeId, kind.Kind))
                       ?? string.Empty;

            var badge = kind.Setting.Value switch
            {
                TopologyKindSetting.Error => TopologyGuideBadge.Error,
                TopologyKindSetting.Warning => TopologyGuideBadge.Warning,
                TopologyKindSetting.Info => TopologyGuideBadge.Notice,
                _ => TopologyGuideBadge.None,
            };

            cards.Add(new TopologyRuleGuideCard(CaseOf(rule.RuleTypeId, kind.Kind), badge, kind.Text, text));
        }

        return new TopologyRuleGuidePage(rows[0].Title, summary, cards);
    }
}
