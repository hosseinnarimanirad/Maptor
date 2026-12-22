using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Turns circular arcs into points, so that code which knows only straight segments can work on a curve. Its one
/// job is that conversion; it is the only place that decides how many points an arc gets. The two other curves a
/// reader may meet, a cubic Bézier and an elliptic arc, are turned into points here too, under the same tolerance;
/// they are never kept as curves.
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

    /// <summary>
    /// The points of a cubic Bézier curve, from its start to its end, both included and exact. No segment is
    /// farther from the curve than the tolerance, which takes half the length of the control polygon for the
    /// radius. A curve and its reverse give the same points.
    /// </summary>
    public static List<Point> LinearizeBezier(Point start, Point control1, Point control2, Point end, CurveTolerance tolerance)
    {
        // A chord over a step h of the parameter leaves the curve by at most h² / 8 of its largest second
        // derivative, which is 6 times the larger second difference of the control points.
        double bend = Math.Max(
            Hypot(start.X - 2 * control1.X + control2.X, start.Y - 2 * control1.Y + control2.Y),
            Hypot(control1.X - 2 * control2.X + end.X, control1.Y - 2 * control2.Y + end.Y));

        double size = (start.DistanceTo(control1) + control1.DistanceTo(control2) + control2.DistanceTo(end)) / 2;

        int count = bend > 0 && size > 0
            ? (int)Math.Max(1, Math.Min(tolerance.MaxSegmentsPerArc, Math.Ceiling(Math.Sqrt(0.75 * bend / tolerance.GetDeviation(size)) - 1e-9)))
            : 1;

        var result = new List<Point>(count + 1) { start };

        for (int i = 1; i < count; i++)
        {
            // each half from its own end, the point half-way from both, as for an arc
            Point forward = BezierAt(start, control1, control2, end, (double)i / count);
            Point backward = BezierAt(end, control2, control1, start, (double)(count - i) / count);

            result.Add(2 * i < count ? forward : 2 * i > count ? backward : new Point((forward.X + backward.X) / 2, (forward.Y + backward.Y) / 2));
        }

        result.Add(end);

        return result;
    }

    /// <summary>
    /// The points of an arc of an ellipse, both ends included: the ellipse with the given centre and half axes,
    /// its major axis turned counter-clockwise by <paramref name="rotation"/>, from the parameter angle
    /// <paramref name="startAngle"/> over <paramref name="sweepAngle"/> (positive is counter-clockwise); angles in
    /// radians. It gets the points of a circular arc of the same sweep and the major radius, so no segment is
    /// farther from it than the tolerance.
    /// </summary>
    public static List<Point> LinearizeEllipticArc(Point center, double semiMajor, double semiMinor, double rotation, double startAngle, double sweepAngle, CurveTolerance tolerance)
    {
        double radius = Math.Max(Math.Abs(semiMajor), Math.Abs(semiMinor));

        int count = 1;

        if (radius > 0 && sweepAngle != 0)
        {
            double ratio = Math.Min(1, tolerance.GetDeviation(radius) / (2 * radius));
            double step = Math.Min(LargestStep, 4 * Math.Asin(Math.Sqrt(ratio)));

            count = (int)Math.Max(1, Math.Min(tolerance.MaxSegmentsPerArc, Math.Ceiling(Math.Abs(sweepAngle) / step - 1e-9)));
        }

        double cos = Math.Cos(rotation), sin = Math.Sin(rotation);

        var result = new List<Point>(count + 1);

        for (int i = 0; i <= count; i++)
        {
            double angle = startAngle + sweepAngle * i / count;
            double x = semiMajor * Math.Cos(angle), y = semiMinor * Math.Sin(angle);

            result.Add(new Point(center.X + x * cos - y * sin, center.Y + x * sin + y * cos));
        }

        return result;
    }

    private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

    private static Point BezierAt(Point p0, Point p1, Point p2, Point p3, double t)
    {
        double u = 1 - t;
        double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;

        return new Point(a * p0.X + b * p1.X + c * p2.X + d * p3.X, a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y);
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
