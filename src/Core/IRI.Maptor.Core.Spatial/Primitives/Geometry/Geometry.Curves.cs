using IRI.Maptor.Core.Common.Enums;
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
}
