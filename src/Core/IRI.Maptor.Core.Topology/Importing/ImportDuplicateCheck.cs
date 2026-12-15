using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Topology.Checking;
using IRI.Maptor.Core.Topology.Rules;
using IRI.Maptor.Core.Topology.RuleTypes;

namespace IRI.Maptor.Core.Topology.Importing;

/// <summary>
/// Finds import candidates whose shape is already there, in an earlier row of the file or in the layer, with the
/// library's own duplicate rules: points at the same place (<see cref="DistinctPointsRuleType"/>), lines with the same
/// vertices in either order (<see cref="DistinctLinesRuleType"/>) and polygons that cover each other
/// (<see cref="PolygonsNoOverlapRuleType"/>). A duplicate is a warning on the candidate
/// (<see cref="ImportCandidate.Checks"/>), never a stop.
/// </summary>
public sealed class ImportDuplicateCheck
{
    private const string LayerName = "import";

    private const string RuleId = "import.duplicate";

    // a candidate takes part in the check as a feature with the id (this − its row number), far below the ids of
    // the layer's features, saved or new
    private const int CandidateIdBase = -1_000_000_000;

    /// <summary>
    /// Adds a <see cref="ImportCheckKind.DuplicateInLayer"/> or <see cref="ImportCheckKind.DuplicateInFile"/> check to
    /// every candidate the layer or an earlier row already has. Earlier duplicate checks of the candidates are
    /// replaced, so the search can be run again (with more of the layer loaded, say).
    /// </summary>
    /// <param name="candidates">The rows of the file; blocked rows and rows without a shape are passed over.</param>
    /// <param name="category">The kind of shape the layer holds.</param>
    /// <param name="layerFeatures">The layer's features to compare with, in geodetic WGS84 (4326) as the candidates' checked shapes are; null for none.</param>
    /// <returns>The number of candidates found to be duplicates.</returns>
    public async Task<int> FindAsync(
        IReadOnlyList<ImportCandidate> candidates,
        GeometryCategory category,
        IEnumerable<Feature<Point>>? layerFeatures = null,
        CancellationToken cancellationToken = default)
    {
        if (candidates is null)
            throw new ArgumentNullException(nameof(candidates));

        foreach (var candidate in candidates)
            candidate.Checks.RemoveAll(c => c.Kind == ImportCheckKind.DuplicateInFile || c.Kind == ImportCheckKind.DuplicateInLayer);

        var rows = candidates.Where(c => !c.IsBlocked && c.Result.Shape is not null).ToDictionary(c => c.RowNumber);

        var rule = CreateRule(category);

        if (rows.Count == 0 || rule is null)
            return 0;

        var features = rows.Values
            .Select(c => new Feature<Point>(c.Result.Shape!) { Id = CandidateIdBase - c.RowNumber })
            .Concat(layerFeatures ?? Enumerable.Empty<Feature<Point>>())
            .ToList();

        var ruleSet = new TopologyRuleSet("import", 1, new[] { new TopologyLayer(LayerName, GeometryTypeOf(category)) }, new[] { rule });

        var result = await new ValidationRunner(StandardRuleTypes.CreateCatalog())
            .RunAsync(ruleSet, TopologyCheckScope.WholeData, new[] { new FeatureListSource(LayerName, SridHelper.GeodeticWGS84, features) }, null, cancellationToken)
            .ConfigureAwait(false);

        var found = new HashSet<int>();

        foreach (var issue in result.Issues)
        {
            var ids = issue.Finding.Features.Select(f => f.FeatureId).ToList();

            var rowNumbers = ids.Where(IsCandidate).Select(id => (int)(CandidateIdBase - id)).OrderBy(n => n).ToList();

            if (rowNumbers.Count == 0)
                continue;       // the layer's own duplicates are not this import's business

            var layerIds = ids.Where(id => !IsCandidate(id)).OrderBy(id => id).ToList();

            foreach (var rowNumber in rowNumbers)
            {
                var candidate = rows[rowNumber];

                if (layerIds.Count > 0 && candidate.Checks.All(c => c.Kind != ImportCheckKind.DuplicateInLayer))
                    candidate.Checks.Add(new ImportCheck(ImportCheckKind.DuplicateInLayer, layerFeatureId: (int)layerIds[0]));

                // the first row of a shape is the one that stays; the later ones are its duplicates
                if (rowNumber != rowNumbers[0] && candidate.Checks.All(c => c.Kind != ImportCheckKind.DuplicateInFile))
                    candidate.Checks.Add(new ImportCheck(ImportCheckKind.DuplicateInFile, otherRowNumber: rowNumbers[0]));

                if (layerIds.Count > 0 || rowNumber != rowNumbers[0])
                    found.Add(rowNumber);
            }
        }

        return found.Count;
    }

    private static bool IsCandidate(long featureId) => featureId < CandidateIdBase;

    private static TopologyRule? CreateRule(GeometryCategory category) => category switch
    {
        GeometryCategory.Point => new TopologyRule(RuleId, DistinctPointsRuleType.TypeId, LayerName),

        GeometryCategory.Polyline => new TopologyRule(RuleId, DistinctLinesRuleType.TypeId, LayerName),

        // of the overlaps, only two polygons that cover each other are a duplicate
        GeometryCategory.Polygon => new TopologyRule(RuleId, PolygonsNoOverlapRuleType.TypeId, LayerName,
            hiddenKinds: new[] { PolygonsNoOverlapRuleType.Inside, PolygonsNoOverlapRuleType.Overlap, PolygonsNoOverlapRuleType.ThinOverlap }),

        _ => null,
    };

    private static GeometryType GeometryTypeOf(GeometryCategory category) => category switch
    {
        GeometryCategory.Point => GeometryType.Point,
        GeometryCategory.Polyline => GeometryType.LineString,
        _ => GeometryType.Polygon,
    };
}
