using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;

using sb = IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Controls;

// Trace (step 5 of the edit tools, 2026-12-13): with Trace on, a click on an edge after a point on an edge places
// the points along the edges between the two, in every draw phase that places points (a new drawing, a line being
// continued, a line drawn in an edit). The way is the shortest along the edges in view of the layers and drawings
// and the shape's own finished parts, never the stretch being drawn; Tab takes the other way round, Ctrl held draws
// straight, Backspace (and Ctrl+Z) takes the whole stretch back. With guides or typed values in force, with the edges
// not loaded yet, or past DrawingTracer.MaxPoints, the click draws straight as before. T switches Trace on and off.
public partial class MapViewer
{
    private readonly DrawingTracer _tracer = new();

    private readonly TracedStretches _tracedStretches = new();

    private TraceMarks? _traceMarks;

    // the way shown for the pointer now (both ends included), or null while a click would draw straight
    private IReadOnlyList<sb.Point>? _traceWay;

    // half a pixel: ends of edges this close are one point
    private const double TraceJoinPixels = 0.5;

    // the setting, where trace is offered at all (not in the simple interface, not against the application's rule)
    private bool IsTraceOn => IsTraceOffered && (_presenter?.MapSettings?.Snapping_Trace ?? false);

    private bool IsTraceOffered => _presenter?.Capabilities.Has(MapCapability.Trace) ?? true;

    /// <summary>The way a click would trace now, both ends included (Web Mercator), or null; for tests.</summary>
    public IReadOnlyList<sb.Point>? TraceWayOnMap => _traceWay;

    /// <summary>The marks of the way a click would trace; for tests.</summary>
    public TraceMarks? TraceMarksOnMap => _traceMarks;

    /// <summary>The point a traced stretch starts from: the last placed point of the sketch, or the end of the line being continued.</summary>
    private sb.Point? TraceStart()
    {
        if (ContinuedLineEnd is { } end)
            return new sb.Point(end.X, end.Y);

        return SketchEnds().Last;
    }

    /// <summary>The drawn shape's own lines and rings a stretch may follow: its finished parts, never the stretch being drawn.</summary>
    private IReadOnlyList<IReadOnlyList<sb.Point>> TraceOwnLines()
    {
        IEnumerable<IReadOnlyList<sb.Point>> parts;

        bool hasArea;

        if (_continuedLineEnd is { } end && CurrentEditingLayer is { } continued)
        {
            parts = continued.GetPartsPoints().Where((_, i) => i != end.Part);
            hasArea = false;
        }
        else if (IsEditSketching && CurrentEditingLayer is { } shaped)
        {
            parts = shaped.GetPartsPoints();
            hasArea = shaped.HasArea;
        }
        else if (this.Status == MapStatus.Drawing && drawingLayer?.GetLayer() is { } sketch)
        {
            var all = sketch.GetPartsPoints();

            parts = all.Take(_isPlacingVertex ? all.Count - 1 : all.Count);
            hasArea = sketch.HasArea;
        }
        else
        {
            return Array.Empty<IReadOnlyList<sb.Point>>();
        }

        // a ring is traced all round: its first point once more at the end
        return parts.Select(part => (IReadOnlyList<sb.Point>)(hasArea && part.Count >= 3 ? part.Concat(new[] { part[0] }).ToList() : part)).ToList();
    }

    /// <summary>
    /// The way a click at <paramref name="mapPoint"/> (under the pointer, not snapped) would trace, or null when it
    /// would draw straight.
    /// </summary>
    private IReadOnlyList<sb.Point>? FindTrace(sb.Point mapPoint)
        => TraceAsk(mapPoint) is { } ask ? _tracer.Find(ask.Start, ask.End, ask.Edges, ask.Own, ask.Tolerance, ask.Reach) : null;

    /// <summary>True when a click at <paramref name="mapPoint"/> could trace round the other side as well.</summary>
    private bool HasOtherTraceWay(sb.Point mapPoint)
        => TraceAsk(mapPoint) is { } ask && _tracer.HasOtherWay(ask.Start, ask.End, ask.Edges, ask.Own, ask.Tolerance, ask.Reach);

    /// <summary>What a trace for <paramref name="mapPoint"/> is asked with, or null when a click there draws straight anyway.</summary>
    private (sb.Point Start, sb.Point End, IReadOnlyList<(sb.Point A, sb.Point B)> Edges, IReadOnlyList<IReadOnlyList<sb.Point>> Own, double Tolerance, double Reach)?
        TraceAsk(sb.Point mapPoint)
    {
        if (!IsTraceOn || !_isPlacingVertex || _snapper is null || _vertexDragSegment is not null || mapPoint.IsNaN())
            return null;

        // a shape being moved is held at a point, but no line is drawn from it
        if (IsTransforming)
            return null;

        // Ctrl held: straight; typed values: the segment they give
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 || _segmentInput.Constraint.IsActive)
            return null;

        // the edges not loaded yet (or over the limit): straight
        if (TraceStart() is not { } start || _snapper.EdgesInView() is not { } inView)
            return null;

        // the end is where snapping puts it (when on), else found on an edge within the snap distance
        var end = _snapper.Snap(mapPoint)?.Location ?? mapPoint;

        var reach = ScreenToMap(_presenter?.MapSettings?.Snapping_TolerancePixels ?? MapSnapper.DefaultTolerancePixels);

        return (start, end, inView.Edges, TraceOwnLines(), ScreenToMap(TraceJoinPixels), reach);
    }

    /// <summary>
    /// After the point for the pointer is worked out: shows the way a click would trace, or hides it. Returns the
    /// point for the phase's band: with a way shown the straight band is not drawn (a new drawing and a line being
    /// continued are told the start itself), and a line drawn in an edit draws the way in its own marks.
    /// </summary>
    private sb.Point ShowTrace(sb.Point mapPoint, sb.Point resolved)
    {
        var way = FindTrace(mapPoint);

        _traceWay = way;

        if (way is null)
        {
            _traceMarks?.Hide();

            return resolved;
        }

        var localization = LocalizationManager.Instance;

        var text = string.Format(localization["map_trace_pill"], LocalizationManager.GetLocalizedNumberString(way.Count - 1));

        if (HasOtherTraceWay(mapPoint))
            text += " · " + localization["map_trace_pillTab"];

        _traceMarks?.Show(way.Select(p => MapToScreen(p.AsWpfPoint())).ToList(), MapToScreen(mapPoint.AsWpfPoint()), text,
                          localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        // a guide or the cursor box would speak of a straight segment
        _guideOverlay?.Hide();
        _cursorBox?.Hide();

        return IsEditSketching ? way[way.Count - 1] : TraceStart() ?? resolved;
    }

    private void HideTrace()
    {
        _traceWay = null;
        _traceMarks?.Hide();
    }

    /// <summary>
    /// For a click at <paramref name="mapPoint"/>: places the traced points with <paramref name="place"/>, one step
    /// of undo, and returns true; false when the click draws straight (nothing is placed).
    /// </summary>
    private bool TryPlaceTrace(sb.Point mapPoint, Action<sb.Point> place)
    {
        if (FindTrace(mapPoint) is not { } way)
            return false;

        var inner = way.Skip(1).Take(way.Count - 2).ToList();

        var end = way[way.Count - 1];

        _tracer.OtherWay = false;

        HideTrace();

        if (IsEditSketching)
        {
            // the points along the way go in as they are: one on the shape's outline must not end a cut or a stretch
            // early; the last one is a click like any other (it may end it, or close a ring)
            var before = _editSketchPoints.Count;

            _editSketchPoints.AddRange(inner);

            place(end);

            if (IsEditSketching)
                _tracedStretches.Add(before, _editSketchPoints.Count);

            return true;
        }

        if (IsContinuingLine && CurrentEditingLayer is { } continued)
        {
            // one point, as far as Backspace is concerned: it takes back one step of undo
            var steps = _continuedPointCount;

            continued.AsOneUndoStep(() =>
            {
                foreach (var point in inner)
                    place(point);

                place(end);
            });

            if (IsContinuingLine && _continuedPointCount > steps)
                _continuedPointCount = steps + 1;

            return true;
        }

        if (this.Status == MapStatus.Drawing && drawingLayer?.GetLayer() is { } sketch)
        {
            var before = sketch.GetCurrentPartPoints().Count;

            sketch.AsOneUndoStep(() =>
            {
                foreach (var point in inner)
                    place(point);

                place(end);
            });

            _tracedStretches.Add(before, sketch.GetCurrentPartPoints().Count);

            return true;
        }

        return false;
    }

    /// <summary>
    /// Backspace on a new drawing whose last points are a traced stretch: takes them all away (one step of undo) and
    /// returns true; false to take away one point as usual.
    /// </summary>
    private bool TryTakeBackTracedDrawing()
    {
        if (drawingLayer?.GetLayer() is not { } sketch)
            return false;

        var count = sketch.GetCurrentPartPoints().Count;

        // the first point stays: with it gone the sketch would be cancelled
        if (_tracedStretches.TakeBack(count) is not { } before || before < 1)
            return false;

        sketch.AsOneUndoStep(() =>
        {
            while (sketch.GetCurrentPartPoints().Count > before && sketch.TryRemoveLastPlacedVertex())
            {
            }
        });

        return true;
    }

    /// <summary>Backspace on a line drawn in an edit whose last points are a traced stretch: takes them all away and returns true.</summary>
    private bool TryTakeBackTracedEditSketch()
    {
        if (_tracedStretches.TakeBack(_editSketchPoints.Count) is not { } before || before < 1)
            return false;

        _editSketchPoints.RemoveRange(before, _editSketchPoints.Count - before);

        return true;
    }

    /// <summary>T switches Trace on and off; Tab, while a way is shown, takes the other way round. True when the key was used.</summary>
    private bool HandleTraceKey(Key key)
    {
        if (_drawPhaseGesture is null || _presenter?.MapSettings is not { } settings || !IsTraceOffered)
            return false;

        switch (key)
        {
            case Key.T:
                settings.Snapping_Trace = !settings.Snapping_Trace;

                _tracer.OtherWay = false;

                RefreshDrawingAids();

                return true;

            case Key.Tab when _traceWay is not null:
                _tracer.OtherWay = !_tracer.OtherWay;

                // with no way round the other side Tab changes nothing
                if (_drawPhaseGesture is { } gesture)
                {
                    gesture.RaiseHover();

                    if (_traceWay is null)
                    {
                        _tracer.OtherWay = !_tracer.OtherWay;

                        gesture.RaiseHover();
                    }
                }

                return true;
        }

        return false;
    }
}
