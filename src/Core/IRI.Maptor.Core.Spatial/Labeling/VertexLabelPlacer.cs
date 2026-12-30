using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// Finds the place of short labels (numbers) beside the vertices of shapes in one picture: outward from the shape, and
/// off whatever was kept free. Pixels, Y downwards; it measures and draws nothing.
/// </summary>
/// <remarks>
/// Unlike <see cref="LabelPlacer"/>, which has fixed places around a point and may leave a label out, every label gets
/// a place here, and the side it goes to follows the shape: the two edges of a narrow strip have theirs on opposite sides.
/// </remarks>
public sealed class VertexLabelPlacer
{
    /// <summary>Turned from the outward direction, degrees, in the order tried.</summary>
    private static readonly double[] _turns = { 0, 20, -20, 40, -40, 60, -60, 85, -85 };

    /// <summary>Further from the vertex, in label heights, in the order tried.</summary>
    private static readonly double[] _nearSteps = { 0, 0.5, 1, 1.5 };

    /// <summary>With a leader line, when no place is free nearer.</summary>
    private static readonly double[] _farSteps = { 2, 3, 4, 5, 6 };

    /// <summary>A label further than this from its vertex has a leader, in label heights.</summary>
    private const double LeaderFrom = 1;

    private const double LeaderThickness = 4;

    private readonly BoundingBox _view;

    /// <summary>Texts and symbols: a label never lies on them while there is another place.</summary>
    private readonly LabelCollisionIndex _taken;

    /// <summary>Lines: a label may lie on them, but only when nowhere else is free.</summary>
    private readonly LabelCollisionIndex _outlines;

    /// <summary>What a leader does not cross: the texts and the other leaders. The vertices are looked at by themselves.</summary>
    private readonly LabelCollisionIndex _texts;

    /// <summary>A label should be this many times nearer to its own vertex than to any other, or it is read as the other's.</summary>
    private const double Nearer = 1.25;

    private readonly List<(Point Place, double Size)> _vertices = new();

    public VertexLabelPlacer(double viewWidth, double viewHeight)
    {
        _taken = new LabelCollisionIndex(viewWidth, viewHeight);
        _outlines = new LabelCollisionIndex(viewWidth, viewHeight);
        _texts = new LabelCollisionIndex(viewWidth, viewHeight);
        _view = new BoundingBox(0, 0, viewWidth, viewHeight);
    }

    /// <summary>Keeps labels off a text or symbol.</summary>
    public void Keep(BoundingBox box)
    {
        _taken.Add(box);
        _texts.Add(box);
    }

    /// <summary>Keeps labels off a vertex's symbol, and the other vertices' labels from being read as its own.</summary>
    public void KeepVertex(Point vertex, double size)
    {
        _vertices.Add((vertex, size));
        _taken.Add(new BoundingBox(vertex, size, size));
    }

    /// <summary>Keeps labels off a slanted text: a band of this thickness around the line between the two places.</summary>
    public void KeepBand(Point from, Point to, double thickness)
    {
        foreach (var box in Band(from, to, thickness))
            Keep(box);
    }

    /// <summary>Asks labels to stay off a line, when there is room elsewhere. The line should be cut to the picture first.</summary>
    public void AvoidLine(Point from, Point to, double thickness)
    {
        foreach (var box in Band(from, to, thickness))
            _outlines.Add(box);
    }

    /// <summary>Whether a slanted text would lie on no other text or symbol.</summary>
    public bool IsBandFree(Point from, Point to, double thickness)
    {
        foreach (var box in Band(from, to, thickness))
        {
            if (!_taken.IsFree(box))
                return false;
        }

        return true;
    }

    /// <summary>
    /// The middle of the label, whose room is then taken, and the leader line to draw when the label is away from its
    /// vertex or could be read as another's.
    /// </summary>
    /// <param name="outward">A direction of any length, as <see cref="Outward"/> gives it.</param>
    /// <param name="radius">Of the vertex's dot.</param>
    /// <param name="gap">Free room between the dot and the label.</param>
    public (Point Position, (Point Start, Point End)? Leader) Place(Point vertex, Point outward, double width, double height, double radius, double gap)
    {
        gap += radius;

        var place = Find(vertex, outward, width, height, gap, true, true)
            ?? Find(vertex, outward, width, height, gap, false, true)
            ?? FindFar(vertex, outward, width, height, radius, gap, true)
            ?? FindFar(vertex, outward, width, height, radius, gap, false)
            ?? Find(vertex, outward, width, height, gap, false, false)
            ?? Inside(Beside(vertex, outward, 0, width, height, gap), width, height);

        Keep(new BoundingBox(place, width, height));

        var reach = Math.Sqrt(SquaredDistance(vertex, place)) - Reach(vertex, place, width, height) - gap;
        var leader = reach >= LeaderFrom * height - 1e-6 || !IsNearest(vertex, place) ? CrowdedVertexLabels.Leader(vertex, place, width, height, radius) : null;

        if (leader is { } line)
            KeepBand(line.Start, line.End, LeaderThickness);

        return (place, leader);
    }

    /// <summary>The direction out of the ring at one of its vertices, of length 1; the ring may turn either way.</summary>
    public static Point Outward(IReadOnlyList<Point> ring, int index)
    {
        double area = 0;

        for (var i = 0; i < ring.Count; i++)
        {
            var next = ring[(i + 1) % ring.Count];

            area += (ring[i].X - ring[0].X) * (next.Y - ring[0].Y) - (next.X - ring[0].X) * (ring[i].Y - ring[0].Y);
        }

        var side = area < 0 ? -1 : 1;

        var arriving = Unit(ring[(index - 1 + ring.Count) % ring.Count], ring[index]);
        var leaving = Unit(ring[index], ring[(index + 1) % ring.Count]);

        // the two edges' own outward directions together
        double x = side * (arriving.Y + leaving.Y), y = -side * (arriving.X + leaving.X);
        var length = Math.Sqrt(x * x + y * y);

        // the edges go back on themselves: on past the tip
        return length > 1e-6 ? new Point(x / length, y / length) : arriving;
    }

    private Point? Find(Point vertex, Point outward, double width, double height, double gap, bool avoidLines, bool isNearest)
    {
        foreach (var step in _nearSteps)
        {
            foreach (var turn in _turns)
            {
                var place = Beside(vertex, outward, turn, width, height, gap + step * height);

                if (IsFree(place, width, height, avoidLines) && (!isNearest || IsNearest(vertex, place)))
                    return place;
            }
        }

        return null;
    }

    /// <summary>A place that a leader reaches without crossing a text, another leader or another vertex.</summary>
    private Point? FindFar(Point vertex, Point outward, double width, double height, double radius, double gap, bool avoidLines)
    {
        foreach (var step in _farSteps)
        {
            foreach (var turn in _turns)
            {
                var place = Beside(vertex, outward, turn, width, height, gap + step * height);

                if (IsFree(place, width, height, avoidLines)
                    && CrowdedVertexLabels.Leader(vertex, place, width, height, radius) is { } leader && IsLeaderFree(vertex, leader.Start, leader.End))
                    return place;
            }
        }

        return null;
    }

    private bool IsFree(Point place, double width, double height, bool avoidLines)
    {
        var box = new BoundingBox(place, width, height);

        return box.XMin >= _view.XMin && box.YMin >= _view.YMin && box.XMax <= _view.XMax && box.YMax <= _view.YMax
            && _taken.IsFree(box) && (!avoidLines || _outlines.IsFree(box));
    }

    private bool IsLeaderFree(Point vertex, Point start, Point end)
    {
        foreach (var box in Band(start, end, LeaderThickness))
        {
            if (!_texts.IsFree(box))
                return false;

            foreach (var (other, size) in _vertices)
            {
                if (SquaredDistance(other, vertex) > 1 && SquaredDistance(other, new Point((box.XMin + box.XMax) / 2, (box.YMin + box.YMax) / 2)) < size * size / 4)
                    return false;
            }
        }

        return true;
    }

    private bool IsNearest(Point vertex, Point place)
    {
        var own = SquaredDistance(vertex, place) * Nearer * Nearer;

        foreach (var (other, _) in _vertices)
        {
            // two shapes may share a vertex
            if (SquaredDistance(other, vertex) > 1 && SquaredDistance(other, place) < own)
                return false;
        }

        return true;
    }

    private static double SquaredDistance(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    private static Point Beside(Point vertex, Point outward, double turn, double width, double height, double gap)
    {
        var angle = Math.Atan2(outward.Y, outward.X) + turn * Math.PI / 180;
        double x = Math.Cos(angle), y = Math.Sin(angle);

        // the nearest side of the label's box is a gap away, whatever the direction
        var distance = gap + Reach(new Point(0, 0), new Point(x, y), width, height);

        return new Point(vertex.X + x * distance, vertex.Y + y * distance);
    }

    /// <summary>From the middle of a label's box to its side, towards the vertex.</summary>
    private static double Reach(Point vertex, Point place, double width, double height)
    {
        var direction = Unit(vertex, place);

        return Math.Min(
            Math.Abs(direction.X) > 1e-9 ? width / 2 / Math.Abs(direction.X) : double.MaxValue,
            Math.Abs(direction.Y) > 1e-9 ? height / 2 / Math.Abs(direction.Y) : double.MaxValue);
    }

    private Point Inside(Point place, double width, double height) => new(
        Math.Max(width / 2, Math.Min(_view.XMax - width / 2, place.X)),
        Math.Max(height / 2, Math.Min(_view.YMax - height / 2, place.Y)));

    private static IEnumerable<BoundingBox> Band(Point from, Point to, double thickness)
    {
        double x = to.X - from.X, y = to.Y - from.Y;
        var count = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(x * x + y * y) / (thickness / 2)));

        for (var i = 0; i <= count; i++)
            yield return new BoundingBox(new Point(from.X + x * i / count, from.Y + y * i / count), thickness, thickness);
    }

    private static Point Unit(Point from, Point to)
    {
        double x = to.X - from.X, y = to.Y - from.Y;
        var length = Math.Sqrt(x * x + y * y);

        return length > 0 ? new Point(x / length, y / length) : new Point(0, 0);
    }
}
