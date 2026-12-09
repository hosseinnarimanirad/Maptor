using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Topology.Findings;
using IRI.Maptor.Core.Topology.Rules;

namespace IRI.Maptor.Core.Topology.RuleTypes;

/// <summary>
/// R24, "line must not intersect itself", within each line of layer A (<see cref="SelfIntersections"/>):
/// <list type="bullet">
/// <item><c>crosses</c>: two segments of the line that do not follow each other meet (a loop, a figure of eight, an
/// end resting on the line's own body).</item>
/// <item><c>overlaps</c>: the line runs back over its own path.</item>
/// </list>
/// A closed line (its end on its start) is not reported, and neither are the parts of a multi-part line meeting at
/// their ends. One finding per place, located there.
/// </summary>
public sealed class LineNoSelfIntersectRuleType : TopologyRuleTypeBase
{
    public const string TypeId = "lineNoSelfIntersect";

    public const string Crosses = "crosses";
    public const string Overlaps = "overlaps";

    public LineNoSelfIntersectRuleType()
        : base(TypeId, false, (Crosses, IssueSeverity.Error), (Overlaps, IssueSeverity.Error))
    {
    }

    public override IEnumerable<TopologyFinding> Check(TopologyRuleContext context, CancellationToken cancellationToken)
    {
        var layer = GeometryPreparer.Lines(context, context.Rule.LayerA);

        foreach (var ofLine in SelfIntersections.Find(layer.Lines, touchesCount: true).GroupBy(i => i.LineIndex).OrderBy(g => g.Key))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var features = new[] { context.FeatureA(layer.Features[ofLine.Key]) };
            var srid = layer.Lines[ofLine.Key].Srid;

            var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var found in ofLine)
            {
                var kind = KindOf(found.Kind);

                ordinals.TryGetValue(kind, out var ordinal);
                ordinals[kind] = ordinal + 1;

                yield return context.Finding(kind, features, Geometry<Point>.Create(found.Location.X, found.Location.Y, srid), discriminator: $"{kind} {ordinal}");
            }
        }
    }

    internal static string KindOf(SelfIntersectionKind kind) => kind == SelfIntersectionKind.Overlap ? Overlaps : Crosses;
}
