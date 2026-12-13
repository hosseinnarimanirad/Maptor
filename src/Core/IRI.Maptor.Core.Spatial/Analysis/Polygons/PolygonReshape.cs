using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Gives a ring of a polygon a new stretch: a new way drawn from the ring back to the same ring splits the ring in
/// two sides, and each side with the new way makes a ring. The bigger of the two is kept, unless it would cross
/// itself; then the smaller one, and when both would, nothing. Works on an outer ring and on a hole alike, in a
/// polygon or a multipolygon. It only works out the result.
/// <para>
/// Coordinates are taken as flat (a projected SRS such as Web Mercator), as the shape is drawn; the tolerance, how
/// far an end of the new way may be from the ring to count as on it, is in coordinate units. The ring keeps its
/// first point when it is on the kept side and its direction; every other ring is left as it is.
/// </para>
/// </summary>
public static class PolygonReshape
{
    /// <summary>
    /// The polygon with the new stretch; null when the new way does not start and end on one ring, both its ends
    /// are at one place, or every way of closing it would make the ring cross itself.
    /// </summary>
    /// <param name="polygon">A polygon or multipolygon.</param>
    /// <param name="newWay">Two points or more, the first and the last on the ring.</param>
    /// <param name="tolerance">How far an end may be from the ring.</param>
    public static Geometry<T>? Reshape<T>(Geometry<T> polygon, IReadOnlyList<T> newWay, double tolerance) where T : IPoint, new()
    {
        if (polygon is null || newWay is null || polygon.Type is not (GeometryType.Polygon or GeometryType.MultiPolygon))
            return null;

        var way = PathPlaces.WithoutRepeats(newWay, tolerance);

        if (way.Count < 2)
            return null;

        var polygons = polygon.Type == GeometryType.Polygon ? new List<Geometry<T>> { polygon } : polygon.Geometries!.ToList();

        // the ring both ends are on: the nearest one to the start
        (int Polygon, int Ring, PathPlace Start, PathPlace End)? found = null;

        for (int p = 0; p < polygons.Count; p++)
        {
            var rings = polygons[p].Geometries ?? new List<Geometry<T>>();

            for (int r = 0; r < rings.Count; r++)
            {
                var points = rings[r].Points;

                if (points.Count < 3)
                    continue;

                var start = PathPlaces.Nearest(points, true, way[0].X, way[0].Y);
                var end = PathPlaces.Nearest(points, true, way[way.Count - 1].X, way[way.Count - 1].Y);

                if (start.Distance <= tolerance && end.Distance <= tolerance && (found is null || start.Distance < found.Value.Start.Distance))
                    found = (p, r, start, end);
            }
        }

        if (found is not { } on || Math.Abs(on.Start.Measure - on.End.Measure) < 1e-12)
            return null;

        var ring = polygons[on.Polygon].Geometries![on.Ring].Points.ToList();

        var newRing = NewRing(ring, way, on.Start, on.End, tolerance);

        if (newRing is null)
            return null;

        // the ring keeps its direction
        if (Math.Sign(PathPlaces.SignedArea(newRing)) != Math.Sign(PathPlaces.SignedArea(ring)))
            newRing.Reverse();

        var srid = polygon.Srid;

        Geometry<T> Rebuilt(int p)
        {
            var rings = polygons[p].Geometries!
                .Select((g, r) => p == on.Polygon && r == on.Ring ? Geometry<T>.CreatePolygonRing(newRing, srid) : g)
                .ToList();

            return Geometry<T>.Create(rings, GeometryType.Polygon, srid);
        }

        return polygon.Type == GeometryType.Polygon
            ? Rebuilt(0)
            : Geometry<T>.Create(Enumerable.Range(0, polygons.Count).Select(Rebuilt).ToList(), GeometryType.MultiPolygon, srid);
    }

    /// <summary>The ring with the new way in place of one of its sides: the bigger that does not cross itself.</summary>
    private static List<T>? NewRing<T>(List<T> ring, List<T> way, PathPlace start, PathPlace end, double tolerance) where T : IPoint, new()
    {
        // the side from the start forward round the ring to the end, and the side from the end forward to the start
        var forward = Between(ring, start, end);
        var backward = Between(ring, end, start);

        // the new way, then back to its start along the side it does not replace
        var keepBackward = PathPlaces.WithoutRepeats(way.Concat(backward), tolerance);
        var keepForward = PathPlaces.WithoutRepeats(Enumerable.Reverse(way).Concat(forward), tolerance);

        var candidates = new[] { keepBackward, keepForward }
            .Select(c => Closed(c, tolerance))
            .Where(c => c.Count >= 3 && PathPlaces.SignedArea(c) != 0 && !PathPlaces.CrossesItself(c))
            .OrderByDescending(c => Math.Abs(PathPlaces.SignedArea(c)))
            .ToList();

        return candidates.FirstOrDefault();
    }

    /// <summary>The vertices strictly between two places, going forward round the ring.</summary>
    private static List<T> Between<T>(List<T> ring, PathPlace from, PathPlace to) where T : IPoint
    {
        var result = new List<T>();

        var n = ring.Count;

        // the first vertex after "from", then on round to the last vertex before "to"
        var first = (from.Segment + 1) % n;

        var steps = (to.Segment - from.Segment + n) % n;

        // both on one segment: "to" ahead of "from" means no vertex between; behind means the whole ring
        if (steps == 0 && to.T <= from.T)
            steps = n;

        for (int k = 0; k < steps; k++)
            result.Add(ring[(first + k) % n]);

        return result;
    }

    /// <summary>The points without a last one at the place of the first (the new way may end where the side begins).</summary>
    private static List<T> Closed<T>(List<T> ring, double tolerance) where T : IPoint
    {
        if (ring.Count > 1 && PathPlaces.Distance(ring[0], ring[ring.Count - 1]) <= tolerance)
            ring.RemoveAt(ring.Count - 1);

        return ring;
    }
}
