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

    private readonly List<MapGridLabel> _labels = new List<MapGridLabel>();

    // what Finish needs to write a placed value again in its other form
    private readonly List<Placed> _placed = new List<Placed>();

    private bool _isFinished;

    private sealed class Placed
    {
        public int Index;
        public string Key = string.Empty;
        public double Along;
        public long HighPart;
        public Point Position = default!;
        public Func<bool, Point, string> Text = default!;
        public Func<bool, (int Start, int Length, int Trailing)>? PrincipalOf;
        public MapGridSide Side;
        public bool IsRemoved;
    }

    /// <summary>
    /// The values placed, each in its final form. Read once every line has been offered: reading
    /// settles which values are spelled out (see <see cref="Finish"/>).
    /// </summary>
    internal List<MapGridLabel> Labels
    {
        get
        {
            Finish();

            return _labels;
        }
    }

    /// <summary>A value written inside the map, which takes no room on an edge.</summary>
    internal void AddInside(MapGridLabel label) => _labels.Add(label);

    /// <summary>The ticks of the values written; empty without a collar.</summary>
    internal List<MapGridLine> Ticks { get; } = new List<MapGridLine>();

    internal bool IsFull => _labels.Count >= _options.MaxLabels;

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
    /// <param name="principalOf">
    /// For a value written in two sizes: where its full-size part begins and how long it is, for
    /// the spelled-out form (true) or the short one. Null when all of it is full size.
    /// </param>
    internal void Place(
        List<List<Point>> parts,
        MapGridAxis axis,
        MapGridLineKind kind,
        double value,
        int? zone,
        long highPart,
        Func<bool, Point, string> text,
        string groupKey,
        Func<bool, (int Start, int Length, int Trailing)>? principalOf = null)
    {
        if (kind == MapGridLineKind.Minor && !_options.LabelMinorLines)
            return;

        if (parts.Count == 0 || IsFull || !_frame.IsWritten(kind))
            return;

        foreach (var side in GetSides(axis))
        {
            if ((_definition.LabelSides & _frame.Sides & side) == 0)
                continue;

            var position = FindCrossing(parts, axis, side);

            if (position is null)
                continue;

            // The corners of a collar belong to both edges and are left to neither.
            if (!_frame.IsOnTheRunOf(side, position))
                continue;

            // Placed in its short form: which values are spelled out is settled once all of them
            // are placed (Finish), when it is known which come first and last along the edge.
            var isFull = false;

            var label = text(isFull, position);

            if (string.IsNullOrEmpty(label))
            {
                isFull = true;

                label = text(isFull, position);
            }

            if (string.IsNullOrEmpty(label))
                continue;

            var webMercator = MapGridGeometry.ToWebMercator(position.X, position.Y);

            // Checked *before* the run state is touched, and that ordering is load-bearing: a
            // suppressed value must not consume the spelled-out slot, or the next line along the
            // edge would print bare digits with no full reference anywhere to read them against.
            if (!TryTakeRoom(side, position, webMercator, label))
                continue;

            var principal = principalOf?.Invoke(isFull);

            _placed.Add(new Placed
            {
                Index = _labels.Count,
                // One run along each edge, whatever group a value is in: a grid that restarts at a
                // zone boundary still has one first and one last value on the edge. The captions
                // of the boundaries themselves are a run of their own.
                Key = axis + "|" + side + "|" + (kind == MapGridLineKind.ZoneSeam),
                Side = side,
                Along = side == MapGridSide.Bottom || side == MapGridSide.Top ? webMercator.X : webMercator.Y,
                HighPart = highPart,
                Position = position,
                Text = text,
                PrincipalOf = principalOf,
            });

            _labels.Add(new MapGridLabel(label, webMercator, axis, side, kind, isFull, value, zone, principal?.Length, principal?.Start ?? 0, principal?.Trailing ?? 0));

            AddTick(parts, axis, side, value, zone);

            if (IsFull)
                return;
        }
    }

    /// <summary>
    /// Settles which values are spelled out, now that all of them are placed: along each edge the
    /// first and the last, and any whose high part differs from the one before it. While placing,
    /// "first" could only mean first offered, and a subdivision is offered after every principal
    /// line; here it means first along the edge. A value that should be spelled out and has no
    /// room for the longer text stays short.
    /// </summary>
    private void Finish()
    {
        if (_isFinished)
            return;

        _isFinished = true;

        var runs = new Dictionary<string, List<Placed>>();

        foreach (var placed in _placed)
        {
            if (!runs.TryGetValue(placed.Key, out var run))
                runs[placed.Key] = run = new List<Placed>();

            run.Add(placed);
        }

        foreach (var run in runs.Values)
        {
            run.Sort((a, b) => a.Along.CompareTo(b.Along));

            // Spelled out at both ends, where the longer text takes the room of this grid's own
            // short values next to it: a reader needs the two ends more than every value between.
            // An end too near a corner to hold it, or hemmed in by another grid's value, passes
            // the turn to the next one in.
            for (var i = 0; i < run.Count && !Rewrite(run[i], isFull: true, mayTakeRoom: true); i++)
            {
            }

            for (var i = run.Count - 1; i >= 0 && !Rewrite(run[i], isFull: true, mayTakeRoom: true); i--)
            {
            }

            // And wherever the high part differs from the value before: the short forms after it
            // are read against a different one.
            Placed? previous = null;

            foreach (var placed in run)
            {
                if (placed.IsRemoved)
                    continue;

                if (previous is not null && previous.HighPart != placed.HighPart)
                    Rewrite(placed, isFull: true, mayTakeRoom: true);

                previous = placed;
            }
        }

        // the values that gave up their room, last first so the indexes before them hold
        var removed = new List<int>();

        foreach (var placed in _placed)
        {
            if (placed.IsRemoved)
                removed.Add(placed.Index);
        }

        removed.Sort();

        for (var i = removed.Count - 1; i >= 0; i--)
            _labels.RemoveAt(removed[i]);
    }

    /// <summary>
    /// Writes a placed value in its other form. False when the longer text has no room, or the
    /// value is no longer written.
    /// </summary>
    private bool Rewrite(Placed placed, bool isFull, bool mayTakeRoom = false)
    {
        if (placed.IsRemoved)
            return false;

        var label = _labels[placed.Index];

        if (isFull == label.IsFull)
            return true;

        var text = placed.Text(isFull, placed.Position);

        if (string.IsNullOrEmpty(text))
            return false;

        if (text != label.Text && _frame.IsLaidOutInPixels)
        {
            var half = GetHalf(label.Side, text);

            var isHorizontal = label.Side == MapGridSide.Bottom || label.Side == MapGridSide.Top;

            var from = MapGridGeometry.ToWebMercator(_frame.View.XMin, _frame.View.YMin);
            var to = MapGridGeometry.ToWebMercator(_frame.View.XMax, _frame.View.YMax);

            // it must not hang off the end of its edge
            if (placed.Along - half < (isHorizontal ? from.X : from.Y) || placed.Along + half > (isHorizontal ? to.X : to.Y))
                return false;

            var gap = _options.LabelGap * (_frame.PixelSize ?? 1.0);

            if (mayTakeRoom)
            {
                var inTheWay = _frame.Room.GetNeighboursInTheWay(label.Side, placed.Along, half, gap);

                var own = new List<Placed>();

                foreach (var neighbour in inTheWay)
                {
                    var mine = _placed.Find(other => !other.IsRemoved && other.Side == label.Side && other.Along == neighbour.Along);

                    // another grid's value, or one of this grid's that is itself spelled out
                    if (mine is null || _labels[mine.Index].IsFull)
                        return false;

                    own.Add(mine);
                }

                foreach (var mine in own)
                {
                    _frame.Room.Release(mine.Side, mine.Along, GetHalf(mine.Side, _labels[mine.Index].Text));

                    mine.IsRemoved = true;
                }
            }

            if (!_frame.Room.TryResizeInBand(label.Side, placed.Along, GetHalf(label.Side, label.Text), half, gap))
                return false;
        }

        var principal = placed.PrincipalOf?.Invoke(isFull);

        _labels[placed.Index] = new MapGridLabel(
            text, label.Position, label.Axis, label.Side, label.Kind, isFull, label.Value, label.Zone,
            principal?.Length, principal?.Start ?? 0, principal?.Trailing ?? 0);

        return true;
    }

    /// <summary>Half the room a text takes along its edge, measured in pixels with the width it will really have.</summary>
    private double GetHalf(MapGridSide side, string label)
    {
        var isHorizontal = side == MapGridSide.Bottom || side == MapGridSide.Top;

        return (isHorizontal || _options.TurnSideValues ? label.Length * _options.LabelCharacterWidth : _options.LabelHeight) * (_frame.PixelSize ?? 1.0) / 2;
    }

    /// <summary>
    /// Whether a value can be written here without printing on one already there; if it can, the
    /// room is taken.
    /// </summary>
    private bool TryTakeRoom(MapGridSide side, Point geodetic, Point webMercator, string label)
    {
        // The room belongs to the frame, not to this grid: grids built together share it.
        if (!_frame.IsLaidOutInPixels)
            return _frame.Room.TryTakeAround(geodetic, _minSeparationX, _minSeparationY);

        var isHorizontal = side == MapGridSide.Bottom || side == MapGridSide.Top;

        var along = isHorizontal ? webMercator.X : webMercator.Y;

        return _frame.Room.TryTakeInBand(side, along, GetHalf(side, label), _options.LabelGap * (_frame.PixelSize ?? 1.0));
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
