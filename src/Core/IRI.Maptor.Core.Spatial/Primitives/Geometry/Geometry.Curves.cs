using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Core.Spatial.Primitives;

// The curve types: circular arcs in a geometry. They use the same Points / Geometries as every other type, laid
// out as the standard (WKT, WKB) writes them:
//
//   CircularString  Points: start, middle, end, middle, end, ...; a closed one repeats its first point as its last
//   CompoundCurve   Geometries: line strings and arc strings, each starting on the point where the one before ended
//   CurvePolygon    Geometries: rings (line string, arc string or compound curve), each closed: first point repeated
//   MultiCurve      Geometries: line strings, arc strings, compound curves
//   MultiSurface    Geometries: polygons, curve polygons
//
// This is NOT the layout of Polygon and MultiPolygon, whose rings never repeat their first point. The type keeps
// the two apart, and Linearize is the one place that goes from one to the other.
public partial class Geometry<T>
{
    /// <summary>True when the geometry has at least one circular arc in it.</summary>
    public bool HasCurves()
    {
        if (Type == GeometryType.CircularString)
            return NumberOfPoints > 0;

        return Geometries?.Any(g => g.HasCurves()) == true;
    }

    /// <summary>
    /// An arc string: start, middle, end, middle, end, ... (an odd number of points, at least three, or none).
    /// A closed one repeats its first point as its last.
    /// </summary>
    public static Geometry<T> CreateCircularString(List<T> points, int srid)
    {
        var result = new Geometry<T>
        {
            Type = GeometryType.CircularString,
            Srid = srid,
            Points = points ?? new List<T>()
        };

        return Checked(result, nameof(points));
    }

    /// <summary>Line strings and arc strings in a row, each starting on the point where the one before it ended.</summary>
    public static Geometry<T> CreateCompoundCurve(List<Geometry<T>> parts, int srid)
        => CreateCurveContainer(parts, GeometryType.CompoundCurve, srid);

    /// <summary>
    /// A polygon whose rings may hold arcs. Each ring is a line string, an arc string or a compound curve and is
    /// closed: its first point is repeated as its last, also when it is a plain line string.
    /// </summary>
    public static Geometry<T> CreateCurvePolygon(List<Geometry<T>> rings, int srid)
        => CreateCurveContainer(rings, GeometryType.CurvePolygon, srid);

    /// <summary>Line strings, arc strings and compound curves together.</summary>
    public static Geometry<T> CreateMultiCurve(List<Geometry<T>> curves, int srid)
        => CreateCurveContainer(curves, GeometryType.MultiCurve, srid);

    /// <summary>Polygons and curve polygons together.</summary>
    public static Geometry<T> CreateMultiSurface(List<Geometry<T>> surfaces, int srid)
        => CreateCurveContainer(surfaces, GeometryType.MultiSurface, srid);

    private static Geometry<T> CreateCurveContainer(List<Geometry<T>> parts, GeometryType type, int srid)
    {
        var result = new Geometry<T>
        {
            Type = type,
            Srid = srid,
            Geometries = parts ?? new List<Geometry<T>>()
        };

        return Checked(result, nameof(parts));
    }

    private static Geometry<T> Checked(Geometry<T> curve, string parameterName)
    {
        var problem = CurveStructure.FindProblem(curve);

        return problem is null ? curve : throw new ArgumentException(problem, parameterName);
    }

    /// <summary>The geometry with its arcs turned into points at the tolerance of analysis (<see cref="CurveTolerance.Analysis"/>).</summary>
    public Geometry<T> Linearize() => Linearize(CurveTolerance.Analysis);

    /// <summary>
    /// The geometry with every arc turned into points no farther from it than the tolerance, as the types that
    /// know only straight segments: an arc string or a compound curve becomes a line string, a curve polygon a
    /// polygon (its rings no longer repeating their first point), a multi curve a multi line string, a multi
    /// surface a multi polygon. Rings keep their order and direction. Z and M run evenly along an arc from its
    /// start to its middle point and on to its end.
    /// <para>
    /// A geometry of a type that holds no arcs is returned as it is, not copied.
    /// </para>
    /// </summary>
    public Geometry<T> Linearize(CurveTolerance tolerance)
    {
        switch (Type)
        {
            case GeometryType.CircularString:
            case GeometryType.CompoundCurve:
                return CreateLineString(GetLinearizedPoints(tolerance), Srid);

            case GeometryType.CurvePolygon:
                var rings = new List<Geometry<T>>(NumberOfGeometries);

                foreach (var ring in Geometries ?? [])
                {
                    var points = ring.GetLinearizedPoints(tolerance);

                    // a polygon ring does not repeat its first point
                    if (points.Count > 1)
                        points.RemoveAt(points.Count - 1);

                    rings.Add(CreateLineString(points, Srid));
                }

                return Create(rings, GeometryType.Polygon, Srid);

            case GeometryType.MultiCurve:
                return Create((Geometries ?? []).Select(g => g.Linearize(tolerance)).ToList(), GeometryType.MultiLineString, Srid);

            case GeometryType.MultiSurface:
                return Create((Geometries ?? []).Select(g => g.Linearize(tolerance)).ToList(), GeometryType.MultiPolygon, Srid);

            case GeometryType.GeometryCollection:
                return HasCurves()
                    ? Create(Geometries!.Select(g => g.Linearize(tolerance)).ToList(), GeometryType.GeometryCollection, Srid)
                    : this;

            default:
                return this;
        }
    }

    // the points of a line string, an arc string or a compound curve, arcs turned into points; all of them new
    private List<T> GetLinearizedPoints(CurveTolerance tolerance)
    {
        switch (Type)
        {
            case GeometryType.LineString:
                return (Points ?? []).Select(CopyPoint).ToList();

            case GeometryType.CircularString:
                return NumberOfPoints == 0 ? new List<T>() : CurveLinearizer.Linearize(Points!, tolerance);

            case GeometryType.CompoundCurve:
                var result = new List<T>();

                foreach (var part in Geometries ?? [])
                {
                    var points = part.GetLinearizedPoints(tolerance);

                    // a part starts on the point the one before it ended on
                    result.AddRange(result.Count == 0 ? points : points.Skip(1));
                }

                return result;

            default:
                throw new InvalidOperationException($"A {Type} is not a line.");
        }
    }

    #region Exact measures

    // Length, area, extent, nearest point and point along are taken from the arcs themselves, not from points
    // put on them: they are the numbers a user reads, and they must not change with the tolerance.

    // true when the extent cannot be read from the points alone
    private bool HoldsCurveTypes() => Type.IsCurve() || (Type == GeometryType.GeometryCollection && HasCurves());

    // the arcs of an arc string, in order
    private IEnumerable<CircularArc> GetArcs()
    {
        for (int i = 0; i + 2 < (Points?.Count ?? 0); i += 2)
            yield return CircularArc.FromThreePoints(Points![i], Points[i + 1], Points[i + 2]);
    }

    private BoundingBox GetCurveBoundingBox()
    {
        if (this.IsNullOrEmpty())
            return BoundingBox.NaN;

        return Type == GeometryType.CircularString
            ? BoundingBox.GetMergedBoundingBox(GetArcs().Select(a => a.GetBoundingBox()))
            : BoundingBox.GetMergedBoundingBox(Geometries!.Select(g => g.GetBoundingBox()), ignoreNanValues: true);
    }

    private double GetCurveEuclideanLength()
    {
        if (this.IsNullOrEmpty())
            return 0;

        // a straight ring of a curve polygon holds its closing point, so its length as a line is its perimeter
        return Type == GeometryType.CircularString
            ? GetArcs().Sum(a => a.Length)
            : Geometries!.Sum(g => g.GetEuclideanLength());
    }

    // The area a ring of a curve polygon closes, never negative: the polygon through the ends of its arcs,
    // and for each arc the piece between it and its chord, added where the arc turns the ring's way.
    private double GetCurveRingArea()
    {
        var origin = GetAllPoints()[0];

        return Math.Abs(GetSweptArea(origin.X, origin.Y));
    }

    // Twice-signed sum over the path of a line string, an arc string or a compound curve; coordinates are taken
    // from an origin on the ring, so that projected coordinates do not cost digits.
    private double GetSweptArea(double originX, double originY)
    {
        if (Type == GeometryType.CompoundCurve)
            return Geometries!.Sum(g => g.GetSweptArea(originX, originY));

        double result = 0;
        int step = Type == GeometryType.CircularString ? 2 : 1;

        for (int i = 0; i + step < (Points?.Count ?? 0); i += step)
        {
            double ax = Points![i].X - originX, ay = Points[i].Y - originY;
            double bx = Points[i + step].X - originX, by = Points[i + step].Y - originY;

            result += (ax * by - bx * ay) / 2;
        }

        return Type == GeometryType.CircularString ? result + GetArcs().Sum(a => a.SegmentArea) : result;
    }

    // The point of the geometry's lines closest to a point: on an arc or on a segment, not only at a vertex.
    private T GetNearestPointOnCurve(IPoint point)
    {
        double nearest = double.MaxValue;
        double x = double.NaN, y = double.NaN;

        VisitNearest(point, ref nearest, ref x, ref y);

        if (double.IsNaN(x))
            throw new InvalidOperationException("An empty geometry has no nearest point.");

        return new T { X = x, Y = y };
    }

    private void VisitNearest(IPoint point, ref double nearest, ref double x, ref double y)
    {
        if (Geometries is not null)
        {
            foreach (var part in Geometries)
            {
                // a ring of a polygon does not hold its closing point; every other line here does
                if (Type == GeometryType.Polygon)
                    part.VisitNearestOnSegments(point, isRing: true, ref nearest, ref x, ref y);
                else
                    part.VisitNearest(point, ref nearest, ref x, ref y);
            }
        }
        else if (Type == GeometryType.CircularString)
        {
            foreach (var arc in GetArcs())
            {
                var candidate = arc.NearestPoint(point);

                Keep(point, candidate.X, candidate.Y, ref nearest, ref x, ref y);
            }
        }
        else
        {
            VisitNearestOnSegments(point, isRing: false, ref nearest, ref x, ref y);
        }
    }

    private void VisitNearestOnSegments(IPoint point, bool isRing, ref double nearest, ref double x, ref double y)
    {
        int count = Points?.Count ?? 0;

        if (count == 1)
            Keep(point, Points![0].X, Points[0].Y, ref nearest, ref x, ref y);

        for (int i = 0; i < (isRing ? count : count - 1); i++)
        {
            T a = Points![i], b = Points[(i + 1) % count];

            double dx = b.X - a.X, dy = b.Y - a.Y;
            double squared = dx * dx + dy * dy;
            double at = squared > 0 ? Math.Max(0, Math.Min(1, ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / squared)) : 0;

            Keep(point, a.X + at * dx, a.Y + at * dy, ref nearest, ref x, ref y);
        }
    }

    private static void Keep(IPoint point, double candidateX, double candidateY, ref double nearest, ref double x, ref double y)
    {
        double squared = (point.X - candidateX) * (point.X - candidateX) + (point.Y - candidateY) * (point.Y - candidateY);

        if (squared < nearest)
        {
            nearest = squared;
            x = candidateX;
            y = candidateY;
        }
    }

    /// <summary>
    /// The point at a distance along an arc string or a compound curve, measured along the arcs themselves from
    /// its first point (or back from its last). A distance of 0 or less gives the first point, one at or past the
    /// length the last. Only X and Y are given.
    /// </summary>
    internal T GetCurvePointAtDistance(double distance, bool fromEnd)
    {
        if (Type != GeometryType.CircularString && Type != GeometryType.CompoundCurve)
            throw new ArgumentException($"A {Type} is not one line to measure along.");

        if (fromEnd)
            distance = GetCurveEuclideanLength() - distance;

        double x = double.NaN, y = double.NaN;

        WalkTo(ref distance, ref x, ref y);

        return new T { X = x, Y = y };
    }

    // Walks the line until the distance is used up; true when the point was reached. Until then (x, y) is the
    // last point passed, so a distance past the end gives the end.
    private bool WalkTo(ref double distance, ref double x, ref double y)
    {
        if (Type == GeometryType.CompoundCurve)
        {
            foreach (var part in Geometries!)
            {
                if (part.WalkTo(ref distance, ref x, ref y))
                    return true;
            }

            return false;
        }

        int step = Type == GeometryType.CircularString ? 2 : 1;

        for (int i = 0; i + step < (Points?.Count ?? 0); i += step)
        {
            var arc = CircularArc.FromThreePoints(Points![i], Points[i + (step == 2 ? 1 : 0)], Points[i + step]);
            double length = arc.Length;

            if (distance <= length)
            {
                var reached = arc.PointAtDistance(distance);

                x = reached.X;
                y = reached.Y;

                return true;
            }

            distance -= length;
            x = Points[i + step].X;
            y = Points[i + step].Y;
        }

        return false;
    }

    #endregion
}
