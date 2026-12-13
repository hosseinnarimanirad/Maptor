using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Lines joined end to end by <see cref="LineMerge"/>: the fewest lines the given ones make, and which of the given
/// lines went into each.
/// </summary>
public sealed class LineMergeResult<T> where T : IPoint, new()
{
    public LineMergeResult(IReadOnlyList<IReadOnlyList<T>> lines, IReadOnlyList<IReadOnlyList<int>> sources)
    {
        Lines = lines;
        Sources = sources;
    }

    /// <summary>
    /// The joined lines. The first holds the first given line, in its own direction; the others follow in the order
    /// of the first given line each holds. A line that comes back to where it started repeats its first point last.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<T>> Lines { get; }

    /// <summary>For each joined line, the indexes of the given lines it is made of, in the order they follow each other.</summary>
    public IReadOnlyList<IReadOnlyList<int>> Sources { get; }

    /// <summary>All the given lines became one line.</summary>
    public bool IsConnected => Lines.Count == 1;
}

/// <summary>
/// Joins lines whose ends meet: an end is joined to another only when both are at exactly the same place and no
/// third end is there (a junction of three or more lines is left as it is). A line is turned round where its
/// direction does not follow on. It only works the result out (as copies of the points): the given lines do not
/// change. Lines that touch nothing stay lines of their own, so the result is one line or the parts of a
/// multi-line.
/// </summary>
public static class LineMerge
{
    /// <summary>
    /// The lines <paramref name="lines"/> make when joined at their ends; null when there is nothing to join from
    /// (no line with two points or more). Lines with fewer than two points are left out and are in no
    /// <see cref="LineMergeResult{T}.Sources"/>.
    /// </summary>
    public static LineMergeResult<T>? Join<T>(IReadOnlyList<IReadOnlyList<T>> lines) where T : IPoint, new()
    {
        if (lines is null)
            return null;

        var usable = new List<int>();

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] is { Count: >= 2 })
                usable.Add(i);
        }

        if (usable.Count == 0)
            return null;

        // the ends at each place: (line, is its start)
        var ends = new Dictionary<(double, double), List<(int Line, bool IsStart)>>();

        foreach (var i in usable)
        {
            AddEnd(ends, Key(lines[i][0]), i, true);
            AddEnd(ends, Key(lines[i][lines[i].Count - 1]), i, false);
        }

        var used = new HashSet<int>();

        var joined = new List<IReadOnlyList<T>>();
        var sources = new List<IReadOnlyList<int>>();

        foreach (var first in usable)
        {
            if (!used.Add(first))
                continue;

            var points = new LinkedList<T>(lines[first].Select(Copy));
            var order = new LinkedList<int>();

            order.AddLast(first);

            // on from the end, then back from the start
            Grow(lines, ends, used, points, order, atEnd: true);
            Grow(lines, ends, used, points, order, atEnd: false);

            joined.Add(points.ToList());
            sources.Add(order.ToList());
        }

        return new LineMergeResult<T>(joined, sources);
    }

    // Adds to one end of the chain while the place of that end has exactly one other end, of a line not used yet.
    private static void Grow<T>(
        IReadOnlyList<IReadOnlyList<T>> lines,
        Dictionary<(double, double), List<(int Line, bool IsStart)>> ends,
        HashSet<int> used,
        LinkedList<T> points,
        LinkedList<int> order,
        bool atEnd) where T : IPoint, new()
    {
        while (true)
        {
            var place = Key(atEnd ? points.Last!.Value : points.First!.Value);

            var here = ends[place];

            // the chain's own end is one of the two; a junction of three or more is not joined through
            if (here.Count != 2)
                return;

            var lastLine = atEnd ? order.Last!.Value : order.First!.Value;

            // the other end at this place (the line last added has the chain's end here); a line already in the chain
            // means the chain came round to its start, or a line closed on itself
            var other = here[0].Line == lastLine ? here[1] : here[0];

            if (used.Contains(other.Line))
                return;

            used.Add(other.Line);

            var next = lines[other.Line];

            // walk the next line away from the place it is joined at
            var forward = other.IsStart;

            for (int k = 1; k < next.Count; k++)
            {
                var point = Copy(forward ? next[k] : next[next.Count - 1 - k]);

                if (atEnd)
                    points.AddLast(point);
                else
                    points.AddFirst(point);
            }

            if (atEnd)
                order.AddLast(other.Line);
            else
                order.AddFirst(other.Line);
        }
    }

    private static void AddEnd(Dictionary<(double, double), List<(int, bool)>> ends, (double, double) place, int line, bool isStart)
    {
        if (!ends.TryGetValue(place, out var list))
            ends[place] = list = new List<(int, bool)>(2);

        list.Add((line, isStart));
    }

    // exactly the same place; -0 and 0 are one place
    private static (double, double) Key(IPoint point) => (point.X + 0.0, point.Y + 0.0);

    private static T Copy<T>(T point) where T : IPoint, new() => new() { X = point.X, Y = point.Y };
}
