using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// For vertices too close together for each to have its label beside it: which ones these are, and the leader line that
/// ties a label placed further away to its vertex. Any unit, Y up or down.
/// </summary>
public static class CrowdedVertexLabels
{
    /// <summary>
    /// Runs of consecutive vertices (two or more) each closer to the next than a label and two dots take: their
    /// labels cannot all sit beside their dots.
    /// </summary>
    /// <param name="height">The labels' height.</param>
    /// <param name="radius">The vertex dots' radius.</param>
    /// <param name="withWholeRing">A ring crowded all round is one run from its first vertex; otherwise it has none.</param>
    public static List<List<int>> Runs(IReadOnlyList<Point> ring, double height, double radius, double widestLabel, bool withWholeRing = false)
    {
        int count = ring.Count;

        double reach = 2 * radius + Math.Max(widestLabel, height) * 1.2;

        // link[i]: vertex i and vertex i + 1 are crowded
        var link = Enumerable.Range(0, count).Select(i => Distance(ring[i], ring[(i + 1) % count]) < reach).ToArray();

        var runs = new List<List<int>>();

        if (!link.Any(l => l))
            return runs;

        if (link.All(l => l))
        {
            if (withWholeRing)
                runs.Add(Enumerable.Range(0, count).ToList());

            return runs;
        }

        // start right after a gap so no run is split by the ring's seam
        int start = Enumerable.Range(0, count).First(i => !link[(i - 1 + count) % count]);

        var current = new List<int>();

        for (int k = 0; k < count; k++)
        {
            int i = (start + k) % count;

            current.Add(i);

            if (!link[i])
            {
                if (current.Count >= 2)
                    runs.Add(current);

                current = new List<int>();
            }
        }

        return runs;
    }

    /// <summary>
    /// The leader from the edge of the vertex's dot to just short of the label's box; null when the box is so near the
    /// dot that there is no line to draw.
    /// </summary>
    /// <param name="position">The middle of the label.</param>
    public static (Point Start, Point End)? Leader(Point vertex, Point position, double width, double height, double radius)
    {
        double ux = position.X - vertex.X, uy = position.Y - vertex.Y;
        double length = Math.Sqrt(ux * ux + uy * uy);

        if (!(length > 0))
            return null;

        ux /= length;
        uy /= length;

        // where the line from the box's centre towards the dot leaves the box
        double exit = Math.Min(Math.Abs(ux) > 1e-9 ? width / 2 / Math.Abs(ux) : double.MaxValue, Math.Abs(uy) > 1e-9 ? height / 2 / Math.Abs(uy) : double.MaxValue);

        double startAt = radius * 1.3;
        double endAt = length - exit - height * 0.2;

        if (endAt - startAt < height * 0.3)
            return null;

        return (new Point(vertex.X + ux * startAt, vertex.Y + uy * startAt), new Point(vertex.X + ux * endAt, vertex.Y + uy * endAt));
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
}
