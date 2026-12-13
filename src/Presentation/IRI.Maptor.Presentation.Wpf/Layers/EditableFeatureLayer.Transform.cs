using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Analysis;

using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.Layers;

// Move, rotate and copy (step 6 of the edit tools): the edited shape, or one part of it, moved by a vector, turned
// round a point, or copied to another place (ShapeTransform in Core.Spatial). What is changed is named by a part:
// that line of a multi-line, or the polygon that ring is in (with its holes); -1 is the whole shape. The map lets the
// user give the vector or the angle with the pointer or by typing (MapViewer.Transform.cs); here the change is worked
// out, previewed and put into the geometry as one step of undo. The points keep their order and the parts their
// features. A copy is a new part of the feature or a new feature, as an offset copy is.
// A polygon may not come to lie on or in another polygon of the shape: in an edit a ring inside another ring is a
// hole of it (GetLastGeometry puts the rings together by what holds what), so such a move or copy is refused.
public partial class EditableFeatureLayer
{
    /// <summary>The whole shape, where a part is asked for.</summary>
    public const int WholeShape = -1;

    /// <summary>True when the shape can be moved, turned or copied: an edit of a line or a polygon on a map that draws in edits.</summary>
    public bool CanTransform => CanDrawInEdit && (HasArea || IsLineEdit);

    /// <summary>True when a copy can be a feature of its own: an edit that may split into features.</summary>
    public bool CanCopyIntoFeatures => CanTransform && CanSplit;

    /// <summary>True for the kinds that move, copy or turn the shape instead of drawing a line.</summary>
    public static bool IsTransform(EditSketchKind kind)
        => kind is EditSketchKind.Move or EditSketchKind.Copy or EditSketchKind.CopyIntoFeatures or EditSketchKind.Rotate or EditSketchKind.RotateAround;

    // the kind of copy used last while the application runs, as the edit menu remembers the last split
    private static bool _lastCopyWasIntoFeatures;

    private RelayCommand? _moveCommand;
    private RelayCommand? _rotateCommand;
    private RelayCommand? _copyCommand;

    /// <summary>"Move" in the sketch bar: the whole shape; the first click says where it is held.</summary>
    public RelayCommand MoveCommand => _moveCommand ??= new RelayCommand(_ => BeginEditSketch(EditSketchKind.Move), _ => CanTransform);

    /// <summary>"Rotate" in the sketch bar: the whole shape, round its middle.</summary>
    public RelayCommand RotateCommand => _rotateCommand ??= new RelayCommand(_ => BeginEditSketch(EditSketchKind.Rotate), _ => CanTransform);

    /// <summary>"Copy" in the sketch bar: the whole shape, as parts or as a feature, whichever was used last and is offered.</summary>
    public RelayCommand CopyCommand
        => _copyCommand ??= new RelayCommand(
            _ => BeginEditSketch(_lastCopyWasIntoFeatures && CanCopyIntoFeatures ? EditSketchKind.CopyIntoFeatures : EditSketchKind.Copy),
            _ => CanTransform);

    /// <summary>
    /// What <paramref name="part"/> names, as lines to draw (a ring with its first point once more at the end): the
    /// part before it is moved or turned. Empty when there is no such part.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Point>> TransformSubject(int part) => Outlines(Units(part).Select(u => u.Geometry));

    /// <summary>The middle of the box round what <paramref name="part"/> names: what it is turned round by default. Null when there is no such part.</summary>
    public Point? MiddleOf(int part)
    {
        var points = Units(part).SelectMany(u => PointsOf(u.Geometry)).ToList();

        return points.Count == 0
            ? null
            : new Point((points.Min(p => p.X) + points.Max(p => p.X)) / 2, (points.Min(p => p.Y) + points.Max(p => p.Y)) / 2);
    }

    /// <summary>What a move by (<paramref name="dx"/>, <paramref name="dy"/>) map units would give, as lines to draw.</summary>
    public IReadOnlyList<IReadOnlyList<Point>> MovePreview(int part, double dx, double dy)
        => Outlines(Units(part).Select(u => ShapeTransform.Move(u.Geometry, dx, dy)));

    /// <summary>What a turn round <paramref name="pivot"/> by <paramref name="degrees"/> (clockwise) would give, as lines to draw.</summary>
    public IReadOnlyList<IReadOnlyList<Point>> RotatePreview(int part, Point pivot, double degrees)
        => Outlines(Units(part).Select(u => ShapeTransform.Rotate(u.Geometry, pivot, degrees)));

    /// <summary>
    /// Moves what <paramref name="part"/> names by (<paramref name="dx"/>, <paramref name="dy"/>) map units (one
    /// step of undo). False, with nothing changed, for no move, or when a polygon would come to lie on another.
    /// </summary>
    public bool TryMove(int part, double dx, double dy)
        => (dx != 0 || dy != 0) && IsFinite(dx) && IsFinite(dy) && TryChange(part, g => ShapeTransform.Move(g, dx, dy));

    /// <summary>
    /// Turns what <paramref name="part"/> names round <paramref name="pivot"/> by <paramref name="degrees"/>,
    /// clockwise for a positive angle (one step of undo). False, with nothing changed, for no turn, or when a polygon
    /// would come to lie on another.
    /// </summary>
    public bool TryRotate(int part, Point pivot, double degrees)
        => IsFinite(degrees) && degrees % 360 != 0 && !pivot.IsNaN() && TryChange(part, g => ShapeTransform.Rotate(g, pivot, degrees));

    /// <summary>
    /// Copies what <paramref name="part"/> names to (<paramref name="dx"/>, <paramref name="dy"/>) map units away
    /// (one step of undo): new parts of the feature, or with <paramref name="intoFeatures"/> one new feature. False,
    /// with nothing changed, for no distance, when features are not offered, or when a polygon would come to lie on
    /// another.
    /// </summary>
    public bool TryCopy(int part, double dx, double dy, bool intoFeatures)
    {
        if (!CanTransform || (dx == 0 && dy == 0) || !IsFinite(dx) || !IsFinite(dy) || (intoFeatures && !CanCopyIntoFeatures))
            return false;

        SyncFeatures();

        var units = Units(part);

        if (units.Count == 0)
            return false;

        var all = AllUnits();

        var copies = units.Select(u => ShapeTransform.Move(u.Geometry, dx, dy)).ToList();

        if (HasArea && copies.Any(copy => all.Any(other => !IsClearOf(copy.Geometries![0].Points, other))))
            return false;

        var features = _partFeatures.ToList();

        // one new feature for all that is copied, named beside the first of what it came from
        var fresh = intoFeatures ? NewFeatureBeside(features, units[0].FirstPart, PartsIn(units[0].Geometry)) : 0;

        for (int i = 0; i < units.Count; i++)
        {
            var feature = intoFeatures ? fresh : features[units[i].FirstPart];

            features.AddRange(Enumerable.Repeat(feature, PartsIn(copies[i])));
        }

        Replace(Geometry.Create(all.Concat(copies).ToList(), HasArea ? GeometryType.MultiPolygon : GeometryType.MultiLineString, _webMercatorGeometry.Srid), features);

        _lastCopyWasIntoFeatures = intoFeatures;

        return true;
    }

    // the same parts in the same order, those named changed: the features of the parts stay as they are
    private bool TryChange(int part, Func<Geometry, Geometry> change)
    {
        if (!CanTransform)
            return false;

        SyncFeatures();

        var units = Units(part);

        if (units.Count == 0)
            return false;

        var all = AllUnits();

        var changed = units.ToDictionary(u => u.Index, u => change(u.Geometry));

        // a polygon on or in one that stays where it is would become its hole, or take it as one
        if (HasArea && changed.Values.Any(moved => Enumerable.Range(0, all.Count).Any(i => !changed.ContainsKey(i) && !IsClearOf(moved.Geometries![0].Points, all[i]))))
            return false;

        foreach (var (index, geometry) in changed)
            all[index] = geometry;

        var isSingle = _webMercatorGeometry.Type is GeometryType.LineString or GeometryType.Polygon;

        Replace(isSingle && all.Count == 1 ? all[0] : Geometry.Create(all, HasArea ? GeometryType.MultiPolygon : GeometryType.MultiLineString, _webMercatorGeometry.Srid), _partFeatures.ToList());

        return true;
    }

    // the lines of a line edit, the polygons of a polygon edit, in the order of the parts
    private List<Geometry> AllUnits()
        => HasArea
            ? Polygons()
            : _webMercatorGeometry.Type == GeometryType.LineString ? new List<Geometry> { _webMercatorGeometry } : _webMercatorGeometry.Geometries!.ToList();

    // what a part names: its line, the polygon its ring is in, or with WholeShape all of them; each with its place
    // among the units and the index of its first part
    private List<(int Index, Geometry Geometry, int FirstPart)> Units(int part)
    {
        var result = new List<(int Index, Geometry Geometry, int FirstPart)>();

        if (_webMercatorGeometry is null || !(HasArea || IsLineEdit) || part < WholeShape || part >= _parts.Count)
            return result;

        var all = AllUnits();

        var named = part == WholeShape ? -1 : HasArea ? RingOf(part).Polygon : part;

        var first = 0;

        for (int i = 0; i < all.Count; i++)
        {
            if (named < 0 || named == i)
                result.Add((i, all[i], first));

            first += PartsIn(all[i]);
        }

        return result;
    }

    private static int PartsIn(Geometry unit) => unit.Type == GeometryType.Polygon ? unit.Geometries!.Count : 1;

    private static IEnumerable<Point> PointsOf(Geometry unit)
        => unit.Type == GeometryType.Polygon ? unit.Geometries!.SelectMany(ring => ring.Points) : unit.Points;

    private static IReadOnlyList<IReadOnlyList<Point>> Outlines(IEnumerable<Geometry> units)
        => units
            .SelectMany(unit => unit.Type == GeometryType.Polygon
                ? unit.Geometries!.Select(ring => (IReadOnlyList<Point>)ring.Points.Concat(new[] { ring.Points[0] }).ToList())
                : new[] { (IReadOnlyList<Point>)unit.Points })
            .ToList();

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
