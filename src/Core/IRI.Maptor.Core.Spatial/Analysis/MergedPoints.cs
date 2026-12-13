using System;
using System.Collections.Generic;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Points numbered as they come, where a point within the tolerance of one already given gets that one's number:
/// the nodes of a planar graph built from edges whose ends do not meet exactly (<see cref="PolygonCut"/>,
/// <see cref="EdgeTrace{T}"/>). A grid of tolerance-sized cells keeps each lookup to the nine cells around the point.
/// </summary>
internal sealed class MergedPoints
{
    private readonly double _tolerance;

    private readonly Dictionary<(long, long), List<int>> _cells = new();

    /// <param name="tolerance">Above zero; callers check it.</param>
    public MergedPoints(double tolerance) => _tolerance = tolerance;

    /// <summary>Every point kept, by number: the first point given for each number.</summary>
    public List<(double X, double Y)> Points { get; } = new();

    /// <summary>The number of <paramref name="point"/>: that of a point already kept within the tolerance, else a new one.</summary>
    public int Node((double X, double Y) point)
    {
        var found = Find(point);

        if (found >= 0)
            return found;

        Points.Add(point);

        var cell = Cell(point);

        if (!_cells.TryGetValue(cell, out var nodes))
            _cells[cell] = nodes = new List<int>();

        nodes.Add(Points.Count - 1);

        return Points.Count - 1;
    }

    /// <summary>The number of a point kept within the tolerance of <paramref name="point"/>, or -1; keeps nothing.</summary>
    public int Find((double X, double Y) point)
    {
        var (cx, cy) = Cell(point);

        for (long x = cx - 1; x <= cx + 1; x++)
        {
            for (long y = cy - 1; y <= cy + 1; y++)
            {
                if (!_cells.TryGetValue((x, y), out var nodes))
                    continue;

                foreach (var node in nodes)
                {
                    var p = Points[node];

                    if ((p.X - point.X) * (p.X - point.X) + (p.Y - point.Y) * (p.Y - point.Y) <= _tolerance * _tolerance)
                        return node;
                }
            }
        }

        return -1;
    }

    private (long, long) Cell((double X, double Y) point) => ((long)Math.Floor(point.X / _tolerance), (long)Math.Floor(point.Y / _tolerance));
}
