using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// A shape moved sideways by a distance, with sharp corners, as an offset is drawn on a plan: a line gets the line
/// parallel to it on one side, a polygon grows or shrinks (its holes the other way).
/// <para>
/// Coordinates are flat (a projected SRS such as Web Mercator), as the shape is drawn; the distance is in coordinate
/// units. A line is offset by <see cref="Geometry{T}.OffsetCurve"/> (mitre joins), which takes away what would come
/// closer than the distance on the inner side of a tight bend, so one line can give several pieces. A polygon is
/// offset ring by ring, every side keeping its direction: when a side would disappear or the outline would cross
/// itself or another ring (the distance is more than the shape has room for), there is no result.
/// </para>
/// </summary>
public static class ShapeOffset
{
    // a corner on the outer side of a bend farther than this many distances from its vertex is cut off, not a spike:
    // the limit of Geometry.OffsetCurve's mitre joins
    private const double MitreLimit = 4;

    /// <summary>
    /// The line parallel to <paramref name="line"/> at <paramref name="distance"/>: left of its direction for a
    /// positive distance, right for a negative one. One piece as a rule; several when parts of it would come too
    /// close to the line; none when nothing is left, or the line has fewer than two points or the distance is zero.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<T>> Line<T>(IReadOnlyList<T> line, double distance) where T : IPoint, new()
    {
        if (line is null || line.Count < 2 || distance == 0 || double.IsNaN(distance) || double.IsInfinity(distance))
            return Array.Empty<IReadOnlyList<T>>();

        // any flat SRS: OffsetCurve only refuses geodetic coordinates
        var geometry = Geometry<T>.Create(line.Select(p => new T { X = p.X, Y = p.Y }).ToList(), GeometryType.LineString, 0);

        var offset = geometry.OffsetCurve(distance, OffsetCurveJoin.Mitre);

        if (offset.IsNullOrEmpty())
            return Array.Empty<IReadOnlyList<T>>();

        var pieces = offset.Type == GeometryType.LineString ? new[] { offset.Points } : offset.Geometries.Select(g => g.Points);

        return pieces.Where(p => p is { Count: >= 2 }).Select(p => (IReadOnlyList<T>)p).ToList();
    }

    /// <summary>
    /// <paramref name="polygon"/> (one polygon: its outline, then its holes) grown by <paramref name="distance"/>, or
    /// shrunk for a negative one; a hole shrinks when the polygon grows, and one that closes up is left out. Rings
    /// keep their order and direction. Null when the polygon has no room for the distance (a side would disappear,
    /// or the outline would cross itself or a hole), the distance is zero, or the geometry is not a polygon.
    /// </summary>
    public static Geometry<T>? Polygon<T>(Geometry<T> polygon, double distance) where T : IPoint, new()
    {
        if (polygon is null || polygon.Type != GeometryType.Polygon || polygon.Geometries is not { Count: > 0 } rings ||
            distance == 0 || double.IsNaN(distance) || double.IsInfinity(distance))
            return null;

        var result = new List<Geometry<T>>();

        for (int r = 0; r < rings.Count; r++)
        {
            var points = rings[r].Points?.Select(p => (p.X, p.Y)).ToList();

            var area = points is { Count: >= 3 } ? SignedArea(points) : 0;

            if (area == 0)
            {
                if (r == 0)
                    return null;

                continue;
            }

            var isHole = r > 0;

            // the polygon's inside is on the left of a counterclockwise outline and of a clockwise hole; growing
            // moves each ring away from it
            var insideIsLeft = isHole ? area < 0 : area > 0;

            var toTheRight = insideIsLeft ? distance : -distance;

            var moved = OffsetRing(points!, toTheRight);

            if (moved is null || Math.Sign(SignedArea(moved)) != Math.Sign(area))
            {
                // a hole that closes up as the polygon grows is gone; anything else has no room
                if (isHole && distance > 0)
                    continue;

                return null;
            }

            result.Add(Geometry<T>.CreatePolygonRing(moved.Select(p => new T { X = p.X, Y = p.Y }).ToList(), polygon.Srid));
        }

        var offset = Geometry<T>.Create(result, GeometryType.Polygon, polygon.Srid);

        // no ring across itself or another one
        if (SelfIntersections.Find(new[] { MeasuredLine<T>.FromRings(offset, false) }, touchesCount: false).Count > 0)
            return null;

        // every hole still inside the outline
        var outline = result[0].Points.Select(p => (p.X, p.Y)).ToList();

        for (int r = 1; r < result.Count; r++)
        {
            var first = result[r].Points[0];

            if (!Contains(outline, (first.X, first.Y)))
                return null;
        }

        return offset;
    }

    /// <summary>
    /// The ring with every side moved to the right of its direction by <paramref name="distance"/> (to the left for a
    /// negative one) and the corners where the moved sides meet; null when a side would turn round (it has
    /// disappeared) or the ring has no three points left.
    /// </summary>
    private static List<(double X, double Y)>? OffsetRing(List<(double X, double Y)> ring, double distance)
    {
        // without points that repeat the one before (and the closing repeat, if given)
        var points = new List<(double X, double Y)>();

        foreach (var p in ring)
        {
            if (points.Count == 0 || points[points.Count - 1] != p)
                points.Add(p);
        }

        if (points.Count > 1 && points[0] == points[points.Count - 1])
            points.RemoveAt(points.Count - 1);

        var n = points.Count;

        if (n < 3)
            return null;

        // the direction of side i (from point i to point i + 1) and its normal to the right
        var directions = new (double X, double Y)[n];

        for (int i = 0; i < n; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % n];

            var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

            directions[i] = ((b.X - a.X) / length, (b.Y - a.Y) / length);
        }

        var result = new List<(double X, double Y)>();

        // where side i starts and ends in the result, to see that it kept its direction
        var starts = new int[n];
        var ends = new int[n];

        for (int i = 0; i < n; i++)
        {
            var before = directions[(i + n - 1) % n];
            var after = directions[i];

            var p = points[i];

            // right normals, by the distance
            var o1 = (X: before.Y * distance, Y: -before.X * distance);
            var o2 = (X: after.Y * distance, Y: -after.X * distance);

            var dot = before.X * after.X + before.Y * after.Y;
            var cross = before.X * after.Y - before.Y * after.X;

            // the corner is on the outer side of the bend when the ring turns away from the side it moves to
            var isOuter = cross * distance > 0;

            // where the two moved sides meet: p + (o1 + o2) / (1 + dot); its distance from p is |d|·√(2 / (1 + dot))
            var isSpike = 1 + dot < 1e-12 || (isOuter && Math.Sqrt(2 / (1 + dot)) > MitreLimit);

            if (isSpike)
            {
                // cut off: the end of the side before, then the start of the side after
                ends[(i + n - 1) % n] = result.Count;
                result.Add((p.X + o1.X, p.Y + o1.Y));

                starts[i] = result.Count;
                result.Add((p.X + o2.X, p.Y + o2.Y));
            }
            else
            {
                ends[(i + n - 1) % n] = result.Count;
                starts[i] = result.Count;

                result.Add((p.X + (o1.X + o2.X) / (1 + dot), p.Y + (o1.Y + o2.Y) / (1 + dot)));
            }
        }

        for (int i = 0; i < n; i++)
        {
            var from = result[starts[i]];
            var to = result[ends[i]];

            // a side that turned round, or shrank to nothing, has disappeared
            if ((to.X - from.X) * directions[i].X + (to.Y - from.Y) * directions[i].Y <= 0)
                return null;
        }

        return result.Count >= 3 ? result : null;
    }

    private static double SignedArea(List<(double X, double Y)> ring)
    {
        var sum = 0.0;

        for (int i = 0; i < ring.Count; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Count];

            sum += a.X * b.Y - b.X * a.Y;
        }

        return sum / 2;
    }

    private static bool Contains(List<(double X, double Y)> ring, (double X, double Y) point)
    {
        var inside = false;

        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = ring[i];
            var b = ring[j];

            if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }

        return inside;
    }
}
