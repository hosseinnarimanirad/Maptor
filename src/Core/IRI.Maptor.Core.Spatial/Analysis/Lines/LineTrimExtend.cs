using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>An end of a line made longer, straight on, until it meets an edge.</summary>
public sealed class LineExtension<T> where T : IPoint, new()
{
    public LineExtension(T from, T to, bool atStart)
    {
        From = from;
        To = to;
        AtStart = atStart;
    }

    /// <summary>Where the end is now.</summary>
    public T From { get; }

    /// <summary>Where the end goes: on the edge it meets first.</summary>
    public T To { get; }

    /// <summary>True for the first point of the line, false for its last.</summary>
    public bool AtStart { get; }
}

/// <summary>A line cut back to where it crosses an edge: the piece from the crossing to one end is taken away.</summary>
public sealed class LineTrim<T> where T : IPoint, new()
{
    public LineTrim(IReadOnlyList<T> kept, IReadOnlyList<T> removed, bool atStart)
    {
        Kept = kept;
        Removed = removed;
        AtStart = atStart;
    }

    /// <summary>The points of the line after the cut; its new end is the crossing.</summary>
    public IReadOnlyList<T> Kept { get; }

    /// <summary>The piece taken away, from the crossing to the old end, in the order of the line.</summary>
    public IReadOnlyList<T> Removed { get; }

    /// <summary>True when the piece at the start of the line is taken away, false for the piece at its end.</summary>
    public bool AtStart { get; }
}

/// <summary>
/// Makes an open line longer to the first edge it meets, or cuts it back to an edge it crosses. It only works out
/// the result from the line and the edges it is given: it does not look for edges and does not change the line.
/// <para>
/// Coordinates are taken as flat (a projected SRS such as Web Mercator), as the line is drawn; distances are in
/// coordinate units. An edge lying along the line is never a place to stop (<see cref="SegmentCrossings.Intersect"/>).
/// </para>
/// </summary>
public static class LineTrimExtend
{
    /// <summary>
    /// The end of <paramref name="line"/> carried straight on, in the direction of its last segment, to the nearest
    /// of <paramref name="edges"/> it meets within <paramref name="maxDistance"/>. Null when it meets none, or the
    /// line has no direction at that end (its last two points are at one place).
    /// </summary>
    /// <param name="atStart">True to make the line longer before its first point, false after its last.</param>
    /// <param name="tolerance">An edge nearer to the end than this is where the end already is: the next one is looked for.</param>
    public static LineExtension<T>? Extend<T>(IReadOnlyList<T> line, bool atStart, IEnumerable<(T A, T B)> edges, double maxDistance, double tolerance)
        where T : IPoint, new()
    {
        if (line is null || line.Count < 2 || edges is null || !(maxDistance > 0) || double.IsInfinity(maxDistance))
            return null;

        var tip = line[atStart ? 0 : line.Count - 1];
        var neighbour = line[atStart ? 1 : line.Count - 2];

        var dx = tip.X - neighbour.X;
        var dy = tip.Y - neighbour.Y;

        var length = Math.Sqrt(dx * dx + dy * dy);

        if (!(length > 0) || double.IsInfinity(length))
            return null;

        dx /= length;
        dy /= length;

        var far = new T { X = tip.X + dx * maxDistance, Y = tip.Y + dy * maxDistance };

        var best = double.PositiveInfinity;

        foreach (var (a, b) in edges)
        {
            if (!SegmentCrossings.Intersect(tip, far, a, b, out var t, out _))
                continue;

            var distance = t * maxDistance;

            if (distance <= tolerance || distance >= best)
                continue;

            best = distance;
        }

        if (double.IsInfinity(best))
            return null;

        return new LineExtension<T>(Copy(tip), new T { X = tip.X + dx * best, Y = tip.Y + dy * best }, atStart);
    }

    /// <summary>
    /// <paramref name="line"/> without the piece that the place at <paramref name="fraction"/> of its segment
    /// <paramref name="segment"/> is on, when that piece runs from a crossing with one of <paramref name="edges"/> to
    /// an end of the line. Null when the line crosses no edge, or the place is between two crossings (cutting there
    /// would leave two lines).
    /// </summary>
    /// <param name="segment">The segment from point <c>segment</c> to the next one.</param>
    /// <param name="fraction">How far along that segment the place is, 0 to 1.</param>
    /// <param name="tolerance">A crossing nearer than this to an end of the line is the line ending on that edge, not a crossing.</param>
    public static LineTrim<T>? Trim<T>(IReadOnlyList<T> line, int segment, double fraction, IEnumerable<(T A, T B)> edges, double tolerance)
        where T : IPoint, new()
    {
        if (line is null || line.Count < 2 || edges is null || segment < 0 || segment > line.Count - 2 || double.IsNaN(fraction))
            return null;

        var place = segment + Math.Max(0, Math.Min(1, fraction));

        var edgeList = edges as IReadOnlyList<(T A, T B)> ?? edges.ToList();

        var lastSegment = line.Count - 2;

        // the nearest crossing on each side of the place, by its position along the line (segment + fraction)
        (double Position, T Point)? before = null;
        (double Position, T Point)? after = null;

        for (int s = 0; s <= lastSegment; s++)
        {
            var a = line[s];
            var b = line[s + 1];

            foreach (var edge in edgeList)
            {
                if (!SegmentCrossings.Intersect(a, b, edge.A, edge.B, out var t, out _))
                    continue;

                var point = new T { X = a.X + t * (b.X - a.X), Y = a.Y + t * (b.Y - a.Y) };

                // the line starts or ends on this edge: nothing sticks out there
                if ((s == 0 && Distance(point, line[0]) <= tolerance) || (s == lastSegment && Distance(point, line[line.Count - 1]) <= tolerance))
                    continue;

                var position = s + t;

                if (position < place)
                {
                    if (before is null || position > before.Value.Position)
                        before = (position, point);
                }
                else if (after is null || position < after.Value.Position)
                {
                    after = (position, point);
                }
            }
        }

        // no crossing at all, or one on each side: the piece does not run to an end
        if ((before is null) == (after is null))
            return null;

        var atStart = after is not null;

        var crossing = atStart ? after!.Value : before!.Value;

        // the segment the crossing is on; a crossing on a vertex counts as the start of the segment after it
        var k = Math.Min((int)Math.Floor(crossing.Position), lastSegment);

        var kept = new List<T>();
        var removed = new List<T>();

        if (atStart)
        {
            for (int i = 0; i <= k; i++)
                removed.Add(Copy(line[i]));

            // on a vertex itself the crossing is that vertex: once in each list
            if (Distance(crossing.Point, line[k]) > tolerance)
                removed.Add(Copy(crossing.Point));

            if (Distance(crossing.Point, line[k + 1]) > tolerance)
                kept.Add(Copy(crossing.Point));

            for (int i = k + 1; i < line.Count; i++)
                kept.Add(Copy(line[i]));
        }
        else
        {
            for (int i = 0; i <= k; i++)
                kept.Add(Copy(line[i]));

            // on a vertex itself the crossing is that vertex: once in each list
            if (Distance(crossing.Point, line[k]) > tolerance)
                kept.Add(Copy(crossing.Point));

            if (Distance(crossing.Point, line[k + 1]) > tolerance)
                removed.Add(Copy(crossing.Point));

            for (int i = k + 1; i < line.Count; i++)
                removed.Add(Copy(line[i]));
        }

        if (kept.Count < 2)
            return null;

        return new LineTrim<T>(kept, removed, atStart);
    }

    private static T Copy<T>(T point) where T : IPoint, new() => new T { X = point.X, Y = point.Y };

    private static double Distance<T>(T a, T b) where T : IPoint
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;

        return Math.Sqrt(dx * dx + dy * dy);
    }
}
