using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Layers;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// Turns the map point under the pointer into the point to use while drawing: snapped when snapping is on, Ctrl is not
/// held, and a vertex or edge of a checked layer, or of the geometry being drawn itself, is within the snap distance
/// (map settings, in pixels). It keeps the
/// layer list and the cache in step with the map; it does not load features (<see cref="MapSnapCache"/>) or draw
/// (<see cref="SnapMarker"/>).
/// </summary>
public sealed class MapSnapper
{
    /// <summary>The snap distance when no setting is given.</summary>
    public const double DefaultTolerancePixels = 10;

    private readonly SnapLayerChoice _choice;
    private readonly MapSnapCache _cache = new();
    private readonly Func<BoundingBox> _currentExtent;
    private readonly Func<double, double> _screenToMapDistance;
    private readonly Func<IEnumerable<VectorLayer>> _snappableLayers;
    private readonly Func<double> _tolerancePixels;
    private readonly Func<SnapOptions> _options;
    private readonly Func<IEnumerable<DrawingItemLayer>> _drawings;
    private readonly Func<double>? _mapScale;

    // one-entry memo: a mouse move asks for the same point twice (current point, then hover); a change of distance or
    // kinds is part of the key, so a new setting applies at once
    private Point? _lastRaw;
    private (double Tolerance, bool Ends, bool Vertices, bool Intersections, bool Midpoints, bool Perpendiculars, bool Edges,
             double FromX, double FromY, long Own) _lastSettings;
    private SnapResult<Point>? _lastResult;

    // the geometry being drawn or made longer, as its own snap targets: indexed again when its points change
    private SnapIndex<Point>? _ownIndex;
    private long _ownKey;

    /// <param name="choice">The user's choice (on/off, layers).</param>
    /// <param name="currentExtent">The map extent in Web Mercator.</param>
    /// <param name="screenToMapDistance">Pixels to Web Mercator units at the current scale.</param>
    /// <param name="snappableLayers">The vector layers that could be snapped to now (visible, in scale range).</param>
    /// <param name="tolerancePixels">The snap distance in pixels, read at each snap; <see cref="DefaultTolerancePixels"/> when null.</param>
    /// <param name="options">The kinds to snap to, read at each snap; all when null.</param>
    /// <param name="drawings">
    /// The drawings that could be snapped to now (visible, not text labels); none when null. They are used while the
    /// choice's "Drawings" entry is checked.
    /// </param>
    /// <param name="mapScale">The map's scale, read at each rebuild; a map grid is snapped to only when it is given.</param>
    public MapSnapper(
        SnapLayerChoice choice,
        Func<BoundingBox> currentExtent,
        Func<double, double> screenToMapDistance,
        Func<IEnumerable<VectorLayer>> snappableLayers,
        Func<double>? tolerancePixels = null,
        Func<SnapOptions>? options = null,
        Func<IEnumerable<DrawingItemLayer>>? drawings = null,
        Func<double>? mapScale = null)
    {
        _mapScale = mapScale;
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        _currentExtent = currentExtent;
        _screenToMapDistance = screenToMapDistance;
        _snappableLayers = snappableLayers;
        _tolerancePixels = tolerancePixels ?? (() => DefaultTolerancePixels);
        _options = options ?? (() => SnapOptions.Default);
        _drawings = drawings ?? (() => Array.Empty<DrawingItemLayer>());

        _choice.Changed += () =>
        {
            _cache.Invalidate();
            Forget();
        };

        _cache.Built += () =>
        {
            _choice.IsOverLimit = _cache.IsOverLimit;
            Forget();
        };
    }

    // the geometry being edited (its stored copy in the layer is left out) and the positions in the current index
    // that hold that copy, worked out once per index
    private Geometry<Point>? _edited;
    private SnapIndex<Point>? _excludedFor;
    private HashSet<int>? _excluded;

    /// <summary>
    /// A new drawing or edit starts: the layer list is refreshed and the cache rebuilt, so features saved since the
    /// last session are included.
    /// </summary>
    /// <param name="edited">
    /// When editing, the geometry as it was handed to the edit: its stored copy in the layer is not snapped to, or
    /// the old position of a dragged vertex would pull it back. A copy is recognised by having the same points.
    /// </param>
    public void BeginSession(Geometry<Point>? edited = null)
    {
        _edited = edited;
        _excludedFor = null;
        _excluded = null;
        _edgesInView = null;

        _choice.Update(_snappableLayers());
        _cache.Invalidate();
        Forget();
    }

    /// <summary>
    /// The geometry being drawn or made longer, as the lines and points its own next point may snap to
    /// (<see cref="OwnSnapTargets"/>), read at each snap; null or an empty list when there is none. They are snapped
    /// to beside the layers, whatever layers are checked, and a snap to them carries <see cref="OwnGeometryIndex"/>.
    /// </summary>
    public Func<IReadOnlyList<Geometry<Point>>?>? OwnGeometries { get; set; }

    /// <summary>The <see cref="SnapResult{T}.GeometryIndex"/> of a snap to the geometry being drawn itself: it is in no layer.</summary>
    public const int OwnGeometryIndex = -1;

    /// <summary>True while nothing is snapped: snapping is off, or Ctrl is held. Guides are suspended with it.</summary>
    public bool IsSuspended => !_choice.IsEnabled || (Keyboard.Modifiers & ModifierKeys.Control) != 0;

    /// <summary>
    /// What <paramref name="guides"/> offer for <paramref name="mapPoint"/> within the snap distance: the same
    /// distance, candidates and left-out geometries as <see cref="Snap"/>, so a guide's crossing with an edge is a
    /// crossing with an edge that could be snapped to. Null while suspended or when no guide is in range.
    /// </summary>
    public GuideResult<Point>? Guide(IReadOnlyList<GuideLine<Point>> guides, Point mapPoint)
    {
        if (IsSuspended || guides.Count == 0)
            return null;

        var index = CurrentIndex();

        return GuideEngine.Find(guides, mapPoint, _screenToMapDistance(_tolerancePixels()), index, index is null ? null : Accept(index));
    }

    /// <summary>
    /// The edge of a snappable geometry under <paramref name="mapPoint"/> (within the snap distance), with its
    /// layer; null when there is none or while suspended. For picking an edge to draw guides from.
    /// </summary>
    public ReferenceEdge? EdgeAt(Point mapPoint)
    {
        if (IsSuspended)
            return null;

        var index = CurrentIndex();

        if (index?.NearestEdgeSegment(mapPoint, _screenToMapDistance(_tolerancePixels()), Accept(index)) is not { } edge)
            return null;

        return new ReferenceEdge(edge.Start, edge.End, SourceOf(edge.GeometryIndex));
    }

    /// <summary>
    /// Starts building the index for the map as it is now, when it is not built yet. Snapping does this by itself on
    /// every snap; this is for what needs the edges without snapping first (<see cref="EdgesInView"/>).
    /// </summary>
    public void Prepare() => CurrentIndex();

    /// <summary>
    /// The map's extent and the edges in it of the checked layers and drawings, without the stored copy of the
    /// geometry being edited: what a line can be trimmed or extended to. Whether snapping is switched on does not
    /// matter. Null while the edges of this extent are not all known (still loading, or over the vertex limit).
    /// The same list comes back while the index and the extent stay the same, so a caller can keep what it built
    /// from it (trace) by the list itself.
    /// </summary>
    public (BoundingBox View, IReadOnlyList<(Point A, Point B)> Edges)? EdgesInView()
    {
        var index = CurrentIndex();

        var view = _currentExtent();

        if (index is null || !_cache.IsReadyFor(view))
            return null;

        if (_edgesInView is { } kept && ReferenceEquals(kept.Index, index) && kept.View.Equals(view))
            return (kept.View, kept.Edges);

        var edges = index.EdgesIn(view.XMin, view.YMin, view.XMax, view.YMax, Accept(index)).Select(e => (e.A, e.B)).ToList();

        _edgesInView = (index, view, edges);

        return (view, edges);
    }

    // the last answer of EdgesInView, for the index and extent it was for
    private (SnapIndex<Point> Index, BoundingBox View, IReadOnlyList<(Point A, Point B)> Edges)? _edgesInView;

    /// <summary>The snap for <paramref name="mapPoint"/>, or null to use the point as it is.</summary>
    /// <param name="perpendicularFrom">
    /// The point the segment being drawn starts from, or null: with it the foot of its perpendicular on an edge is a
    /// snap too (<see cref="SnapKind.Perpendicular"/>).
    /// </param>
    public SnapResult<Point>? Snap(Point mapPoint, Point? perpendicularFrom = null)
    {
        if (IsSuspended)
            return null;

        var own = OwnIndex();

        var options = _options();
        var settings = (_tolerancePixels(), options.SnapToEnds, options.SnapToVertices, options.SnapToIntersections, options.SnapToMidpoints,
                        options.SnapToPerpendiculars, options.SnapToEdges,
                        perpendicularFrom?.X ?? double.NaN, perpendicularFrom?.Y ?? double.NaN, own is null ? 0 : _ownKey);

        // Equals, not ==: no perpendicular point is NaN, and NaN == NaN is false
        if (_lastRaw is { } last && last.X == mapPoint.X && last.Y == mapPoint.Y && settings.Equals(_lastSettings))
            return _lastResult;

        var index = CurrentIndex();

        var tolerance = _screenToMapDistance(settings.Item1);

        var result = index is null ? null : SnapEngine.Snap(index, mapPoint, tolerance, options, Accept(index), perpendicularFrom);

        if (own is not null && SnapEngine.Snap(own, mapPoint, tolerance, options, null, perpendicularFrom) is { } onOwn && IsBetter(onOwn, result))
            result = new SnapResult<Point>(onOwn.Location, onOwn.Kind, onOwn.Distance, OwnGeometryIndex);

        _lastRaw = mapPoint;
        _lastSettings = settings;
        _lastResult = result;

        return result;
    }

    /// <summary>
    /// The layer the snapped geometry belongs to (for a drawing, its <see cref="DrawingItemLayer"/>), or null when
    /// <paramref name="snap"/> is not from the current index.
    /// </summary>
    public VectorLayer? SourceOf(SnapResult<Point> snap) => snap is null ? null : SourceOf(snap.GeometryIndex);

    /// <summary>The layer of the geometry at <paramref name="geometryIndex"/> in the current index (a guide's crossing carries one), or null.</summary>
    public VectorLayer? SourceOf(int geometryIndex)
    {
        var sources = _cache.Sources;

        return geometryIndex >= 0 && geometryIndex < sources.Count ? sources[geometryIndex] : null;
    }

    // the engine's order of kinds, then the nearer one: as if both were in one index
    private static bool IsBetter(SnapResult<Point> candidate, SnapResult<Point>? other)
    {
        if (other is null)
            return true;

        var rank = Rank(candidate.Kind) - Rank(other.Kind);

        return rank < 0 || (rank == 0 && candidate.Distance < other.Distance);
    }

    private static int Rank(SnapKind kind) => kind switch
    {
        SnapKind.End => 0,
        SnapKind.Vertex => 1,
        SnapKind.Intersection => 2,
        SnapKind.Midpoint => 3,
        SnapKind.Perpendicular => 4,
        _ => 5,
    };

    /// <summary>The index of <see cref="OwnGeometries"/> as they are now, or null when there are none.</summary>
    private SnapIndex<Point>? OwnIndex()
    {
        var geometries = OwnGeometries?.Invoke();

        if (geometries is null || geometries.Count == 0)
        {
            _ownIndex = null;

            return null;
        }

        // every coordinate goes into the key: a point added, removed or moved gives a new index
        var key = new HashCode();

        key.Add(geometries.Count);

        foreach (var geometry in geometries)
        {
            var points = geometry.Points;

            key.Add(points?.Count ?? 0);

            if (points is null)
                continue;

            foreach (var point in points)
            {
                key.Add(point.X);
                key.Add(point.Y);
            }
        }

        var hash = key.ToHashCode();

        if (_ownIndex is null || hash != _ownKey)
        {
            _ownIndex = new SnapIndex<Point>(geometries);
            _ownKey = hash;
        }

        return _ownIndex;
    }

    /// <summary>The index for the map as it is now, or null while it is being built (a rebuild is started when needed).</summary>
    private SnapIndex<Point>? CurrentIndex()
    {
        // visibility and scale range change with zoom; Update does nothing when the list is unchanged
        _choice.Update(_snappableLayers());

        _cache.EnsureFor(_currentExtent(), _choice.CheckedLayers, _choice.IsDrawingsChecked ? _drawings().ToList() : null, _mapScale?.Invoke());

        return _cache.Index;
    }

    private Func<int, bool>? Accept(SnapIndex<Point> index)
    {
        if (_edited is null)
            return null;

        if (!ReferenceEquals(_excludedFor, index))
        {
            _excludedFor = index;
            _excluded = CopiesOf(_edited, _cache.Geometries);
        }

        var excluded = _excluded!;

        return excluded.Count == 0 ? null : g => !excluded.Contains(g);
    }

    /// <summary>The positions in <paramref name="geometries"/> that hold the same points as <paramref name="edited"/>.</summary>
    private static HashSet<int> CopiesOf(Geometry<Point> edited, IReadOnlyList<Geometry<Point>?> geometries)
    {
        var result = new HashSet<int>();

        var points = edited.GetAllPoints();

        if (points is null || points.Count == 0)
            return result;

        var box = edited.GetBoundingBox();

        for (int g = 0; g < geometries.Count; g++)
        {
            var candidate = geometries[g];

            if (candidate is null)
                continue;

            if (ReferenceEquals(candidate, edited))
            {
                result.Add(g);
                continue;
            }

            if (candidate.Type != edited.Type || !candidate.GetBoundingBox().Equals(box))
                continue;

            var others = candidate.GetAllPoints();

            if (others is null || others.Count != points.Count)
                continue;

            var same = true;

            for (int i = 0; i < points.Count && same; i++)
                same = points[i].X == others[i].X && points[i].Y == others[i].Y;

            if (same)
                result.Add(g);
        }

        return result;
    }

    private void Forget()
    {
        _lastRaw = null;
        _lastResult = null;
    }
}
