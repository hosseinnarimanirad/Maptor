using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>An open line cut in two at one place: both pieces have that place as an end.</summary>
public sealed class LineSplitResult<T> where T : IPoint, new()
{
    public LineSplitResult(IReadOnlyList<T> first, IReadOnlyList<T> second)
    {
        First = first;
        Second = second;
    }

    /// <summary>From the line's first point to the place of the cut.</summary>
    public IReadOnlyList<T> First { get; }

    /// <summary>From the place of the cut to the line's last point.</summary>
    public IReadOnlyList<T> Second { get; }
}

/// <summary>
/// Cuts an open line in two, at one of its points or at a place on one of its segments. It only works the two
/// pieces out (as copies of the points): it does not change the line. A cut at an end of the line is none, as one
/// piece would have no length.
/// </summary>
public static class LineSplit
{
    /// <summary>
    /// The two pieces of <paramref name="line"/> cut at its point <paramref name="index"/>; null for the first or the
    /// last point, or an index that is not in the line.
    /// </summary>
    public static LineSplitResult<T>? AtVertex<T>(IReadOnlyList<T> line, int index) where T : IPoint, new()
    {
        if (line is null || index <= 0 || index >= line.Count - 1)
            return null;

        var first = new List<T>(index + 1);
        var second = new List<T>(line.Count - index);

        for (int i = 0; i <= index; i++)
            first.Add(Copy(line[i]));

        for (int i = index; i < line.Count; i++)
            second.Add(Copy(line[i]));

        return new LineSplitResult<T>(first, second);
    }

    /// <summary>
    /// The two pieces of <paramref name="line"/> cut at <paramref name="at"/>, a place on its segment
    /// <paramref name="segment"/> (from point <c>segment</c> to the next one). A place within
    /// <paramref name="tolerance"/> of an end of that segment is that point itself (<see cref="AtVertex{T}"/>): null
    /// then when it is an end of the line. Null too for a segment that is not in the line.
    /// </summary>
    public static LineSplitResult<T>? AtPoint<T>(IReadOnlyList<T> line, int segment, T at, double tolerance) where T : IPoint, new()
    {
        if (line is null || at is null || segment < 0 || segment > line.Count - 2 || double.IsNaN(at.X) || double.IsNaN(at.Y))
            return null;

        if (Distance(line[segment], at) <= tolerance)
            return AtVertex(line, segment);

        if (Distance(line[segment + 1], at) <= tolerance)
            return AtVertex(line, segment + 1);

        var first = new List<T>(segment + 2);
        var second = new List<T>(line.Count - segment);

        for (int i = 0; i <= segment; i++)
            first.Add(Copy(line[i]));

        first.Add(Copy(at));

        second.Add(Copy(at));

        for (int i = segment + 1; i < line.Count; i++)
            second.Add(Copy(line[i]));

        return new LineSplitResult<T>(first, second);
    }

    private static T Copy<T>(T point) where T : IPoint, new() => new T { X = point.X, Y = point.Y };

    private static double Distance<T>(T a, T b) where T : IPoint
        => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
