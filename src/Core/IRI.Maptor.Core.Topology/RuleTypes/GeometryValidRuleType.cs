using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Core.Topology.Findings;
using IRI.Maptor.Core.Topology.Rules;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Core.Topology.RuleTypes;

/// <summary>
/// R00, "geometry must be valid": runs <see cref="GeometryValidator"/> on layer A and reports each problem it
/// finds, one finding per problem. The kinds are the <see cref="GeometryIssueKind"/> names. A problem the
/// validator always fixes by itself (a ring wound the wrong way) is information; every other problem is an
/// error. On a polygon layer it also reports <c>RingSelfIntersection</c>: a ring that crosses itself or another ring
/// of its feature, or runs back over its own path (<see cref="SelfIntersections"/>). That is found here and not by
/// the validator, which cannot repair it: a feature the validator calls unrepairable is left out of the other rules.
/// </summary>
public sealed class GeometryValidRuleType : TopologyRuleTypeBase
{
    public const string TypeId = "geometryValid";

    public const string RingSelfIntersection = "RingSelfIntersection";

    public GeometryValidRuleType()
        : base(TypeId, false, Enum.GetValues(typeof(GeometryIssueKind))
            .Cast<GeometryIssueKind>()
            .Select(k => (k.ToString(), k.IsFixedAutomatically() ? IssueSeverity.Info : IssueSeverity.Error))
            .Append((RingSelfIntersection, IssueSeverity.Error))
            .ToArray())
    {
    }

    private static readonly GeometryIssueKind[] PointKinds =
    {
        GeometryIssueKind.NoGeometry, GeometryIssueKind.TooFewPoints, GeometryIssueKind.InvalidCoordinate, GeometryIssueKind.CoordinateOutOfRange,
    };

    /// <summary>
    /// What <see cref="GeometryValidator"/> can find on this geometry type: rings only in polygons, repeated points
    /// only in lines and polygons. Other types (collections, curves) keep every kind.
    /// </summary>
    public override IReadOnlyList<string> KindsFor(GeometryType layerGeometry)
    {
        IEnumerable<GeometryIssueKind>? kinds = layerGeometry switch
        {
            GeometryType.Point or GeometryType.MultiPoint => PointKinds,
            GeometryType.LineString or GeometryType.MultiLineString => PointKinds.Append(GeometryIssueKind.RepeatedPoint),
            _ => null,
        };

        if (kinds is null)
            return Kinds;

        var names = kinds.Select(k => k.ToString()).ToHashSet(StringComparer.Ordinal);

        return Kinds.Where(names.Contains).ToList();
    }

    public override IEnumerable<TopologyFinding> Check(TopologyRuleContext context, CancellationToken cancellationToken)
    {
        var report = GeometryValidator.Validate(context.FeaturesA);

        foreach (var issue in report.Issues)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var geometry = issue.Feature.TheGeometry;

            yield return context.Finding(
                issue.Kind.ToString(),
                new[] { context.FeatureA(issue.Feature) },
                geometry is null || geometry.IsNullOrEmpty() ? null : geometry,
                discriminator: Discriminator(issue.PartIndex, issue.RingIndex));
        }

        if (context.RuleSet.FindLayer(context.Rule.LayerA)?.GeometryType is not (GeometryType.Polygon or GeometryType.MultiPolygon))
            yield break;

        var polygons = GeometryPreparer.Polygons(context, context.Rule.LayerA);

        foreach (var ofFeature in SelfIntersections.Find(polygons.Lines, touchesCount: false).GroupBy(i => i.LineIndex).OrderBy(g => g.Key))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var features = new[] { context.FeatureA(polygons.Features[ofFeature.Key]) };
            var srid = polygons.Lines[ofFeature.Key].Srid;
            var ordinal = 0;

            foreach (var found in ofFeature)
                yield return context.Finding(RingSelfIntersection, features, Geometry<Point>.Create(found.Location.X, found.Location.Y, srid), discriminator: $"crossing {ordinal++}");
        }
    }

    /// <summary>Tells apart two problems of one kind in different parts or rings of one feature.</summary>
    private static string? Discriminator(int? partIndex, int? ringIndex)
        => partIndex is null && ringIndex is null ? null : $"part {partIndex?.ToString() ?? "-"} ring {ringIndex?.ToString() ?? "-"}";
}
