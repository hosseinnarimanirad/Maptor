using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Snapping;

using sb = IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Controls;

// Offset (step 8 of the edit tools, 2026-12-13): a part of the edited shape moved sideways, or copied at a distance
// (EditableFeatureLayer.Offset.cs). It runs as a line drawn in an edit does (the same draw phase, the same ways out:
// Esc, a right click, the edit ending), but no line is drawn: the pointer gives the side and the distance, through
// snapping, so a pointer on another edge offsets exactly up to it. The distance is shown in a box beside the place
// the offset was started at (OffsetBox, the look of the position box); a digit starts typing in it, in ground metres,
// and from then on the pointer gives only the side; its button puts the offset on the other side until the pointer
// crosses the shape. A click or Enter places it, as one step of undo. What is added shows in green and what is taken
// away in red, as every offered change does. Started from the sketch bar on a shape of several parts, the first click
// names the part.
public partial class MapViewer
{
    private OffsetMarks? _offsetMarks;

    private OffsetBox? _offsetBox;

    // the part being offset, -1 while it is still to be clicked
    private int _offsetPart = -1;

    // the offset shown now, in map units and signed as EditableFeatureLayer.OffsetDistanceTo gives it
    private double? _offsetDistance;

    private sb.Point? _offsetPointer;

    // the side the pointer was on when "other side" was pressed (1 or -1): the offset is on the other one until the
    // pointer leaves that side; null while the pointer's side is the offset's
    private int? _offsetOtherSideOf;

    private static readonly Color AddedColour = Color.FromRgb(0x16, 0xA3, 0x4A);
    private static readonly Color RemovedColour = Color.FromRgb(0xDC, 0x26, 0x26);

    private bool IsOffsetting => _editSketchKind is { } kind && EditableFeatureLayer.IsOffset(kind);

    /// <summary>The marks of the offset being set; for tests.</summary>
    public OffsetMarks? OffsetMarksOnMap => _offsetMarks;

    /// <summary>The distance box of the offset being set, or null; for tests.</summary>
    public OffsetBox? OffsetBoxOnMap => _offsetBox;

    /// <summary>The part being offset, -1 when none; for tests.</summary>
    public int OffsetPartOnMap => IsOffsetting ? _offsetPart : -1;

    private void BeginOffset(EditableFeatureLayer layer, sb.Point? start)
    {
        ForgetOffset();

        // from the menu of an edge: that edge's part; from the sketch bar: the only part, else the one clicked first
        _offsetPart = start is { } from ? layer.OffsetPartAt(from) : layer.OffsetUnitCount == 1 ? 0 : -1;

        ShowOffsetNote();

        if (_offsetPart < 0)
            return;

        // with no place to start from, the part's place nearest the middle of the map
        var centre = new sb.Point((CurrentExtent.XMin + CurrentExtent.XMax) / 2, (CurrentExtent.YMin + CurrentExtent.YMax) / 2);

        ShowOffsetBox(layer, start ?? layer.OffsetFootOf(_offsetPart, centre) ?? centre);
    }

    private void ForgetOffset()
    {
        _offsetPart = -1;
        _offsetDistance = null;
        _offsetPointer = null;
        _offsetOtherSideOf = null;

        _offsetMarks?.Hide();

        if (_offsetBox is { } box)
        {
            _offsetBox = null;

            var hadFocus = box.IsKeyboardFocusWithin;

            this.menuOverlay.Children.Remove(box);

            // the keys go back to the map: with the focus left nowhere, its window would get none (Ctrl+Z, Esc)
            if (hadFocus && !this.Focus())
                Window.GetWindow(this)?.Focus();
        }
    }

    private void ShowOffsetNote()
    {
        var localization = LocalizationManager.Instance;

        _editSketchNote?.Show(
            localization[_offsetPart < 0 ? "map_sketch_offsetPickNote" : "map_sketch_offsetNote"],
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    }

    // the distance box, beside the place the offset was started at and clear of the edge there; it stays where it is
    // put (or dragged to) until the offset is over
    private void ShowOffsetBox(EditableFeatureLayer layer, sb.Point anchor)
    {
        var box = new OffsetBox();

        box.Changed = () => ShowOffset(sb.Point.NaN);

        box.Commit = PlaceOffset;

        box.OtherSide = () =>
        {
            if (_offsetPointer is not { } at || layer.OffsetDistanceTo(_offsetPart, at) is not { } toPointer)
                return;

            _offsetOtherSideOf = _offsetOtherSideOf is null ? (toPointer < 0 ? -1 : 1) : null;

            ShowOffset(sb.Point.NaN);
        };

        box.Closed = EndEditSketch;

        var screen = MapToScreen(anchor.AsWpfPoint());

        var edge = layer.FindEdge(anchor, double.MaxValue, -1);

        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var (left, top) = PlaceBeside(screen, box.DesiredSize,
            edge is { } e1 ? MapToScreen(e1.Start.AsWpfPoint()) : screen,
            edge is { } e2 ? MapToScreen(e2.End.AsWpfPoint()) : screen);

        // on whole pixels: the text of the box stays sharp
        Canvas.SetLeft(box, Math.Round(left));
        Canvas.SetTop(box, Math.Round(top));

        box.RenderTransform = box.DragOffset;

        _offsetBox = box;

        this.menuOverlay.Children.Add(box);
    }

    // a click: the part first when it is still to be named, else the offset is placed at the pointer
    private void ClickOffset(sb.Point point)
    {
        if (CurrentEditingLayer is not { } layer || point.IsNaN())
            return;

        if (_offsetPart < 0)
        {
            _offsetPart = layer.OffsetPartAt(point);

            ShowOffsetNote();

            if (_offsetPart >= 0)
                ShowOffsetBox(layer, layer.OffsetFootOf(_offsetPart, point) ?? point);

            return;
        }

        ShowOffset(point);

        PlaceOffset();
    }

    /// <summary>Puts the offset shown into the edit; true when it did (the offset is then over), false with a note why not.</summary>
    private bool PlaceOffset()
    {
        if (CurrentEditingLayer is not { } layer || _editSketchKind is not { } kind)
            return false;

        if (_offsetPart >= 0 && _offsetDistance is { } distance && layer.TryOffset(_offsetPart, distance, kind))
        {
            EndEditSketch();

            return true;
        }

        var localization = LocalizationManager.Instance;

        _pointerHint?.Show(
            Mouse.GetPosition(this.mapOverlay),
            localization[_offsetPart < 0 ? "map_sketch_offsetPickNote" : "map_sketch_offsetNothing"],
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        return false;
    }

    private void ShowOffset(sb.Point pointer)
    {
        if (CurrentEditingLayer is not { } layer || _offsetMarks is null || _editSketchKind is not { } kind)
            return;

        if (!pointer.IsNaN())
            _offsetPointer = pointer;

        if (_offsetPart < 0 || _offsetPointer is not { } at ||
            layer.OffsetDistanceTo(_offsetPart, at) is not { } toPointer || layer.OffsetFootOf(_offsetPart, at) is not { } foot)
        {
            HideOffset();

            return;
        }

        var pointerSide = toPointer < 0 ? -1 : 1;

        // "other side" holds until the pointer crosses the shape
        if (_offsetOtherSideOf is { } pressedOn && pressedOn != pointerSide)
            _offsetOtherSideOf = null;

        var side = _offsetOtherSideOf is null ? pointerSide : -pointerSide;

        // a map unit is not a metre in Web Mercator: the ground length of one, at the shape
        var groundPerMapUnit = WebMercatorGround.Length(foot, new sb.Point(foot.X + 100, foot.Y)) / 100;

        _offsetBox?.ShowDistance(Math.Abs(toPointer) * groundPerMapUnit);

        var hasTyped = _offsetBox?.HasTyped == true;

        // what is typed and is no distance: nothing to show (the box frames its field)
        if (hasTyped && (_offsetBox!.TypedMetres is null || !(groundPerMapUnit > 0)))
        {
            HideOffset();

            return;
        }

        var size = hasTyped ? _offsetBox!.TypedMetres!.Value / groundPerMapUnit : Math.Abs(toPointer);

        var distance = side * size;

        _offsetDistance = distance;

        var added = layer.OffsetPreview(_offsetPart, distance);

        // no room for the distance: the field says so
        _offsetBox?.ShowValidity(added is not null);

        // the note of a click that could not be placed is over once there is something to place
        if (added is not null)
            _pointerHint?.Hide();

        IReadOnlyList<IReadOnlyList<Point>> OnScreen(IEnumerable<IReadOnlyList<sb.Point>> lines)
            => lines.Select(line => (IReadOnlyList<Point>)line.Select(p => MapToScreen(p.AsWpfPoint())).ToList()).ToList();

        // a line that is moved goes away where it is
        var removed = added is not null && kind == EditSketchKind.OffsetMove && !layer.HasArea
            ? new[] { layer.GetPartsPoints()[_offsetPart] }
            : Array.Empty<IReadOnlyList<sb.Point>>();

        // the distance is measured from the shape towards the pointer, or away from it on the other side
        var toward = new Vector(at.X - foot.X, at.Y - foot.Y);

        var end = toward.Length > 0
            ? new sb.Point(foot.X + toward.X / toward.Length * size * side * pointerSide, foot.Y + toward.Y / toward.Length * size * side * pointerSide)
            : foot;

        _offsetMarks.Show(OnScreen(added ?? []), OnScreen(removed), MapToScreen(foot.AsWpfPoint()), MapToScreen(end.AsWpfPoint()));

        // a polygon: the strip it gains in green, the strip it loses in red, as a reshape shows them
        var areas = new List<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, bool Outlined)>();

        if (layer.OffsetAreas(_offsetPart, distance) is { } change)
        {
            if (PolygonBoolean.Difference(change.After, change.Before, false, 1e-6) is { } gained)
                areas.Add((ScreenRings(gained), AddedColour, false));

            if (PolygonBoolean.Difference(change.Before, change.After, false, 1e-6) is { } lost)
                areas.Add((ScreenRings(lost), RemovedColour, false));
        }

        _editSketchMarks?.ShowAreas(areas);
    }

    private void HideOffset()
    {
        _offsetDistance = null;

        _offsetMarks?.Hide();

        _editSketchMarks?.HideAreas();
    }

    /// <summary>A digit starts typing the distance in the box; true when the key was one.</summary>
    private bool HandleOffsetKey(Key key)
    {
        if (!IsOffsetting || _offsetBox is not { } box)
            return false;

        if (SegmentInputCharacter(key) is not { } character || character == '-')
            return false;

        box.BeginTyping(character);

        return true;
    }

    // Backspace (and Ctrl+Z) on the map: a typed distance goes; with none typed the offset is left, with no change
    private void TakeBackOffset()
    {
        if (_offsetBox is { HasTyped: true } box)
        {
            box.DistanceText = string.Empty;

            return;
        }

        EndEditSketch();
    }
}
