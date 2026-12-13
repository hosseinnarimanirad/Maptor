using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Snapping;

using sb = IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Controls;

// Move, copy and rotate (step 6 of the edit tools, 2026-12-13): the edited shape, or the part it was started at,
// put somewhere else, copied there, or turned (EditableFeatureLayer.Transform.cs). They run as a line drawn in an
// edit does (the same draw phase, the same ways out: Esc, a right click, the edit ending); no line is drawn.
//  - Move and copy: the shape is held at a place (where its menu was opened; from the sketch bar, the first click)
//    and the next click says where that place goes. The held place is the one point of the sketch, so the segment
//    from it to the pointer has everything a drawn segment has: snapping, guides, the cursor box, typed length and
//    bearing (L, B).
//  - Rotate: round the middle of the shape, the place it was started at following the pointer's direction; "rotate
//    around here" turns it round that place instead, its middle following the pointer. The angle (clockwise) shows
//    in a MapValueBox, where a digit or a minus starts typing it.
// A click or Enter makes the change, as one step of undo. Where the shape would go is drawn green; where it is, red
// when it leaves that place.
public partial class MapViewer
{
    private int _transformPart = EditableFeatureLayer.WholeShape;

    // move, copy: the place the shape is held at, null while it is still to be clicked; rotate: the place whose
    // direction from the pivot follows the pointer
    private sb.Point? _transformBase;

    // true when the held place was clicked after the move began (from the sketch bar): Backspace lets it go
    private bool _transformBaseWasClicked;

    private sb.Point? _transformPivot;

    private sb.Point? _transformPointer;

    // the turn shown now, in degrees clockwise; null while there is none to make
    private double? _transformAngle;

    private MapValueBox? _angleBox;

    private bool IsTransforming => _editSketchKind is { } kind && EditableFeatureLayer.IsTransform(kind);

    private bool IsTurning => _editSketchKind is EditSketchKind.Rotate or EditSketchKind.RotateAround;

    /// <summary>The angle box of the turn being set, or null; for tests.</summary>
    public MapValueBox? AngleBoxOnMap => _angleBox;

    /// <summary>The part being moved, turned or copied (<see cref="EditableFeatureLayer.WholeShape"/> for all of it); for tests.</summary>
    public int TransformPartOnMap => _transformPart;

    private void BeginTransform(EditableFeatureLayer layer, EditSketchKind kind, sb.Point? start)
    {
        ForgetTransform();

        // from the menu of an edge or a vertex: its part; from the sketch bar: the whole shape
        _transformPart = start is { } at ? layer.OffsetPartAt(at) : EditableFeatureLayer.WholeShape;

        if (kind is EditSketchKind.Rotate or EditSketchKind.RotateAround)
        {
            if (layer.MiddleOf(_transformPart) is not { } middle)
            {
                EndEditSketch();

                return;
            }

            var isRoundMiddle = kind == EditSketchKind.Rotate || start is null;

            _transformPivot = isRoundMiddle ? middle : start;

            var pivot = _transformPivot!;

            // what follows the pointer: the place it was started at (round the middle), or the middle; when that is
            // the pivot itself (or there is none), the point of the shape farthest from the pivot
            var follows = isRoundMiddle ? start : middle;

            if (follows is null || Distance(follows, pivot) <= ScreenToMap(1))
                follows = layer.TransformSubject(_transformPart).SelectMany(line => line).OrderByDescending(p => Distance(p, pivot)).FirstOrDefault();

            if (follows is null)
            {
                EndEditSketch();

                return;
            }

            _transformBase = follows;

            ShowAngleBox(layer, follows);
        }
        else if (start is { } held)
        {
            HoldAt(held);
        }

        ShowTransformNote();

        ShowTransform(sb.Point.NaN);
    }

    // the held place is the one point of the sketch: the segment from it has guides, the cursor box and typed values
    private void HoldAt(sb.Point place)
    {
        _transformBase = new sb.Point(place.X, place.Y);

        _editSketchPoints.Clear();
        _editSketchPoints.Add(_transformBase);
    }

    private void ForgetTransform()
    {
        _transformPart = EditableFeatureLayer.WholeShape;
        _transformBase = null;
        _transformBaseWasClicked = false;
        _transformPivot = null;
        _transformPointer = null;
        _transformAngle = null;

        if (_angleBox is { } box)
        {
            _angleBox = null;

            RemoveValueBox(box);
        }
    }

    private void ShowTransformNote()
    {
        var localization = LocalizationManager.Instance;

        var note = _editSketchKind switch
        {
            EditSketchKind.Rotate or EditSketchKind.RotateAround => "map_sketch_rotateNote",
            _ when _transformBase is null => "map_sketch_takeNote",
            EditSketchKind.Move => "map_sketch_moveNote",
            _ => "map_sketch_copyNote",
        };

        _editSketchNote?.Show(localization[note], localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    }

    private void ShowAngleBox(EditableFeatureLayer layer, sb.Point anchor)
    {
        var localization = LocalizationManager.Instance;

        var box = new MapValueBox(localization["mapPanel_rotate_angle"], "°", localization["mapPanel_rotate_hint"], allowsNegative: true);

        box.Changed = () => ShowTransform(sb.Point.NaN);

        box.Commit = PlaceTransform;

        box.Closed = EndEditSketch;

        _angleBox = box;

        PutValueBox(box, layer, anchor);
    }

    // a click: the place to hold the shape at when it is still to be given, else the change is made at the pointer
    private void ClickTransform(sb.Point point)
    {
        if (point.IsNaN())
            return;

        if (!IsTurning && _transformBase is null)
        {
            HoldAt(point);

            _transformBaseWasClicked = true;

            ShowTransformNote();

            return;
        }

        ShowTransform(point);

        PlaceTransform();
    }

    /// <summary>Makes the change shown; true when it did (it is then over), false when there was none to make or it could not be made (a note says why).</summary>
    private bool PlaceTransform()
    {
        if (CurrentEditingLayer is not { } layer || _editSketchKind is not { } kind)
            return false;

        bool done;

        if (IsTurning)
        {
            if (_transformPivot is not { } pivot || _transformAngle is not { } angle || angle % 360 == 0)
                return false;

            done = layer.TryRotate(_transformPart, pivot, angle);
        }
        else
        {
            if (_transformBase is not { } from || _transformPointer is not { } to || (to.X == from.X && to.Y == from.Y))
                return false;

            var dx = to.X - from.X;
            var dy = to.Y - from.Y;

            done = kind switch
            {
                EditSketchKind.Move => layer.TryMove(_transformPart, dx, dy),
                EditSketchKind.Copy => layer.TryCopy(_transformPart, dx, dy, intoFeatures: false),
                _ => layer.TryCopy(_transformPart, dx, dy, intoFeatures: true),
            };
        }

        if (done)
        {
            EndEditSketch();

            return true;
        }

        // the one thing that stops a change that is one: a polygon on another polygon of the shape
        var localization = LocalizationManager.Instance;

        _pointerHint?.Show(
            Mouse.GetPosition(this.mapOverlay),
            localization["map_sketch_moveOnPolygon"],
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        return false;
    }

    private void ShowTransform(sb.Point pointer)
    {
        if (CurrentEditingLayer is not { } layer || _changeMarks is null || _editSketchKind is not { } kind)
            return;

        if (!pointer.IsNaN())
            _transformPointer = pointer;

        IReadOnlyList<IReadOnlyList<Point>> OnScreen(IEnumerable<IReadOnlyList<sb.Point>> lines)
            => lines.Select(line => (IReadOnlyList<Point>)line.Select(p => MapToScreen(p.AsWpfPoint())).ToList()).ToList();

        if (_transformBase is not { } from || _transformPointer is not { } to)
        {
            _changeMarks.Hide();

            return;
        }

        // where the shape is: it leaves that place, unless it is copied
        var isCopy = kind is EditSketchKind.Copy or EditSketchKind.CopyIntoFeatures;

        var removed = OnScreen(isCopy ? Array.Empty<IReadOnlyList<sb.Point>>() : layer.TransformSubject(_transformPart));

        if (!IsTurning)
        {
            _changeMarks.Show(
                OnScreen(layer.MovePreview(_transformPart, to.X - from.X, to.Y - from.Y)),
                removed,
                MapToScreen(from.AsWpfPoint()),
                MapToScreen(to.AsWpfPoint()));

            return;
        }

        if (_transformPivot is not { } pivot)
            return;

        // the turn that takes the direction of the followed place to the pointer's, the short way round
        var hasDirection = Distance(to, pivot) > 0;

        var toPointer = hasDirection ? Normalised(WebMercatorGround.Bearing(pivot, to) - WebMercatorGround.Bearing(pivot, from)) : 0;

        _angleBox?.ShowValue(toPointer);

        var hasTyped = _angleBox?.HasTyped == true;

        if (hasTyped && _angleBox!.TypedValue is null)
        {
            _transformAngle = null;

            _changeMarks.Hide();

            return;
        }

        var angle = hasTyped ? _angleBox!.TypedValue!.Value : toPointer;

        _transformAngle = angle;

        // the line from the pivot to where the followed place goes
        var end = ShapeTransform.Rotate(from, pivot, angle);

        _changeMarks.Show(
            OnScreen(layer.RotatePreview(_transformPart, pivot, angle)),
            removed,
            MapToScreen(pivot.AsWpfPoint()),
            MapToScreen(end.AsWpfPoint()));

        // the note of a click that could not be made is over once the pointer moves on
        if (!pointer.IsNaN())
            _pointerHint?.Hide();
    }

    // an angle above -180 up to 180
    private static double Normalised(double degrees)
    {
        degrees %= 360;

        return degrees > 180 ? degrees - 360 : degrees <= -180 ? degrees + 360 : degrees;
    }

    /// <summary>A digit or a minus starts typing the angle in the box; true when the key was one.</summary>
    private bool HandleTransformKey(Key key)
    {
        if (!IsTurning || _angleBox is not { } box || SegmentInputCharacter(key) is not { } character)
            return false;

        box.BeginTyping(character);

        return true;
    }

    // Backspace (and Ctrl+Z) on the map: a typed angle goes, or the place clicked to hold the shape at; with neither
    // the tool is left, with no change
    private void TakeBackTransform()
    {
        if (_angleBox is { HasTyped: true } box)
        {
            box.ValueText = string.Empty;

            return;
        }

        if (!IsTurning && _transformBaseWasClicked)
        {
            _transformBase = null;
            _transformBaseWasClicked = false;

            _editSketchPoints.Clear();

            _changeMarks?.Hide();

            ShowTransformNote();

            return;
        }

        EndEditSketch();
    }
}
