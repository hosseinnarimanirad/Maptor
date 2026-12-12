using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>A place on a line: the segment it is on (from point <c>Segment</c> to the next one) and the point itself.</summary>
public sealed class LinePlace<T> where T : IPoint, new()
{
    public LinePlace(int segment, T point)
    {
        Segment = segment;
        Point = point;
    }

    public int Segment { get; }

    public T Point { get; }
}

/// <summary>
/// Places on a line drawn in Web Mercator by their ground distance along it: the length of the line, how far along
/// it one of its segments starts, and the point at a distance from its first point. Lengths are the ground lengths
/// of <see cref="WebMercatorGround"/>, segment by segment, so they agree with the edge lengths a map shows. It only
/// measures: it does not change the line.
/// </summary>
public static class WebMercatorLinePosition
{
    /// <summary>The ground length of <paramref name="line"/>, in metres; 0 for fewer than two points.</summary>
    public static double Length<T>(IReadOnlyList<T> line) where T : IPoint, new()
        => line is null ? 0 : LengthTo(line, line.Count - 1);

    /// <summary>The ground length of <paramref name="line"/> from its first point to its point <paramref name="index"/>, in metres.</summary>
    public static double LengthTo<T>(IReadOnlyList<T> line, int index) where T : IPoint, new()
    {
        if (line is null)
            return 0;

        var result = 0.0;

        for (int i = 0; i < index && i + 1 < line.Count; i++)
            result += WebMercatorGround.Length(line[i], line[i + 1]);

        return result;
    }

    /// <summary>
    /// The place on <paramref name="line"/> whose ground distance from its first point, along the line, is
    /// <paramref name="metres"/>. Null when the line has fewer than two points or no length, or the distance is not
    /// a number, below zero or beyond the line's length. A distance that ends on a point of the line is on the
    /// segment that ends there (the first segment for zero).
    /// </summary>
    public static LinePlace<T>? At<T>(IReadOnlyList<T> line, double metres) where T : IPoint, new()
    {
        if (line is null || line.Count < 2 || double.IsNaN(metres) || metres < 0)
            return null;

        var passed = 0.0;

        for (int i = 0; i + 1 < line.Count; i++)
        {
            var length = WebMercatorGround.Length(line[i], line[i + 1]);

            var isLast = i + 2 == line.Count;

            // the tolerance is for the last segment only: a sum of lengths that misses the asked total by rounding
            if (metres <= passed + length || (isLast && metres <= passed + length + 1e-6))
            {
                if (!(length > 0))
                    continue;

                var along = Math.Min(metres - passed, length);

                if (along <= 0)
                    return new LinePlace<T>(i, new T { X = line[i].X, Y = line[i].Y });

                if (along >= length)
                    return new LinePlace<T>(i, new T { X = line[i + 1].X, Y = line[i + 1].Y });

                return new LinePlace<T>(i, WebMercatorGround.PointAt(line[i], line[i + 1].X - line[i].X, line[i + 1].Y - line[i].Y, along));
            }

            passed += length;
        }

        return null;
    }
}
