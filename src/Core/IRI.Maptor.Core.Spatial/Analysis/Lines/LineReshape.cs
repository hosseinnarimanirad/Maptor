using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Gives a line a new way between two places: a new way drawn from the line back to the line takes the place of the
/// stretch between where it starts and where it ends. A new way that touches the line at one end only takes the
/// place of the shorter side from there (the rest of the line is kept). It only works out the result.
/// <para>
/// Coordinates are taken as flat (a projected SRS such as Web Mercator), as the line is drawn; the tolerance, how
/// far an end of the new way may be from the line to count as on it, is in coordinate units. The line keeps its
/// direction, and its other points keep their coordinates.
/// </para>
/// </summary>
public static class LineReshape
{
    /// <summary>
    /// The line with its new way; null when neither end of <paramref name="newWay"/> is on <paramref name="line"/>,
    /// both are at one place of it, or either has fewer than two points.
    /// </summary>
    public static List<T>? Reshape<T>(IReadOnlyList<T> line, IReadOnlyList<T> newWay, double tolerance) where T : IPoint, new()
    {
        if (line is null || newWay is null || line.Count < 2 || newWay.Count < 2)
            return null;

        var way = PathPlaces.WithoutRepeats(newWay, tolerance);

        if (way.Count < 2)
            return null;

        var start = PathPlaces.Nearest(line, false, way[0].X, way[0].Y);
        var end = PathPlaces.Nearest(line, false, way[way.Count - 1].X, way[way.Count - 1].Y);

        var startOn = start.Distance <= tolerance;
        var endOn = end.Distance <= tolerance;

        if (startOn && endOn)
        {
            if (Math.Abs(start.Measure - end.Measure) < 1e-12)
                return null;

            // drawn against the line: turned round, so the line keeps its direction
            if (start.Measure > end.Measure)
            {
                way.Reverse();
                (start, end) = (end, start);
            }

            return PathPlaces.WithoutRepeats(Before(line, start).Concat(way).Concat(After(line, end)), tolerance);
        }

        if (!startOn && !endOn)
            return null;

        // one end on the line: the new way is the line's new end on the shorter side
        if (!startOn)
        {
            way.Reverse();
            start = end;
        }

        var before = Before(line, start).ToList();
        var after = After(line, start).ToList();

        var lengthBefore = PathPlaces.Length(before) + PathPlaces.Distance(before[before.Count - 1], way[0]);
        var lengthAfter = PathPlaces.Length(after) + PathPlaces.Distance(way[0], after[0]);

        var result = lengthAfter <= lengthBefore
            ? before.Concat(way)
            : Enumerable.Reverse(way).Concat(after);

        return PathPlaces.WithoutRepeats(result, tolerance);
    }

    /// <summary>The points of the line before the place (the place itself left out).</summary>
    private static IEnumerable<T> Before<T>(IReadOnlyList<T> line, PathPlace place) where T : IPoint
    {
        for (int i = 0; i <= place.Segment; i++)
            yield return line[i];
    }

    /// <summary>The points of the line after the place.</summary>
    private static IEnumerable<T> After<T>(IReadOnlyList<T> line, PathPlace place) where T : IPoint
    {
        for (int i = place.Segment + 1; i < line.Count; i++)
            yield return line[i];
    }
}
