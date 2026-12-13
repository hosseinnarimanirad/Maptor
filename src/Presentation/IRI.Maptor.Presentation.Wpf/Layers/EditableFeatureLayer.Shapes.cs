using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Analysis;

using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>What the user draws a line in an edit for (the map draws it: MapViewer, "a line drawn in an edit").</summary>
public enum EditSketchKind
{
    /// <summary>Across a polygon: its pieces stay parts of one feature.</summary>
    Cut,

    /// <summary>Across a polygon: its pieces become features.</summary>
    CutIntoFeatures,

    /// <summary>From the outline back to it (or, on a line, away from it): a new stretch.</summary>
    Reshape,

    /// <summary>A ring inside a polygon.</summary>
    AddHole,

    /// <summary>A ring outside the polygons, or a line beside the lines: a new part.</summary>
    AddPart,

    /// <summary>No line is drawn: a line's copy at a distance beside it, a new part of the feature (EditableFeatureLayer.Offset.cs).</summary>
    OffsetCopy,

    /// <summary>No line is drawn: a line's copy at a distance beside it, a new feature.</summary>
    OffsetCopyIntoFeatures,

    /// <summary>No line is drawn: the line itself moved sideways by a distance, or the polygon grown or shrunk.</summary>
    OffsetMove,

    /// <summary>No line is drawn: the shape or a part picked up at a place and put down at another (EditableFeatureLayer.Transform.cs).</summary>
    Move,

    /// <summary>No line is drawn: as <see cref="Move"/>, the original staying; the copy is a new part of the feature.</summary>
    Copy,

    /// <summary>No line is drawn: as <see cref="Move"/>, the original staying; the copy is a new feature.</summary>
    CopyIntoFeatures,

    /// <summary>No line is drawn: the shape or a part turned round its middle, the place it was taken at following the pointer.</summary>
    Rotate,

    /// <summary>No line is drawn: the shape or a part turned round the place it was started at.</summary>
    RotateAround,
}

// Changes made with a line the user draws in the edit: a polygon cut with a line, a new stretch of a line or of a
// ring (reshape), a hole or a part added, and a hole taken away. (A hole filled with a polygon of its own is not
// offered: the edit gives its polygons back by their rings, and an island of the exact shape of its hole reads back
// as a second hole.) The map lets the user draw
// the line (RequestEditSketch) and gives it back here; Core.Spatial works the new shape out (PolygonCut,
// LineReshape, PolygonReshape); here it goes into the edited geometry as one step of undo. A polygon cut into
// features shows its pieces as a line cut into features does (EditableFeatureLayer.Pieces.cs).
public partial class EditableFeatureLayer
{
    /// <summary>
    /// Asks the map to let the user draw a line for <paramref name="kind"/>, starting at the given place (Web Mercator)
    /// or, with none, at the first click. While it is not set, none of these is offered.
    /// </summary>
    public Action<EditSketchKind, Point?>? RequestEditSketch;

    // in map units: as for trim and extend, points this close are one point
    private const double ShapeTolerance = TrimExtendTolerance;

    private bool CanDrawInEdit => RequestEditSketch is not null && !Options.IsMeasureMode && CanInsertVertices;

    private bool IsLineEdit => _webMercatorGeometry?.Type is GeometryType.LineString or GeometryType.MultiLineString;

    /// <summary>True when a polygon of the edit can be cut with a line: an edit that may split.</summary>
    public bool CanCutPolygons => CanDrawInEdit && CanSplit && HasArea;

    /// <summary>True when a line or a ring of the edit can be given a new stretch.</summary>
    public bool CanReshape => CanDrawInEdit && (HasArea || IsLineEdit);

    /// <summary>True when a hole can be drawn into a polygon of the edit.</summary>
    public bool CanAddHole => CanDrawInEdit && HasArea;

    /// <summary>True when a part can be drawn beside the edited polygons or lines.</summary>
    public bool CanAddPart => CanDrawInEdit && (HasArea || IsLineEdit);

    /// <summary>Starts drawing a line for <paramref name="kind"/>; the place is where it starts, if anywhere.</summary>
    public void BeginEditSketch(EditSketchKind kind, Point? start = null) => RequestEditSketch?.Invoke(kind, start);

    private RelayCommand? _addHoleCommand;

    public RelayCommand AddHoleCommand => _addHoleCommand ??= new RelayCommand(_ => BeginEditSketch(EditSketchKind.AddHole), _ => CanAddHole);

    private RelayCommand? _addPartCommand;

    public RelayCommand AddPartCommand => _addPartCommand ??= new RelayCommand(_ => BeginEditSketch(EditSketchKind.AddPart), _ => CanAddPart);

    // ---------------------------------------------------------------- where things are

    /// <summary>The polygon a part (ring) is in and its place among that polygon's rings; for a line, (part, 0).</summary>
    public (int Polygon, int Ring) RingOf(int part)
    {
        if (_webMercatorGeometry is { Type: GeometryType.MultiPolygon, Geometries: { } polygons })
        {
            var first = 0;

            for (int p = 0; p < polygons.Count; p++)
            {
                var count = polygons[p].Geometries?.Count ?? 0;

                if (part < first + count)
                    return (p, part - first);

                first += count;
            }
        }

        return _webMercatorGeometry?.Type == GeometryType.Polygon ? (0, part) : (part, 0);
    }

    /// <summary>True when the part is a hole of a polygon.</summary>
    public bool IsHole(int part) => HasArea && part >= 0 && part < _parts.Count && RingOf(part).Ring > 0;

    /// <summary>The nearest point on any line or ring of the edit within <paramref name="reach"/> (map units); null when none is.</summary>
    public Point? NearestOnOutline(Point mapPoint, double reach) => FindEdge(mapPoint, reach, -1)?.Point;

    // ---------------------------------------------------------------- cut

    /// <summary>The pieces the line would cut the polygons into, for the preview; null when it cuts nothing.</summary>
    public IReadOnlyList<Geometry>? CutPreview(IReadOnlyList<Point> line)
        => CanCutPolygons && line is { Count: >= 2 } ? PolygonCut.Cut(_webMercatorGeometry, line, ShapeTolerance) : null;

    /// <summary>
    /// Cuts the polygons the line crosses (one step of undo). The pieces stay parts of one feature, or, with
    /// <paramref name="intoFeatures"/>, the biggest piece of each cut polygon stays in its feature and the others
    /// become new features. False, with nothing changed, when the line cuts nothing.
    /// </summary>
    public bool TryCut(IReadOnlyList<Point> line, bool intoFeatures)
    {
        if (CutPreview(line) is not { } pieces)
            return false;

        SyncFeatures();

        var before = Polygons();

        var featureOf = before.Select((_, p) => FirstRing(p) < _partFeatures.Count ? _partFeatures[FirstRing(p)] : 0).ToList();

        // each piece goes where the polygon it came from was, the biggest first (PolygonCut gives them that way)
        var from = pieces.Select(piece => SourceOf(piece, before)).ToList();

        // a piece that came from no polygon (it should not happen): nothing is changed
        if (from.Any(p => p < 0))
            return false;

        var polygons = new List<Geometry>();
        var features = new List<int>();

        for (int p = 0; p < before.Count; p++)
        {
            var mine = Enumerable.Range(0, pieces.Count).Where(i => from[i] == p).Select(i => pieces[i]).ToList();

            for (int k = 0; k < mine.Count; k++)
            {
                var feature = featureOf[p];

                // into features: the biggest stays what the polygon was (an untouched polygon was with the one
                // that keeps the ID), the others are new
                if (intoFeatures && mine.Count > 1)
                {
                    if (k > 0)
                    {
                        feature = _nextFeature++;
                    }
                    else if (feature == 0)
                    {
                        if (_keeperFeature == 0)
                            _keeperFeature = _nextFeature++;

                        feature = _keeperFeature;
                    }
                }

                polygons.Add(mine[k]);

                features.AddRange(Enumerable.Repeat(feature, mine[k].Geometries!.Count));
            }
        }

        Replace(Geometry.Create(polygons, GeometryType.MultiPolygon, _webMercatorGeometry.Srid), features);

        return true;
    }

    // the polygon of the edit a piece lies in, by a point inside the piece
    private static int SourceOf(Geometry piece, IReadOnlyList<Geometry> polygons)
    {
        if (InsidePoint(piece) is not { } inside)
            return -1;

        for (int p = 0; p < polygons.Count; p++)
        {
            if (Contains(polygons[p], inside))
                return p;
        }

        return -1;
    }

    // a point inside a polygon: beside the middle of one of its outer edges, a little in (the inside is on the left)
    private static Point? InsidePoint(Geometry polygon)
    {
        var ring = polygon.Geometries![0].Points;

        for (int i = 0; i < ring.Count; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Count];

            var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

            if (length <= 0)
                continue;

            var step = Math.Min(length * 1e-3, 1e-3);

            var point = new Point((a.X + b.X) / 2 - (b.Y - a.Y) / length * step, (a.Y + b.Y) / 2 + (b.X - a.X) / length * step);

            if (Contains(polygon, point))
                return point;
        }

        return null;
    }

    // even–odd over every ring of a polygon
    private static bool Contains(Geometry polygon, Point point)
    {
        var inside = false;

        foreach (var ring in polygon.Geometries!)
        {
            if (IsInsideRing(ring.Points, point))
                inside = !inside;
        }

        return inside;
    }

    // ---------------------------------------------------------------- reshape

    /// <summary>The edit as it would be with the new stretch, for the preview; null when the way changes nothing.</summary>
    public Geometry? ReshapePreview(IReadOnlyList<Point> way)
    {
        if (!CanReshape || way is not { Count: >= 2 })
            return null;

        if (HasArea)
            return PolygonReshape.Reshape(_webMercatorGeometry, way, ShapeTolerance);

        return ReshapedLine(way) is { } reshaped ? reshaped.Geometry : null;
    }

    /// <summary>
    /// Gives the line or ring the way starts on a new stretch (one step of undo): see <see cref="LineReshape"/> and
    /// <see cref="PolygonReshape"/>. False, with nothing changed, when the way changes nothing.
    /// </summary>
    public bool TryReshape(IReadOnlyList<Point> way)
    {
        if (!CanReshape || way is not { Count: >= 2 })
            return false;

        SyncFeatures();

        if (HasArea)
        {
            if (PolygonReshape.Reshape(_webMercatorGeometry, way, ShapeTolerance) is not { } reshaped)
                return false;

            // the rings are the same ones: each keeps its feature
            Replace(reshaped, _partFeatures.ToList());

            return true;
        }

        if (ReshapedLine(way) is not { } line)
            return false;

        Replace(line.Geometry, _partFeatures.ToList());

        return true;
    }

    // the edited lines with the line the way starts (or ends) on reshaped
    private (Geometry Geometry, int Part)? ReshapedLine(IReadOnlyList<Point> way)
    {
        var lines = _webMercatorGeometry.Type == GeometryType.LineString
            ? new List<Geometry> { _webMercatorGeometry }
            : _webMercatorGeometry.Geometries!.ToList();

        // the line nearest to either end of the way
        var best = -1;
        var nearest = double.MaxValue;

        for (int i = 0; i < lines.Count; i++)
        {
            var points = lines[i].Points;

            if (points is not { Count: >= 2 })
                continue;

            var distance = Math.Min(DistanceTo(points, way[0]), DistanceTo(points, way[way.Count - 1]));

            if (distance < nearest)
            {
                nearest = distance;
                best = i;
            }
        }

        if (best < 0 || LineReshape.Reshape(lines[best].Points, way, ShapeTolerance) is not { } reshaped)
            return null;

        var srid = _webMercatorGeometry.Srid;

        var line = Geometry.Create(reshaped, GeometryType.LineString, srid);

        if (_webMercatorGeometry.Type == GeometryType.LineString)
            return (line, best);

        lines[best] = line;

        return (Geometry.Create(lines, GeometryType.MultiLineString, srid), best);
    }

    // ---------------------------------------------------------------- holes and parts

    /// <summary>
    /// Adds the ring as a hole of the polygon it lies in (one step of undo): every point inside the polygon, out of
    /// its holes, and no edge across its rings. False, with nothing changed, otherwise.
    /// </summary>
    public bool TryAddHole(IReadOnlyList<Point> ring)
    {
        if (!CanAddHole || ring is not { Count: >= 3 } || SignedAreaOf(ring) == 0)
            return false;

        SyncFeatures();

        var polygons = Polygons();

        var owner = Enumerable.Range(0, polygons.Count).FirstOrDefault(p => ring.All(point => Contains(polygons[p], point)), -1);

        if (owner < 0 || CrossesAny(ring, polygons[owner]))
            return false;

        // a hole runs clockwise
        var hole = Geometry.CreatePolygonRing(Oriented(ring, clockwise: true), _webMercatorGeometry.Srid);

        var rings = polygons[owner].Geometries!.ToList();

        rings.Add(hole);

        polygons[owner] = Geometry.Create(rings, GeometryType.Polygon, _webMercatorGeometry.Srid);

        var features = _partFeatures.ToList();

        features.Insert(FirstRing(owner) + rings.Count - 1, features[FirstRing(owner)]);

        Replace(Rebuilt(polygons), features);

        return true;
    }

    /// <summary>
    /// Adds the points as a new part (one step of undo): a ring outside every polygon, touching none, or a line
    /// beside the lines. It goes with the feature that keeps the ID. False, with nothing changed, otherwise.
    /// </summary>
    public bool TryAddPart(IReadOnlyList<Point> points)
    {
        if (!CanAddPart || points is null)
            return false;

        SyncFeatures();

        var srid = _webMercatorGeometry.Srid;

        var features = _partFeatures.ToList();

        if (IsLineEdit)
        {
            if (points.Count < 2)
                return false;

            var lines = _webMercatorGeometry.Type == GeometryType.LineString ? new List<Geometry> { _webMercatorGeometry } : _webMercatorGeometry.Geometries!.ToList();

            lines.Add(Geometry.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, srid));

            features.Add(0);

            Replace(Geometry.Create(lines, GeometryType.MultiLineString, srid), features);

            return true;
        }

        if (points.Count < 3 || SignedAreaOf(points) == 0)
            return false;

        var polygons = Polygons();

        if (polygons.Any(p => !IsClearOf(points, p)))
            return false;

        polygons.Add(Geometry.Create(new List<Geometry> { Geometry.CreatePolygonRing(Oriented(points, clockwise: false), srid) }, GeometryType.Polygon, srid));

        features.Add(0);

        Replace(Geometry.Create(polygons, GeometryType.MultiPolygon, srid), features);

        return true;
    }

    /// <summary>Takes the hole away: the polygon is filled there (one step of undo).</summary>
    public bool TryDeleteHole(int part)
    {
        if (!CanDrawInEdit || !IsHole(part))
            return false;

        SyncFeatures();

        var (polygon, ring) = RingOf(part);

        var polygons = Polygons();

        var rings = polygons[polygon].Geometries!.ToList();

        rings.RemoveAt(ring);

        polygons[polygon] = Geometry.Create(rings, GeometryType.Polygon, _webMercatorGeometry.Srid);

        var features = _partFeatures.ToList();

        features.RemoveAt(part);

        Replace(Rebuilt(polygons), features);

        return true;
    }

    /// <summary>
    /// Set by the map: hands over the line being drawn in the edit, if there is one. Null when no line is drawn,
    /// true when it made a change, false when it made none (the map says why). <see cref="FinishEditing"/> asks it
    /// first, so Finish in the sketch bar completes the line instead of ending the edit without it.
    /// </summary>
    public Func<bool?>? RequestFinishEditSketch;

    private bool _handlesIgnoreClicks;

    /// <summary>
    /// True while the map draws a line in this edit: the vertex handles let clicks through to the map, so a cut or a
    /// new stretch can end on a corner (a handle would otherwise take the click and select its vertex).
    /// </summary>
    public bool HandlesIgnoreClicks
    {
        get => _handlesIgnoreClicks;
        set
        {
            _handlesIgnoreClicks = value;

            foreach (var vertex in GetVertices().Items)
            {
                if (vertex.CreatedElement is { } element)
                    element.IsHitTestVisible = !value;
            }
        }
    }

    // ---------------------------------------------------------------- putting it in

    // the polygons of the edit, each a polygon geometry (copies of the list, not of the rings)
    private List<Geometry> Polygons()
        => _webMercatorGeometry.Type == GeometryType.Polygon
            ? new List<Geometry> { _webMercatorGeometry }
            : _webMercatorGeometry.Geometries!.ToList();

    // a polygon stays a polygon when it has one part
    private Geometry Rebuilt(List<Geometry> polygons)
        => _webMercatorGeometry.Type == GeometryType.Polygon && polygons.Count == 1
            ? polygons[0]
            : Geometry.Create(polygons, GeometryType.MultiPolygon, _webMercatorGeometry.Srid);

    // the index among the parts of the first ring of a polygon
    private int FirstRing(int polygon)
    {
        if (_webMercatorGeometry is not { Type: GeometryType.MultiPolygon, Geometries: { } polygons })
            return 0;

        return polygons.Take(polygon).Sum(p => p.Geometries?.Count ?? 0);
    }

    // the new geometry as one step of undo, with the feature of each of its parts
    private void Replace(Geometry geometry, List<int> features)
    {
        RecordUndoPoint();

        _webMercatorGeometry = geometry;

        _partFeatures.Clear();
        _partFeatures.AddRange(features);

        MakePathGeometry();

        ReconstructLocateables();

        RequestRefresh?.Invoke(this);
    }

    private static List<Point> Oriented(IReadOnlyList<Point> ring, bool clockwise)
    {
        var points = ring.Select(p => new Point(p.X, p.Y)).ToList();

        // positive is counterclockwise
        if ((SignedAreaOf(points) < 0) != clockwise)
            points.Reverse();

        return points;
    }

    private static double SignedAreaOf(IReadOnlyList<Point> ring)
    {
        var sum = 0.0;

        for (int i = 0; i < ring.Count; i++)
            sum += ring[i].X * ring[(i + 1) % ring.Count].Y - ring[(i + 1) % ring.Count].X * ring[i].Y;

        return sum / 2;
    }

    // true when an edge of the ring crosses or touches an edge of any ring of the polygon
    // true when the ring is outside the polygon, not round it, and crosses none of its rings: the two can be parts of
    // one shape without one becoming a hole of the other
    private static bool IsClearOf(IReadOnlyList<Point> ring, Geometry polygon)
        => !ring.Any(point => Contains(polygon, point)) && !CrossesAny(ring, polygon) && !polygon.Geometries![0].Points.Any(v => IsInsideRing(ring, v));

    private static bool CrossesAny(IReadOnlyList<Point> ring, Geometry polygon)
    {
        foreach (var other in polygon.Geometries!)
        {
            var points = other.Points;

            for (int i = 0; i < ring.Count; i++)
            {
                for (int j = 0; j < points.Count; j++)
                {
                    if (SegmentCrossings.Intersect(ring[i], ring[(i + 1) % ring.Count], points[j], points[(j + 1) % points.Count], out _, out _))
                        return true;
                }
            }
        }

        return false;
    }
}
