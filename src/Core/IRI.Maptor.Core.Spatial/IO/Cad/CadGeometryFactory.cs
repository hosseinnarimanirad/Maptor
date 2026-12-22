using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Cad;

/// <summary>
/// Builds the geometry of one CAD entity from its decoded numbers (centre, radius, vertices, ...).
/// It knows nothing of a file format, so the DXF and DWG readers produce the same geometry for
/// the same entity. Curves are turned into line segments: circular arcs (ARC, CIRCLE, bulges) and ellipses
/// through <see cref="CurveReading"/>, at the tolerance every reader uses; splines by their own sampling.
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
    /// vertices, otherwise a line string. Null when there is no vertex. A bulge (one for each vertex, for
    /// the segment that starts there) makes that segment an arc, which is followed.
    /// </summary>
    public static Geometry<Point>? Polyline(List<Point> points, bool isClosed, bool mirrored, int srid, List<double>? bulges = null)
    {
        if (points.Count == 0)
            return null;

        // in the entity's own coordinates, before any mirroring: a bulge's sign is the way the arc turns there
        if (bulges is not null)
            points = FollowBulges(points, bulges, isClosed, srid);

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
    /// A circle as a polygon that follows it. Null when the radius is not positive.
    /// </summary>
    public static Geometry<Point>? Circle(double centerX, double centerY, double radius, bool mirrored, int srid)
    {
        if (!(radius > 0))
            return null;

        if (mirrored)
            centerX = -centerX;

        var ring = ArcPoints(centerX, centerY, radius, 0, 2 * Math.PI, srid);

        RemoveRepeatedClosingPoint(ring);

        return SingleRingPolygon(ring, srid);
    }

    /// <summary>
    /// An arc (angles in degrees, counter-clockwise from start to end) as a line string that follows it.
    /// Null when the radius is not positive or the arc has no length.
    /// </summary>
    public static Geometry<Point>? Arc(double centerX, double centerY, double radius, double startAngle, double endAngle,
        bool mirrored, int srid)
    {
        if (!(radius > 0))
            return null;

        // Convert angles from degrees to radians
        double startRad = startAngle * Math.PI / 180.0;
        double endRad = endAngle * Math.PI / 180.0;

        // Handle angle wrapping
        if (endRad < startRad)
            endRad += 2 * Math.PI;

        if (!(endRad > startRad))
            return null;

        // The centre and the angles are expressed in the entity's OCS, so the arc is turned into points
        // there first and mirrored into the WCS afterwards.
        var points = ArcPoints(centerX, centerY, radius, startRad, endRad - startRad, srid);

        Mirror(points, mirrored);

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// An ELLIPSE: the major axis endpoint is a vector relative to the centre, ratio = minor/major,
    /// the parameters are in radians (0 and 2π for a full ellipse). A full ellipse is a polygon,
    /// an elliptical arc a line string.
    /// </summary>
    public static Geometry<Point> Ellipse(double centerX, double centerY, double majorX, double majorY, double ratio,
        double startParam, double endParam, int srid)
    {
        if (endParam <= startParam)
            endParam += 2 * Math.PI;

        double range = endParam - startParam;
        bool isFullEllipse = range >= 2 * Math.PI - 1e-9;

        double semiMajor = Math.Sqrt(majorX * majorX + majorY * majorY);

        var points = CurveReading.EllipticArcToPoints(new Point(centerX, centerY), semiMajor, semiMajor * ratio,
            Math.Atan2(majorY, majorX), startParam, range, srid);

        if (isFullEllipse)
        {
            // rings do not repeat the closing point
            points.RemoveAt(points.Count - 1);

            if (points.Count >= 3)
                return SingleRingPolygon(points, srid);
        }

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    /// <summary>
    /// The vertices of a polyline with its bulged segments turned into points. A bulge is the tangent of a
    /// quarter of the arc's angle, positive when the arc turns counter-clockwise from its vertex to the next;
    /// the bulge of the last vertex is for the closing segment. A closed result ends on its first vertex
    /// again. The list itself is returned when no segment is bulged.
    /// </summary>
    public static List<Point> FollowBulges(List<Point> points, List<double> bulges, bool isClosed, int srid)
    {
        var members = new List<Geometry<Point>>();
        List<Point>? straight = null;
        bool hasArc = false;

        int segmentCount = isClosed ? points.Count : points.Count - 1;

        for (int i = 0; i < segmentCount; i++)
        {
            Point from = points[i], to = points[(i + 1) % points.Count];

            if (from.X == to.X && from.Y == to.Y)
                continue;

            double bulge = i < bulges.Count ? bulges[i] : 0;

            if (bulge == 0 || double.IsNaN(bulge) || double.IsInfinity(bulge))
            {
                straight ??= new List<Point> { from };
                straight.Add(to);
                continue;
            }

            if (straight is not null)
                members.Add(Geometry<Point>.Create(straight, GeometryType.LineString, srid));

            straight = null;
            hasArc = true;

            // the arc's middle point: off the middle of the chord by bulge * half the chord, to the right of
            // the way from one vertex to the next when the arc turns counter-clockwise
            var middle = new Point(
                (from.X + to.X) / 2 + bulge / 2 * (to.Y - from.Y),
                (from.Y + to.Y) / 2 - bulge / 2 * (to.X - from.X));

            members.Add(Geometry<Point>.CreateCircularString(new List<Point> { from, middle, to }, srid));
        }

        if (!hasArc)
            return points;

        if (straight is not null)
            members.Add(Geometry<Point>.Create(straight, GeometryType.LineString, srid));

        return CurveReading.ToStraight(Geometry<Point>.CreateCompoundCurve(members, srid)).Points!;
    }

    // The points of a circular arc from a start angle over a sweep (radians, counter-clockwise, at most a whole
    // turn), both ends included: built as an arc and turned into points as every reader turns one.
    private static List<Point> ArcPoints(double centerX, double centerY, double radius, double start, double sweep, int srid)
    {
        Point At(double angle) => new Point(centerX + radius * Math.Cos(angle), centerY + radius * Math.Sin(angle));

        bool isWholeTurn = sweep >= 2 * Math.PI - 1e-9;

        var arc = isWholeTurn
            ? new List<Point> { At(start), At(start + Math.PI / 2), At(start + Math.PI), At(start + 3 * Math.PI / 2), At(start) }
            : new List<Point> { At(start), At(start + sweep / 2), At(start + sweep) };

        return CurveReading.ToStraight(Geometry<Point>.CreateCircularString(arc, srid)).Points!;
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
    public static void AppendArc(List<Point> ring, double centerX, double centerY, double radius,
        double startDeg, double endDeg, bool counterClockwise, int srid)
    {
        double start = startDeg * Math.PI / 180.0;
        double end = endDeg * Math.PI / 180.0;

        if (end <= start)
            end += 2 * Math.PI;

        var points = ArcPoints(centerX, centerY, radius, start, end - start, srid);

        if (!counterClockwise)
            points.Reverse();

        ring.AddRange(points);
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
