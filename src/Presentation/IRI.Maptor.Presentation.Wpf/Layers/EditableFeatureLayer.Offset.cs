using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Analysis;

using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.Layers;

// Offset (step 8 of the edit tools): a part of the edited shape moved sideways by a distance, with sharp corners. A
// line gets the line parallel to it; a polygon grows or shrinks (ShapeOffset in Core.Spatial). The result is a copy
// (a new part of the feature, or a new feature, as a split gives) or the part itself moved. The map lets the user
// set the side and the distance with the pointer or by typing (MapViewer.Offset.cs, through RequestEditSketch with
// one of the offset kinds); here the offset is worked out, previewed and put into the geometry as one step of undo.
// A polygon is only moved (grown or shrunk), never copied: its copy would lie over or inside it, and in an edit a
// ring inside another ring is a hole of it (GetLastGeometry puts the rings together by what holds what), so the
// two could not be told apart as features.
public partial class EditableFeatureLayer
{
    /// <summary>True when a part of the edit can be offset: an edit of a line or a polygon on a map that draws in edits.</summary>
    public bool CanOffset => CanDrawInEdit && (HasArea || IsLineEdit);

    /// <summary>True when the offset copy can stay a part of the feature: lines only.</summary>
    public bool CanOffsetCopyIntoParts => CanOffset && IsLineEdit;

    /// <summary>True when the offset copy can be a feature of its own: a line in an edit that may split into features.</summary>
    public bool CanOffsetCopyIntoFeatures => CanOffset && IsLineEdit && CanSplit;

    /// <summary>True for the kinds that offset a part instead of drawing a line.</summary>
    public static bool IsOffset(EditSketchKind kind)
        => kind is EditSketchKind.OffsetCopy or EditSketchKind.OffsetCopyIntoFeatures or EditSketchKind.OffsetMove;

    // the kind of offset used last while the application runs, as the edit menu remembers the last split
    private static EditSketchKind _lastOffsetKind = EditSketchKind.OffsetCopy;

    private RelayCommand? _offsetCommand;

    /// <summary>"Offset" in the sketch bar: the kind used last when this edit offers it, else a copy beside a line and a polygon grown or shrunk.</summary>
    public RelayCommand OffsetCommand => _offsetCommand ??= new RelayCommand(_ => BeginEditSketch(DefaultOffsetKind), _ => CanOffset);

    private EditSketchKind DefaultOffsetKind
        => _lastOffsetKind switch
        {
            EditSketchKind.OffsetCopy when CanOffsetCopyIntoParts => EditSketchKind.OffsetCopy,
            EditSketchKind.OffsetCopyIntoFeatures when CanOffsetCopyIntoFeatures => EditSketchKind.OffsetCopyIntoFeatures,
            EditSketchKind.OffsetMove => EditSketchKind.OffsetMove,
            _ => CanOffsetCopyIntoParts ? EditSketchKind.OffsetCopy : EditSketchKind.OffsetMove,
        };

    /// <summary>How many things can be offset on their own: the parts of a line, the polygons of a polygon.</summary>
    public int OffsetUnitCount => HasArea ? Polygons().Count : _parts.Count;

    /// <summary>The part nearest to <paramref name="mapPoint"/> (Web Mercator), or -1 when there is none.</summary>
    public int OffsetPartAt(Point mapPoint) => FindEdge(mapPoint, double.MaxValue, -1)?.Part ?? -1;

    /// <summary>
    /// The offset that would put the part's copy under <paramref name="pointer"/>, in map units, with its side: for
    /// a line positive to the left of its direction; for a polygon positive outside it (it grows) and negative
    /// inside (it shrinks). Null when the part cannot be offset.
    /// </summary>
    public double? OffsetDistanceTo(int part, Point pointer)
    {
        if (!CanOffset || part < 0 || part >= _parts.Count || pointer.IsNaN())
            return null;

        if (HasArea)
        {
            var polygon = Polygons()[RingOf(part).Polygon];

            var distance = polygon.Geometries!.Min(ring => NearestOn(ring.Points, isRing: true, pointer).Distance);

            return Contains(polygon, pointer) ? -distance : distance;
        }

        if (_parts[part].Geometry.Points is not { Count: >= 2 } points)
            return null;

        var nearest = NearestOn(points, isRing: false, pointer);

        var start = points[nearest.Segment];
        var end = points[nearest.Segment + 1];

        var isLeft = (end.X - start.X) * (pointer.Y - start.Y) - (end.Y - start.Y) * (pointer.X - start.X) >= 0;

        return isLeft ? nearest.Distance : -nearest.Distance;
    }

    /// <summary>The place on the part nearest to <paramref name="pointer"/>, or null: where the distance is measured from.</summary>
    public Point? OffsetFootOf(int part, Point pointer)
    {
        if (part < 0 || part >= _parts.Count || pointer.IsNaN())
            return null;

        if (HasArea)
            return Polygons()[RingOf(part).Polygon].Geometries!.Select(ring => NearestOn(ring.Points, isRing: true, pointer)).OrderBy(n => n.Distance).First().Point;

        return _parts[part].Geometry.Points is { Count: >= 2 } points ? NearestOn(points, isRing: false, pointer).Point : null;
    }

    /// <summary>
    /// What the offset of the part by <paramref name="distance"/> (map units, signed as <see cref="OffsetDistanceTo"/>
    /// gives it) would be, as lines to draw (a ring with its first point once more at the end); null when nothing is
    /// left at that distance.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Point>>? OffsetPreview(int part, double distance)
    {
        if (!CanOffset || part < 0 || part >= _parts.Count)
            return null;

        if (HasArea)
        {
            return ShapeOffset.Polygon(Polygons()[RingOf(part).Polygon], distance) is { } offset
                ? offset.Geometries!.Select(ring => (IReadOnlyList<Point>)ring.Points.Concat(new[] { ring.Points[0] }).ToList()).ToList()
                : null;
        }

        var pieces = ShapeOffset.Line(_parts[part].Geometry.Points, distance);

        return pieces.Count == 0 ? null : pieces;
    }

    /// <summary>
    /// For a polygon: the polygon the part is in as it is, and as the offset by <paramref name="distance"/> would
    /// make it, so what it gains and loses can be shown. Null for a line, or when the polygon has no room.
    /// </summary>
    public (Geometry Before, Geometry After)? OffsetAreas(int part, double distance)
    {
        if (!CanOffset || !HasArea || part < 0 || part >= _parts.Count)
            return null;

        var polygon = Polygons()[RingOf(part).Polygon];

        return ShapeOffset.Polygon(polygon, distance) is { } offset ? (polygon, offset) : null;
    }

    /// <summary>
    /// Offsets the part by <paramref name="distance"/> (one step of undo): a copy that stays a part of the feature
    /// (<see cref="EditSketchKind.OffsetCopy"/>), a copy that is a new feature
    /// (<see cref="EditSketchKind.OffsetCopyIntoFeatures"/>), both for lines only, or the part itself moved
    /// (<see cref="EditSketchKind.OffsetMove"/>). False, with nothing changed, when nothing is left at that distance or
    /// the kind is not offered for this edit.
    /// </summary>
    public bool TryOffset(int part, double distance, EditSketchKind kind)
    {
        if (!CanOffset || !IsOffset(kind) || part < 0 || part >= _parts.Count)
            return false;

        if ((kind == EditSketchKind.OffsetCopy && !CanOffsetCopyIntoParts) || (kind == EditSketchKind.OffsetCopyIntoFeatures && !CanOffsetCopyIntoFeatures))
            return false;

        SyncFeatures();

        var done = HasArea ? OffsetPolygon(part, distance, kind) : OffsetLine(part, distance, kind);

        if (done)
            _lastOffsetKind = kind;

        return done;
    }

    private bool OffsetLine(int part, double distance, EditSketchKind kind)
    {
        var srid = _webMercatorGeometry.Srid;

        var pieces = ShapeOffset.Line(_parts[part].Geometry.Points, distance)
            .Select(piece => Geometry.Create(piece.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, srid))
            .ToList();

        if (pieces.Count == 0)
            return false;

        var wasOneLine = _webMercatorGeometry.Type == GeometryType.LineString;

        var lines = wasOneLine ? new List<Geometry> { _webMercatorGeometry } : _webMercatorGeometry.Geometries!.ToList();

        var features = _partFeatures.ToList();

        if (kind == EditSketchKind.OffsetMove)
        {
            var feature = features[part];

            lines.RemoveAt(part);
            lines.InsertRange(part, pieces);

            features.RemoveAt(part);
            features.InsertRange(part, Enumerable.Repeat(feature, pieces.Count));
        }
        else
        {
            lines.AddRange(pieces);

            features.AddRange(Enumerable.Repeat(kind == EditSketchKind.OffsetCopyIntoFeatures ? NewFeatureBeside(features, part, 1) : features[part], pieces.Count));
        }

        Replace(wasOneLine && lines.Count == 1 ? lines[0] : Geometry.Create(lines, GeometryType.MultiLineString, srid), features);

        return true;
    }

    private bool OffsetPolygon(int part, double distance, EditSketchKind kind)
    {
        // a polygon is grown or shrunk; a copy would lie over it (see the top of this file)
        if (kind != EditSketchKind.OffsetMove)
            return false;

        var polygons = Polygons();

        var index = RingOf(part).Polygon;

        if (ShapeOffset.Polygon(polygons[index], distance) is not { } offset)
            return false;

        var features = _partFeatures.ToList();

        var first = FirstRing(index);

        var feature = features[first];

        // a hole may have closed up: the polygon's rings are counted again
        features.RemoveRange(first, polygons[index].Geometries!.Count);
        features.InsertRange(first, Enumerable.Repeat(feature, offset.Geometries!.Count));

        polygons[index] = offset;

        Replace(Rebuilt(polygons), features);

        return true;
    }

    /// <summary>
    /// A new feature for a copy of the parts from <paramref name="first"/> on: as when a cut makes features, what the
    /// copy came from is from now on named as the feature that keeps the ID, if it was only so by default.
    /// </summary>
    private int NewFeatureBeside(List<int> features, int first, int count)
    {
        for (int i = first; i < first + count; i++)
        {
            if (features[i] != 0)
                continue;

            if (_keeperFeature == 0)
                _keeperFeature = _nextFeature++;

            features[i] = _keeperFeature;
        }

        return _nextFeature++;
    }

    // the place on a line or ring nearest to a point: the segment it is on, the place, and how far the point is
    private static (int Segment, Point Point, double Distance) NearestOn(IReadOnlyList<Point> points, bool isRing, Point from)
    {
        var best = (Segment: 0, Point: points[0], Distance: double.MaxValue);

        var segments = isRing ? points.Count : points.Count - 1;

        for (int i = 0; i < segments; i++)
        {
            var nearest = NearestOnSegment(points[i], points[(i + 1) % points.Count], from);

            var distance = Distance(nearest, from);

            if (distance < best.Distance)
                best = (i, nearest, distance);
        }

        return best;
    }
}
