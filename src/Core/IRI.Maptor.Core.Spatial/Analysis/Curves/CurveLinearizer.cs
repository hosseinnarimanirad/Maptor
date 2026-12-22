using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Turns circular arcs into points, so that code which knows only straight segments can work on a curve. Its one
/// job is that conversion; it is the only place that decides how many points an arc gets.
/// <para>
/// The points lie on the arc, evenly spread, and no segment between them is farther from the arc than the
/// tolerance. The first and last point are the arc's own start and end, exactly; an arc and its reverse give the
/// same points, so two shapes sharing an arc still share an edge afterwards.
/// </para>
/// </summary>
public static class CurveLinearizer
{
    // an arc never gets fewer segments than one per third of a turn, so that a closed curve keeps an area
    private const double LargestStep = 2 * Math.PI / 3;

    /// <summary>The number of segments <paramref name="arc"/> gets under <paramref name="tolerance"/>.</summary>
    public static int GetSegmentCount(CircularArc arc, CurveTolerance tolerance)
    {
        if (!(tolerance.MaxDeviation > 0))
            throw new ArgumentException("The tolerance has no deviation; build it with its constructor.", nameof(tolerance));

        if (arc.IsStraight)
            return 1;

        double sweep = Math.Abs(arc.SweepAngle);

        // A segment that spans the angle a leaves the arc by radius * (1 - cos(a / 2)) = 2 * radius * sin²(a / 4).
        double ratio = Math.Min(1, tolerance.GetDeviation(arc.Radius) / (2 * arc.Radius));
        double step = Math.Min(LargestStep, 4 * Math.Asin(Math.Sqrt(ratio)));

        // a count that is whole but for rounding is not rounded up
        double count = Math.Ceiling(sweep / step - 1e-9);

        return (int)Math.Max(1, Math.Min(tolerance.MaxSegmentsPerArc, count));
    }

    /// <summary>The points of one arc, from its start to its end, both included.</summary>
    public static List<Point> Linearize(CircularArc arc, CurveTolerance tolerance)
    {
        int count = GetSegmentCount(arc, tolerance);

        var result = new List<Point>(count + 1) { arc.Start };

        AppendAfterStart(result, arc, count);

        return result;
    }

    /// <summary>
    /// The points of an arc string: start, middle, end, middle, end, ... (an odd number of points, at least three),
    /// each end being the start of the next arc. A point where two arcs meet is given once. Every point is new;
    /// Z and M, when the points have them, run evenly along each arc from its start to its middle point and on to
    /// its end, as PostGIS gives them.
    /// </summary>
    public static List<T> Linearize<T>(IReadOnlyList<T> arcStringPoints, CurveTolerance tolerance) where T : IPoint, new()
    {
        if (arcStringPoints is null)
            throw new ArgumentNullException(nameof(arcStringPoints));

        if (arcStringPoints.Count < 3 || arcStringPoints.Count % 2 == 0)
            throw new ArgumentException($"An arc string has an odd number of points, at least three; it has {arcStringPoints.Count}.", nameof(arcStringPoints));

        var result = new List<T> { Between(arcStringPoints[0], arcStringPoints[0], 0, arcStringPoints[0].X, arcStringPoints[0].Y) };
        var xy = new List<Point>();

        for (int i = 0; i + 2 < arcStringPoints.Count; i += 2)
        {
            T start = arcStringPoints[i], middle = arcStringPoints[i + 1], end = arcStringPoints[i + 2];

            var arc = CircularArc.FromThreePoints(start, middle, end);
            int count = GetSegmentCount(arc, tolerance);
            double middleAt = arc.MiddleFraction;

            xy.Clear();
            AppendAfterStart(xy, arc, count);

            for (int j = 1; j < count; j++)
            {
                double at = (double)j / count;

                result.Add(at <= middleAt || middleAt >= 1
                    ? Between(start, middle, middleAt > 0 ? at / middleAt : 1, xy[j - 1].X, xy[j - 1].Y)
                    : Between(middle, end, (at - middleAt) / (1 - middleAt), xy[j - 1].X, xy[j - 1].Y));
            }

            result.Add(Between(end, end, 0, end.X, end.Y));
        }

        return result;
    }

    // A new point at (x, y) with the Z and M found at the share "at" of the way from one point to another.
    internal static T Between<T>(T from, T to, double at, double x, double y) where T : IPoint, new()
    {
        var result = new T { X = x, Y = y };

        if (from is IHasZ fromZ && to is IHasZ toZ)
        {
            double z = fromZ.Z + (toZ.Z - fromZ.Z) * at;

            if (result is PointZ pointZ) pointZ.Z = z;
            else if (result is PointZM pointZM) pointZM.Z = z;
        }

        if (from is IHasM fromM && to is IHasM toM)
        {
            double m = fromM.M + (toM.M - fromM.M) * at;

            if (result is PointM pointM) pointM.M = m;
            else if (result is PointZM pointZM) pointZM.M = m;
        }

        return result;
    }

    private static void AppendAfterStart(List<Point> result, CircularArc arc, int count)
    {
        // Each half is measured from its own end of the arc, and the point half-way from both, so the reversed
        // arc gives these same points.
        var reversed = arc.Reverse();

        for (int i = 1; i < count; i++)
        {
            if (2 * i < count)
            {
                result.Add(arc.PointAt((double)i / count));
            }
            else if (2 * i > count)
            {
                result.Add(reversed.PointAt((double)(count - i) / count));
            }
            else
            {
                Point forward = arc.PointAt(0.5), backward = reversed.PointAt(0.5);

                result.Add(new Point((forward.X + backward.X) / 2, (forward.Y + backward.Y) / 2));
            }
        }

        result.Add(arc.End);
    }
}
