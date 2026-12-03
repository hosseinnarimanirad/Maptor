using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// Decides where each line's value is written, and whether it is spelled out or abbreviated.
/// </summary>
/// <remarks>
/// <para>
/// A value is placed where its line <em>crosses</em> the label anchor — a latitude just inside the
/// bottom of the view, a longitude just inside the left, and so on. Interpolating the crossing
/// rather than taking the line's endpoint is what makes a bowed line work: the numbers stay in a
/// straight row along the margin even though the lines they belong to are curves.
/// </para>
/// <para>
/// The spelled-out / abbreviated decision is tracked <em>per side</em>, and per group where a grid
/// restarts (each UTM zone and hemisphere is its own group). So the first value met along the
/// bottom is written in full, and so is the first one met along the top, even though they belong
/// to the same lines — a reader coming in from either edge finds a full reference there.
/// </para>
/// <para>
/// With a collar, every value written also leaves a <see cref="MapGridLineKind.Tick"/>: the piece
/// of its line that crosses into the band, so the number is visibly tied to the line it reads.
/// </para>
/// </remarks>
internal sealed class MapGridLabelPlacer
{
    private readonly MapGridDefinition _definition;

    private readonly MapGridOptions _options;

    private readonly MapGridFrame _frame;

    /// <summary>The run last written on each (group, axis, side), so a new run can re-spell the value.</summary>
    private readonly Dictionary<string, long> _runs = new Dictionary<string, long>();

    /// <summary>Without a collar: every value already written, in geodetic degrees, so the next one can avoid it.</summary>
    private readonly List<Point> _placed = new List<Point>();

    /// <summary>With a collar: what each band already holds — where along the edge, and how much room it takes.</summary>
    private readonly List<(MapGridSide Side, double Along, double Half)> _placedInBands = new List<(MapGridSide, double, double)>();

    private readonly double _minSeparationX;

    private readonly double _minSeparationY;

    internal MapGridLabelPlacer(MapGridDefinition definition, MapGridOptions options, MapGridFrame frame)
    {
        _definition = definition;
        _options = options;
        _frame = frame;

        _minSeparationX = Math.Abs(frame.View.Width) * options.MinLabelSeparationX;
        _minSeparationY = Math.Abs(frame.View.Height) * options.MinLabelSeparationY;
    }

    internal List<MapGridLabel> Labels { get; } = new List<MapGridLabel>();

    /// <summary>The ticks of the values written; empty without a collar.</summary>
    internal List<MapGridLine> Ticks { get; } = new List<MapGridLine>();

    internal bool IsFull => Labels.Count >= _options.MaxLabels;

    /// <summary>
    /// Writes one line's value on every requested edge it reaches.
    /// </summary>
    /// <param name="parts">
    /// The line's geodetic parts, clipped to the view (or to its zone strip) but <em>not</em> to the
    /// inside of the collar: a value is found where the line crosses its band.
    /// </param>
    /// <param name="axis">Which family the line belongs to; decides which two edges are candidates.</param>
    /// <param name="kind">Minor lines are left unnumbered unless <see cref="MapGridOptions.LabelMinorLines"/> says otherwise.</param>
    /// <param name="value">The line's value, carried through to the label for callers that need it.</param>
    /// <param name="zone">The UTM zone the line belongs to, or null.</param>
    /// <param name="highPart">
    /// The run the value is abbreviated within. A label is spelled out in full when this differs
    /// from the last one written on the same side.
    /// </param>
    /// <param name="text">
    /// Builds the text; the first argument is true for the spelled-out form, the second is where the
    /// value will be written, in geodetic degrees.
    /// </param>
    /// <param name="groupKey">
    /// Which run the line belongs to. Empty for a single-plane grid; per zone and hemisphere for
    /// UTM, where the numbering genuinely restarts.
    /// </param>
    internal void Place(
        List<List<Point>> parts,
        MapGridAxis axis,
        MapGridLineKind kind,
        double value,
        int? zone,
        long highPart,
        Func<bool, Point, string> text,
        string groupKey)
    {
        if (kind == MapGridLineKind.Minor && !_options.LabelMinorLines)
            return;

        if (parts.Count == 0 || IsFull)
            return;

        foreach (var side in GetSides(axis))
        {
            if ((_definition.LabelSides & side) == 0)
                continue;

            var position = FindCrossing(parts, axis, side);

            if (position is null)
                continue;

            // The corners of a collar belong to both edges and are left to neither.
            if (!_frame.IsOnTheRunOf(side, position))
                continue;

            var key = groupKey + "|" + axis + "|" + side;

            var isFull = !_runs.TryGetValue(key, out var previousHigh) || previousHigh != highPart;

            var label = text(isFull, position);

            if (string.IsNullOrEmpty(label))
                continue;

            var webMercator = MapGridGeometry.ToWebMercator(position.X, position.Y);

            // Checked *before* the run state is touched, and that ordering is load-bearing: a
            // suppressed value must not consume the spelled-out slot, or the next line along the
            // edge would print bare digits with no full reference anywhere to read them against.
            if (!TryTakeRoom(side, position, webMercator, label))
                continue;

            _runs[key] = highPart;

            Labels.Add(new MapGridLabel(label, webMercator, axis, side, kind, isFull, value, zone));

            AddTick(parts, axis, side, value, zone);

            if (IsFull)
                return;
        }
    }

    /// <summary>
    /// Whether a value can be written here without printing on one already there; if it can, the
    /// room is taken.
    /// </summary>
    private bool TryTakeRoom(MapGridSide side, Point geodetic, Point webMercator, string label)
    {
        if (!_frame.HasCollar)
        {
            // Both axes have to be close for it to count: two values far apart along an edge do not
            // overlap however near they are to the same latitude.
            foreach (var placed in _placed)
            {
                if (Math.Abs(placed.X - geodetic.X) < _minSeparationX
                    && Math.Abs(placed.Y - geodetic.Y) < _minSeparationY)
                {
                    return false;
                }
            }

            _placed.Add(geodetic);

            return true;
        }

        // In a band the values of one side sit in a row, so only the distance along that row
        // matters — measured in pixels, with the width the text will really take.
        var pixelSize = _frame.PixelSize ?? 1.0;

        var isHorizontal = side == MapGridSide.Bottom || side == MapGridSide.Top;

        var along = isHorizontal ? webMercator.X : webMercator.Y;

        var half = (isHorizontal ? label.Length * _options.LabelCharacterWidth : _options.LabelHeight) * pixelSize / 2;

        var gap = _options.LabelGap * pixelSize;

        foreach (var placed in _placedInBands)
        {
            if (placed.Side == side && Math.Abs(placed.Along - along) < placed.Half + half + gap)
                return false;
        }

        _placedInBands.Add((side, along, half));

        return true;
    }

    /// <summary>The piece of the line that crosses into its band on this side.</summary>
    private void AddTick(List<List<Point>> parts, MapGridAxis axis, MapGridSide side, double value, int? zone)
    {
        var box = _frame.GetTickBox(side);

        if (box is null)
            return;

        foreach (var part in parts)
        {
            var pieces = MapGridGeometry.ClipToBox(part, box.Value);

            if (pieces.Count == 0)
                continue;

            Ticks.Add(new MapGridLine(axis, MapGridLineKind.Tick, value, MapGridGeometry.ToWebMercator(pieces[0]), zone));

            return;
        }
    }

    private static MapGridSide[] GetSides(MapGridAxis axis)
        => axis == MapGridAxis.X
            ? new[] { MapGridSide.Bottom, MapGridSide.Top }
            : new[] { MapGridSide.Left, MapGridSide.Right };

    private Point? FindCrossing(List<List<Point>> parts, MapGridAxis axis, MapGridSide side)
    {
        foreach (var part in parts)
        {
            var crossing = axis == MapGridAxis.X
                ? MapGridGeometry.InterpolateAtLatitude(part, side == MapGridSide.Bottom ? _frame.BottomLatitude : _frame.TopLatitude)
                : MapGridGeometry.InterpolateAtLongitude(part, side == MapGridSide.Left ? _frame.LeftLongitude : _frame.RightLongitude);

            if (crossing is not null)
                return crossing;
        }

        return null;
    }
}
