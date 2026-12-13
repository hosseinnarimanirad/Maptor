using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>A place on a line or ring: on segment <see cref="Segment"/> (from that point to the next), at fraction <see cref="T"/>.</summary>
internal readonly struct PathPlace
{
    public PathPlace(int segment, double t, double distance)
    {
        Segment = segment;
        T = t;
        Distance = distance;
    }

    public int Segment { get; }

    public double T { get; }

    /// <summary>How far the point asked about is from the place.</summary>
    public double Distance { get; }

    /// <summary>The place as one number along the path: the segment plus the fraction.</summary>
    public double Measure => Segment + T;
}

/// <summary>Where a point is on a line or a ring (flat coordinates), shared by the reshape tools.</summary>
internal static class PathPlaces
{
    /// <summary>The nearest place on <paramref name="points"/> to (x, y); a ring has its closing segment too.</summary>
    public static PathPlace Nearest<T>(IReadOnlyList<T> points, bool isRing, double x, double y) where T : IPoint
    {
        var best = new PathPlace(0, 0, double.MaxValue);

        var segments = isRing ? points.Count : points.Count - 1;

        for (int i = 0; i < segments; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];

            var dx = q.X - p.X;
            var dy = q.Y - p.Y;
            var lengthSquared = dx * dx + dy * dy;

            var t = lengthSquared <= 0 ? 0 : Math.Max(0, Math.Min(1, ((x - p.X) * dx + (y - p.Y) * dy) / lengthSquared));

            var fx = p.X + t * dx - x;
            var fy = p.Y + t * dy - y;

            var distance = Math.Sqrt(fx * fx + fy * fy);

            if (distance < best.Distance)
                best = new PathPlace(i, t, distance);
        }

        return best;
    }

    public static double Length<T>(IReadOnlyList<T> points) where T : IPoint
    {
        var sum = 0.0;

        for (int i = 1; i < points.Count; i++)
            sum += Distance(points[i - 1], points[i]);

        return sum;
    }

    public static double Distance<T>(T p, T q) where T : IPoint
        => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

    /// <summary>The points with one of each run of points closer than <paramref name="tolerance"/> left.</summary>
    public static List<T> WithoutRepeats<T>(IEnumerable<T> points, double tolerance) where T : IPoint
    {
        var result = new List<T>();

        foreach (var point in points)
        {
            if (result.Count == 0 || Distance(result[result.Count - 1], point) > tolerance)
                result.Add(point);
        }

        return result;
    }

    /// <summary>Twice the signed area of a ring (positive counterclockwise).</summary>
    public static double SignedArea<T>(IReadOnlyList<T> ring) where T : IPoint
    {
        var sum = 0.0;

        for (int i = 0; i < ring.Count; i++)
        {
            var p = ring[i];
            var q = ring[(i + 1) % ring.Count];

            sum += p.X * q.Y - q.X * p.Y;
        }

        return sum / 2;
    }

    /// <summary>True when two segments of the ring that are not neighbours cross or touch.</summary>
    public static bool CrossesItself<T>(IReadOnlyList<T> ring) where T : IPoint
    {
        var n = ring.Count;

        for (int i = 0; i < n; i++)
        {
            for (int j = i + 2; j < n; j++)
            {
                // the last segment and the first are neighbours
                if (i == 0 && j == n - 1)
                    continue;

                if (SegmentCrossings.Intersect(ring[i], ring[(i + 1) % n], ring[j], ring[(j + 1) % n], out _, out _))
                    return true;
            }
        }

        return false;
    }
}
