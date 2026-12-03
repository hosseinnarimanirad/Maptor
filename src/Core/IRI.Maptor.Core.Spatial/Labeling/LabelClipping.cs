using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>A position in screen pixels, for the label geometry code: a struct, so clipping allocates no points.</summary>
internal readonly struct ScreenPoint
{
    public readonly double X;

    public readonly double Y;

    public ScreenPoint(double x, double y)
    {
        X = x;
        Y = y;
    }
}

/// <summary>
/// Cuts a ring or a line to the visible rectangle, so a label is placed on the part of a feature
/// that can be seen. Nothing else.
/// </summary>
internal static class LabelClipping
{
    /// <summary>
    /// The part of <paramref name="ring"/> (not closed: the first point is not repeated) inside
    /// <paramref name="view"/>, as a ring that is not closed either; fewer than 3 points when
    /// nothing of it is inside. Sutherland-Hodgman: a concave ring cut in two pieces comes back
    /// as one ring joined along the view's edge, which is harmless here (the edge is the end of
    /// what can be seen anyway).
    /// </summary>
    public static List<ScreenPoint> ClipRing(List<Point> ring, BoundingBox view)
    {
        var result = new List<ScreenPoint>(ring.Count);

        foreach (var point in ring)
            result.Add(new ScreenPoint(point.X, point.Y));

        if (IsInside(ring, view))
            return result;

        result = ClipEdge(result, p => p.X >= view.XMin, (a, b) => AtX(a, b, view.XMin));
        result = ClipEdge(result, p => p.X <= view.XMax, (a, b) => AtX(a, b, view.XMax));
        result = ClipEdge(result, p => p.Y >= view.YMin, (a, b) => AtY(a, b, view.YMin));
        result = ClipEdge(result, p => p.Y <= view.YMax, (a, b) => AtY(a, b, view.YMax));

        return result;
    }

    /// <summary>
    /// The pieces of <paramref name="line"/> inside <paramref name="view"/>, added to
    /// <paramref name="pieces"/>: a line that leaves the view and comes back is two pieces.
    /// </summary>
    public static void ClipLine(List<Point> line, BoundingBox view, List<List<ScreenPoint>> pieces)
    {
        List<ScreenPoint>? current = null;

        for (var i = 0; i + 1 < line.Count; i++)
        {
            var start = new ScreenPoint(line[i].X, line[i].Y);
            var end = new ScreenPoint(line[i + 1].X, line[i + 1].Y);

            if (!ClipSegment(ref start, ref end, view, out var startCut, out var endCut))
            {
                current = null;

                continue;
            }

            // a segment that starts where the previous one ended inside the view continues its piece
            if (current is null || startCut)
            {
                current = new List<ScreenPoint> { start };

                pieces.Add(current);
            }

            current.Add(end);

            if (endCut)
                current = null;
        }
    }

    public static bool IsInside(List<Point> points, BoundingBox view)
    {
        foreach (var point in points)
        {
            if (point.X < view.XMin || point.X > view.XMax || point.Y < view.YMin || point.Y > view.YMax)
                return false;
        }

        return true;
    }

    // Liang-Barsky: the segment cut to the view; false when nothing of it is inside
    private static bool ClipSegment(ref ScreenPoint start, ref ScreenPoint end, BoundingBox view, out bool startCut, out bool endCut)
    {
        startCut = false;
        endCut = false;

        var dx = end.X - start.X;
        var dy = end.Y - start.Y;

        double t0 = 0, t1 = 1;

        if (!Limit(-dx, start.X - view.XMin, ref t0, ref t1) ||
            !Limit(dx, view.XMax - start.X, ref t0, ref t1) ||
            !Limit(-dy, start.Y - view.YMin, ref t0, ref t1) ||
            !Limit(dy, view.YMax - start.Y, ref t0, ref t1))
        {
            return false;
        }

        var x = start.X;
        var y = start.Y;

        if (t1 < 1)
        {
            end = new ScreenPoint(x + t1 * dx, y + t1 * dy);
            endCut = true;
        }

        if (t0 > 0)
        {
            start = new ScreenPoint(x + t0 * dx, y + t0 * dy);
            startCut = true;
        }

        return true;
    }

    private static bool Limit(double p, double q, ref double t0, ref double t1)
    {
        if (p == 0)
            return q >= 0;

        var t = q / p;

        if (p < 0)
        {
            if (t > t1)
                return false;

            if (t > t0)
                t0 = t;
        }
        else
        {
            if (t < t0)
                return false;

            if (t < t1)
                t1 = t;
        }

        return true;
    }

    private static List<ScreenPoint> ClipEdge(List<ScreenPoint> ring, Func<ScreenPoint, bool> inside, Func<ScreenPoint, ScreenPoint, ScreenPoint> cut)
    {
        var result = new List<ScreenPoint>(ring.Count + 4);

        if (ring.Count == 0)
            return result;

        var previous = ring[ring.Count - 1];

        var previousInside = inside(previous);

        foreach (var current in ring)
        {
            var currentInside = inside(current);

            if (currentInside != previousInside)
                result.Add(cut(previous, current));

            if (currentInside)
                result.Add(current);

            previous = current;
            previousInside = currentInside;
        }

        return result;
    }

    private static ScreenPoint AtX(ScreenPoint a, ScreenPoint b, double x)
        => new ScreenPoint(x, a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X));

    private static ScreenPoint AtY(ScreenPoint a, ScreenPoint b, double y)
        => new ScreenPoint(a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y), y);
}
