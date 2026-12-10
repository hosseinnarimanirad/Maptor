using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Cad;

/// <summary>
/// Builds the geometry of one CAD entity from its decoded numbers (centre, radius, vertices, ...).
/// It knows nothing of a file format, so the DXF and DWG readers produce the same geometry for
/// the same entity. Curves are flattened into line segments.
/// <para>
/// "mirrored" is the Object Coordinate System case the readers support: planar entities
/// (LWPOLYLINE, 2D POLYLINE, CIRCLE, ARC, SOLID, INSERT, TEXT) whose extrusion direction is
/// (0,0,-1) store X negated. True-3D entities (POINT, LINE, ELLIPSE, SPLINE, 3DFACE) are never mirrored.
/// </para>
/// </summary>
internal static class CadGeometryFactory
{
    public static Geometry<Point> Point(double x, double y, int srid, bool mirrored = false)
    {
        return Geometry<Point>.Create(mirrored ? -x : x, y, srid);
    }

    public static Geometry<Point> Line(double x1, double y1, double x2, double y2, int srid)
    {
        var points = new List<Point> { new Point(x1, y1), new Point(x2, y2) };
        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// LWPOLYLINE and POLYLINE: a point for one vertex, a polygon when closed with at least three
    /// vertices, otherwise a line string. Null when there is no vertex.
    /// </summary>
    public static Geometry<Point>? Polyline(List<Point> points, bool isClosed, bool mirrored, int srid)
    {
        if (points.Count == 0)
            return null;

        Mirror(points, mirrored);

        if (points.Count == 1)
            return Geometry<Point>.Create(points[0].X, points[0].Y, srid);

        if (isClosed)
        {
            RemoveRepeatedClosingPoint(points);

            if (points.Count >= 3)
                return SingleRingPolygon(points, srid);
        }

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// A circle approximated as a polygon. Null when the radius is not positive.
    /// </summary>
    public static Geometry<Point>? Circle(double centerX, double centerY, double radius, bool mirrored, int srid, int segments = 32)
    {
        if (!(radius > 0))
            return null;

        if (mirrored)
            centerX = -centerX;

        var points = new List<Point>();
        for (int i = 0; i < segments; i++)
        {
            double angle = 2 * Math.PI * i / segments;
            double x = centerX + radius * Math.Cos(angle);
            double y = centerY + radius * Math.Sin(angle);
            points.Add(new Point(x, y));
        }

        return SingleRingPolygon(points, srid);
    }

    /// <summary>
    /// An arc (angles in degrees, counter-clockwise from start to end) approximated as a line
    /// string. Null when the radius is not positive.
    /// </summary>
    public static Geometry<Point>? Arc(double centerX, double centerY, double radius, double startAngle, double endAngle,
        bool mirrored, int srid, int segments = 32)
    {
        if (!(radius > 0))
            return null;

        // Convert angles from degrees to radians
        double startRad = startAngle * Math.PI / 180.0;
        double endRad = endAngle * Math.PI / 180.0;

        // Handle angle wrapping
        if (endRad < startRad)
            endRad += 2 * Math.PI;

        double angleRange = endRad - startRad;

        // The centre and the angles are expressed in the entity's OCS, so the arc is sampled
        // there first and mirrored into the WCS afterwards.
        var points = new List<Point>();
        for (int i = 0; i <= segments; i++)
        {
            double t = (double)i / segments;
            double angle = startRad + angleRange * t;
            double x = centerX + radius * Math.Cos(angle);
            double y = centerY + radius * Math.Sin(angle);
            points.Add(new Point(x, y));
        }

        Mirror(points, mirrored);

        if (points.Count >= 2)
            return Geometry<Point>.Create(points, GeometryType.LineString, srid);

        return null;
    }

    /// <summary>
    /// An ELLIPSE: the major axis endpoint is a vector relative to the centre, ratio = minor/major,
    /// the parameters are in radians (0 and 2π for a full ellipse). A full ellipse is a polygon,
    /// an elliptical arc a line string.
    /// </summary>
    public static Geometry<Point> Ellipse(double centerX, double centerY, double majorX, double majorY, double ratio,
        double startParam, double endParam, int srid, int segments = 32)
    {
        if (endParam <= startParam)
            endParam += 2 * Math.PI;

        double range = endParam - startParam;
        bool isFullEllipse = range >= 2 * Math.PI - 1e-9;

        // Minor axis = ratio × (major axis rotated 90° CCW)
        double minorX = -majorY * ratio;
        double minorY = majorX * ratio;

        var points = new List<Point>();
        int pointCount = isFullEllipse ? segments : segments + 1; // rings do not repeat the closing point

        for (int i = 0; i < pointCount; i++)
        {
            double t = startParam + range * i / segments;
            double x = centerX + Math.Cos(t) * majorX + Math.Sin(t) * minorX;
            double y = centerY + Math.Cos(t) * majorY + Math.Sin(t) * minorY;
            points.Add(new Point(x, y));
        }

        if (isFullEllipse && points.Count >= 3)
            return SingleRingPolygon(points, srid);

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// A SPLINE as a line string, or a polygon when closed. The curve passes through fit points,
    /// so they are already a faithful approximation; otherwise the B-spline is evaluated, falling
    /// back to the control polygon on degenerate data. Null when there are fewer than two points.
    /// </summary>
    public static Geometry<Point>? Spline(List<Point> controlPoints, List<Point> fitPoints, List<double> knots,
        List<double> weights, int degree, bool isClosed, int srid)
    {
        List<Point> points;
        if (fitPoints.Count >= 2)
            points = fitPoints;
        else if (controlPoints.Count >= 2)
            points = EvaluateBSpline(controlPoints, knots, weights, degree) ?? controlPoints;
        else
            return null;

        if (isClosed)
        {
            points = new List<Point>(points);
            RemoveRepeatedClosingPoint(points);

            if (points.Count >= 3)
                return SingleRingPolygon(points, srid);
        }

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// SOLID/TRACE (zigzag corner order 1,2,4,3) and 3DFACE (ring order 1,2,3,4) as a polygon.
    /// A duplicated or missing fourth corner yields a triangle. Null without the first three corners.
    /// </summary>
    public static Geometry<Point>? FourCornerShape(double[,] corners, bool[] hasCorner, bool zigzagOrder, bool mirrored, int srid)
    {
        if (!hasCorner[0] || !hasCorner[1] || !hasCorner[2])
            return null;

        // SOLID stores its corners in zigzag order (1,2,4,3 traces the outline);
        // 3DFACE stores them already in ring order.
        var ringOrder = zigzagOrder ? new[] { 0, 1, 3, 2 } : new[] { 0, 1, 2, 3 };

        var points = new List<Point>();
        foreach (var corner in ringOrder)
        {
            if (!hasCorner[corner])
                continue;

            var candidate = new Point(corners[corner, 0], corners[corner, 1]);

            // Skip consecutive duplicates (triangles repeat a corner)
            if (points.Count == 0 || points[points.Count - 1].X != candidate.X || points[points.Count - 1].Y != candidate.Y)
                points.Add(candidate);
        }

        Mirror(points, mirrored);
        RemoveRepeatedClosingPoint(points);

        if (points.Count >= 3)
            return SingleRingPolygon(points, srid);

        if (points.Count == 2)
            return Geometry<Point>.Create(points, GeometryType.LineString, srid);

        return null;
    }

    /// <summary>
    /// A LEADER (annotation arrow/callout line) from its WCS vertices.
    /// </summary>
    public static Geometry<Point>? Leader(List<Point> points, int srid)
    {
        if (points.Count == 0)
            return null;

        if (points.Count == 1)
            return Geometry<Point>.Create(points[0].X, points[0].Y, srid);

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// A HATCH boundary as a (multi-ring) polygon, one ring per boundary path. Outer/hole nesting
    /// is settled later by the file-wide polygon reassembly.
    /// </summary>
    public static Geometry<Point>? Hatch(List<List<Point>> rings, int srid)
    {
        var ringGeometries = new List<Geometry<Point>>();

        foreach (var ring in rings)
        {
            RemoveRepeatedClosingPoint(ring);

            if (ring.Count >= 3)
                ringGeometries.Add(Geometry<Point>.Create(ring, GeometryType.LineString, srid));
        }

        if (ringGeometries.Count == 0)
            return null;

        return Geometry<Point>.Create(ringGeometries, GeometryType.Polygon, srid);
    }

    /// <summary>
    /// Adds the points of an arc edge of a hatch boundary (angles in degrees) to a ring.
    /// </summary>
    public static void AppendSampledArc(List<Point> ring, double centerX, double centerY, double radius,
        double startDeg, double endDeg, bool counterClockwise, int segments = 8)
    {
        double start = startDeg * Math.PI / 180.0;
        double end = endDeg * Math.PI / 180.0;

        if (end <= start)
            end += 2 * Math.PI;

        var sampled = new List<Point>(segments + 1);

        for (int i = 0; i <= segments; i++)
        {
            double angle = start + (end - start) * i / segments;
            sampled.Add(new Point(centerX + radius * Math.Cos(angle), centerY + radius * Math.Sin(angle)));
        }

        if (!counterClockwise)
            sampled.Reverse();

        ring.AddRange(sampled);
    }

    /// <summary>
    /// A WIPEOUT (masking frame) as a polygon. Clip boundary vertices live in a unit square centered
    /// on the image — (-0.5,-0.5)..(0.5,0.5) with +Y pointing down — so
    /// world = insertion + U·(x + 0.5) + V·(0.5 − y). A rectangular clip (2 vertices) is expanded
    /// to its 4 corners.
    /// </summary>
    public static Geometry<Point>? Wipeout(double insertX, double insertY, double uX, double uY, double vX, double vY,
        List<Point> boundary, int srid)
    {
        if (boundary.Count == 2) // rectangular clip: two opposite corners
        {
            boundary = new List<Point>
            {
                boundary[0],
                new Point(boundary[1].X, boundary[0].Y),
                boundary[1],
                new Point(boundary[0].X, boundary[1].Y),
            };
        }

        if (boundary.Count < 3)
            return null;

        var points = boundary
            .Select(p => new Point(
                insertX + uX * (p.X + 0.5) + vX * (0.5 - p.Y),
                insertY + uY * (p.X + 0.5) + vY * (0.5 - p.Y)))
            .ToList();

        RemoveRepeatedClosingPoint(points);

        if (points.Count < 3)
            return null;

        return SingleRingPolygon(points, srid);
    }

    /// <summary>
    /// A CAD closed polyline may or may not repeat its first vertex as the last one, but the ring
    /// consumers (<see cref="Analysis.SpatialUtility.GetSignedEuclideanArea{T}"/> and therefore
    /// <see cref="Geometry{T}.CreatePolygonOrMultiPolygon"/>) require rings whose closing point is
    /// not repeated. Drop it so both spellings produce the same polygon.
    /// </summary>
    public static void RemoveRepeatedClosingPoint(List<Point> points)
    {
        while (points.Count > 1 &&
               points[0].X == points[points.Count - 1].X &&
               points[0].Y == points[points.Count - 1].Y)
        {
            points.RemoveAt(points.Count - 1);
        }
    }

    private static Geometry<Point> SingleRingPolygon(List<Point> points, int srid)
    {
        var ring = Geometry<Point>.Create(points, GeometryType.LineString, srid);
        return Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, srid);
    }

    private static void Mirror(List<Point> points, bool mirrored)
    {
        if (!mirrored)
            return;

        for (int i = 0; i < points.Count; i++)
            points[i] = new Point(-points[i].X, points[i].Y);
    }

    /// <summary>
    /// Samples a (rational) B-spline with the de Boor algorithm. Returns null when the knot
    /// vector does not match the control points/degree so the caller can fall back.
    /// </summary>
    private static List<Point>? EvaluateBSpline(List<Point> controlPoints, List<double> knots, List<double> weights, int degree)
    {
        int n = controlPoints.Count;

        if (degree < 1 || degree >= n || knots.Count != n + degree + 1)
            return null;

        bool isRational = weights.Count == n;

        double tStart = knots[degree];
        double tEnd = knots[n];

        if (!(tEnd > tStart))
            return null;

        int samples = Math.Max(32, 4 * n);
        var result = new List<Point>(samples + 1);

        for (int s = 0; s <= samples; s++)
        {
            double t = tStart + (tEnd - tStart) * s / samples;

            // Find the knot span k with knots[k] <= t < knots[k+1] (clamped to the last span)
            int k = degree;
            for (int i = degree; i < n; i++)
            {
                k = i;
                if (t < knots[i + 1])
                    break;
            }

            // de Boor recursion on homogeneous coordinates (x·w, y·w, w)
            var dx = new double[degree + 1];
            var dy = new double[degree + 1];
            var dw = new double[degree + 1];

            for (int j = 0; j <= degree; j++)
            {
                int idx = j + k - degree;
                double w = isRational ? weights[idx] : 1.0;
                dx[j] = controlPoints[idx].X * w;
                dy[j] = controlPoints[idx].Y * w;
                dw[j] = w;
            }

            for (int r = 1; r <= degree; r++)
            {
                for (int j = degree; j >= r; j--)
                {
                    int i = j + k - degree;
                    double denominator = knots[i + degree - r + 1] - knots[i];
                    double alpha = denominator <= 0 ? 0 : (t - knots[i]) / denominator;

                    dx[j] = (1 - alpha) * dx[j - 1] + alpha * dx[j];
                    dy[j] = (1 - alpha) * dy[j - 1] + alpha * dy[j];
                    dw[j] = (1 - alpha) * dw[j - 1] + alpha * dw[j];
                }
            }

            if (dw[degree] == 0)
                return null;

            result.Add(new Point(dx[degree] / dw[degree], dy[degree] / dw[degree]));
        }

        return result;
    }
}
