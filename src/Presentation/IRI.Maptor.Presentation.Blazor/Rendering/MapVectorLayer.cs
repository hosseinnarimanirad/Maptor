using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// A vector layer as the canvas needs it: geometry already in Web Mercator, plus the symbology
/// and the on/off state to draw it with.
///
/// Host-agnostic by design — it carries no service URL, no credentials and no schema. A host
/// fetches features however it must and hands the result over here, which is what lets the same
/// renderer serve any Maptor web client. Colours stay in the stack's stored <c>#AARRGGBB</c> form
/// and are converted at draw time (see <see cref="Toc.HexColor"/>).
///
/// Mutable: a TOC toggle flips <see cref="IsVisible"/> or <see cref="Opacity"/> in place and the
/// map redraws, without the features being fetched or re-projected again.
/// </summary>
public sealed class MapVectorLayer
{
    /// <summary>Matches the TOC node id, so a TOC edit can find its layer.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    private FeatureSet<Point>? _features;
    private IReadOnlyList<Feature<Point>> _featureList = [];
    private BoundingBox[]? _featureExtents;

    /// <summary>
    /// Features in Web Mercator, or null while they are still loading. Null and empty are
    /// deliberately different: null means "not fetched yet", empty means "fetched, nothing there".
    /// </summary>
    public FeatureSet<Point>? Features
    {
        get => _features;
        set
        {
            _features = value;
            _featureList = value?.Features ?? [];
            _featureExtents = null;
            _ruleFeatures = null;
            _labelAnchors = null;
            _hasLabelOrder = false;
        }
    }

    /// <summary>
    /// The features as one fixed list, taken once when <see cref="Features"/> is set.
    /// <c>FeatureSet.Features</c> builds a new filtered list on every read, which the draw and click
    /// paths would otherwise pay for on every repaint and every click, per layer.
    /// </summary>
    public IReadOnlyList<Feature<Point>> FeatureList => _featureList;

    /// <summary>
    /// Per-feature Web Mercator extents, positionally aligned with <see cref="FeatureList"/>; an
    /// empty or undecodable geometry gets <see cref="BoundingBox.NaN"/>.
    ///
    /// <para>Computed once per fetch and cached. <c>Geometry.GetBoundingBox()</c> runs
    /// <c>GetAllPoints()</c>, which allocates a flattened list of every vertex in the feature — so
    /// calling it per feature is an O(all vertices) allocation storm. Both the draw path (cull
    /// before projecting) and the click path (reject before hit-testing) need exactly this, on
    /// geometry that never changes after loading.</para>
    /// </summary>
    public BoundingBox[] FeatureExtents => _featureExtents ??= BuildFeatureExtents();

    private BoundingBox[] BuildFeatureExtents()
    {
        var features = _featureList;

        if (features.Count == 0)
            return [];

        var extents = new BoundingBox[features.Count];

        for (var i = 0; i < features.Count; i++)
        {
            var geometry = features[i].TheGeometry;

            extents[i] = geometry is null || geometry.IsNullOrEmpty()
                ? BoundingBox.NaN
                : geometry.GetBoundingBox();
        }

        return extents;
    }

    public bool IsVisible { get; set; }

    /// <summary>0..1, applied as canvas globalAlpha on top of any alpha in the colours.</summary>
    public double Opacity { get; set; } = 1;

    public int? MinZoomLevel { get; init; }

    public int? MaxZoomLevel { get; init; }

    public string? FillColor { get; init; }

    public string? StrokeColor { get; init; }

    public double StrokeThickness { get; init; } = 1;

    /// <summary>
    /// Drawing rules (from an SLD, see <see cref="SldStyleReader"/>). Null draws every feature with
    /// <see cref="FillColor"/>, <see cref="StrokeColor"/> and <see cref="StrokeThickness"/>.
    /// </summary>
    public IReadOnlyList<MapStyleRule>? Rules { get; init; }

    /// <summary>How labels are written, or null for a layer without labels.</summary>
    public MapLabelStyle? Labels { get; init; }

    /// <summary>The user's switch for this layer's labels.</summary>
    public bool IsLabelVisible { get; set; } = true;

    private int[][]? _ruleFeatures;
    private Point?[]? _labelAnchors;

    /// <summary>
    /// For each rule of <see cref="Rules"/>, the positions in <see cref="FeatureList"/> of the
    /// features it draws. Worked out once per fetch: a filter reads attributes, which do not change
    /// while the map is panned, so evaluating it per repaint would be wasted work.
    /// </summary>
    public int[][] RuleFeatures => _ruleFeatures ??= BuildRuleFeatures();

    private int[][] BuildRuleFeatures()
    {
        var rules = Rules;

        if (rules is null || rules.Count == 0)
            return [];

        var features = _featureList;

        var matches = new List<int>[rules.Count];

        for (var r = 0; r < rules.Count; r++)
            matches[r] = [];

        for (var i = 0; i < features.Count; i++)
        {
            var matchedAny = false;

            for (var r = 0; r < rules.Count; r++)
            {
                if (rules[r].IsElse)
                    continue;

                if (Passes(rules[r], features[i]))
                {
                    matches[r].Add(i);
                    matchedAny = true;
                }
            }

            if (matchedAny)
                continue;

            for (var r = 0; r < rules.Count; r++)
            {
                if (rules[r].IsElse)
                    matches[r].Add(i);
            }
        }

        return matches.Select(list => list.ToArray()).ToArray();
    }

    private static bool Passes(MapStyleRule rule, Feature<Point> feature)
    {
        if (rule.Filter is null)
            return true;

        try
        {
            return rule.Filter(feature);
        }
        catch (Exception)
        {
            // A value the filter cannot compare (text where a number is expected) is "no match".
            return false;
        }
    }

    /// <summary>
    /// Where each feature's label is centred, in Web Mercator, positionally aligned with
    /// <see cref="FeatureList"/>; null for a feature with no usable geometry. Worked out once per
    /// fetch, on first use.
    /// </summary>
    public Point?[] LabelAnchors => _labelAnchors ??= BuildLabelAnchors();

    private Point?[] BuildLabelAnchors()
    {
        var features = _featureList;
        var anchors = new Point?[features.Count];

        for (var i = 0; i < features.Count; i++)
        {
            var geometry = features[i].TheGeometry;

            if (geometry is null || geometry.IsNullOrEmpty())
                continue;

            try
            {
                var anchor = geometry.GetCentroidPlusPoint();

                if (anchor is not null && !double.IsNaN(anchor.X) && !double.IsNaN(anchor.Y))
                    anchors[i] = anchor;
            }
            catch (Exception)
            {
                // A damaged geometry loses its label, not the layer's.
            }
        }

        return anchors;
    }

    private bool _hasLabelOrder;
    private string? _labelOrderAttribute;
    private int[]? _labelOrder;

    /// <summary>
    /// The order the features are labelled in (positions in <see cref="FeatureList"/>): higher
    /// values of <paramref name="priorityAttribute"/> first, else larger features first; null for
    /// the data's own order. Worked out once per fetch and attribute.
    /// </summary>
    public int[]? GetLabelOrder(string? priorityAttribute)
    {
        if (!_hasLabelOrder || _labelOrderAttribute != priorityAttribute)
        {
            _labelOrder = IRI.Maptor.Core.Spatial.Labeling.LabelOrder.Create(_featureList, priorityAttribute);
            _labelOrderAttribute = priorityAttribute;
            _hasLabelOrder = true;
        }

        return _labelOrder;
    }

    /// <summary>The radius of the largest point symbol the layer draws: a label beside a point clears it.</summary>
    public double LargestPointRadius
    {
        get
        {
            var largest = 0.0;

            foreach (var rule in Rules ?? [])
                largest = Math.Max(largest, rule.PointRadius);

            return largest > 0 ? largest : 4;
        }
    }

    /// <summary>Drawing order — lower draws first, so higher numbers land on top.</summary>
    public int DrawOrder { get; init; }

    public bool IsWithinZoomRange(int zoomLevel) =>
        (MinZoomLevel is null || zoomLevel >= MinZoomLevel)
        && (MaxZoomLevel is null || zoomLevel <= MaxZoomLevel);

    /// <summary>Everything that must be true before this layer contributes a single pixel.</summary>
    public bool IsDrawnAt(int zoomLevel) =>
        IsVisible && Opacity > 0 && Features is not null && IsWithinZoomRange(zoomLevel);
}
