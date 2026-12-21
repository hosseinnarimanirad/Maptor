using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// The layout rules of the curve types: its one job is to say what is wrong with the way a curve geometry is
/// put together, before anything measures or draws it.
/// <para>
/// The rules are the ones SQL Server and PostGIS both enforce: an arc string has an odd number of points, at
/// least three (start, middle, end, middle, end, ...); the parts of a compound curve are line strings and arc
/// strings, each starting on the point where the one before it ended; a ring of a curve polygon is closed, its
/// first point repeated as its last, also when it is a plain line string. An empty curve geometry is in order.
/// </para>
/// </summary>
public static class CurveStructure
{
    /// <summary>What is wrong with the layout of <paramref name="geometry"/>, or null when nothing is (also for a geometry that is no curve type).</summary>
    public static string? FindProblem<T>(Geometry<T> geometry) where T : IPoint, new()
    {
        if (geometry is null)
            throw new ArgumentNullException(nameof(geometry));

        switch (geometry.Type)
        {
            case GeometryType.CircularString:
                if (geometry.Geometries is not null)
                    return "An arc string holds points, not parts.";

                int count = geometry.NumberOfPoints;

                return count == 0 || (count >= 3 && count % 2 == 1)
                    ? null
                    : $"An arc string has an odd number of points, at least three; it has {count}.";

            case GeometryType.CompoundCurve:
                return FindCompoundCurveProblem(geometry);

            case GeometryType.CurvePolygon:
                return FindCurvePolygonProblem(geometry);

            case GeometryType.MultiCurve:
                return FindPartsProblem(geometry, "curve", GeometryType.LineString, GeometryType.CircularString, GeometryType.CompoundCurve);

            case GeometryType.MultiSurface:
                return FindPartsProblem(geometry, "surface", GeometryType.Polygon, GeometryType.CurvePolygon);

            default:
                return null;
        }
    }

    private static string? FindCompoundCurveProblem<T>(Geometry<T> curve) where T : IPoint, new()
    {
        if (curve.Points is not null)
            return "A compound curve holds parts, not points.";

        T? previousEnd = default;

        for (int i = 0; i < curve.NumberOfGeometries; i++)
        {
            var part = curve.Geometries![i];

            if (part is null || (part.Type != GeometryType.LineString && part.Type != GeometryType.CircularString))
                return $"Part {i + 1} of the compound curve is a {part?.Type.ToString() ?? "null"}; a part is a line string or an arc string.";

            if (part.Type == GeometryType.LineString ? part.NumberOfPoints < 2 : part.NumberOfPoints == 0)
                return $"Part {i + 1} of the compound curve has too few points.";

            var problem = FindProblem(part);

            if (problem is not null)
                return $"Part {i + 1} of the compound curve: {problem}";

            if (i > 0 && !previousEnd!.AreExactlyTheSame(part.Points![0]))
                return $"Part {i + 1} of the compound curve does not start on the point where part {i} ends.";

            previousEnd = part.Points![part.Points.Count - 1];
        }

        return null;
    }

    private static string? FindCurvePolygonProblem<T>(Geometry<T> polygon) where T : IPoint, new()
    {
        if (polygon.Points is not null)
            return "A curve polygon holds rings, not points.";

        for (int i = 0; i < polygon.NumberOfGeometries; i++)
        {
            var ring = polygon.Geometries![i];

            if (ring is null || (ring.Type != GeometryType.LineString && ring.Type != GeometryType.CircularString && ring.Type != GeometryType.CompoundCurve))
                return $"Ring {i + 1} of the curve polygon is a {ring?.Type.ToString() ?? "null"}; a ring is a line string, an arc string or a compound curve.";

            var problem = FindProblem(ring);

            if (problem is not null)
                return $"Ring {i + 1} of the curve polygon: {problem}";

            if (!ring.HasAnyPoint())
                return $"Ring {i + 1} of the curve polygon is empty.";

            // three corners and the first one again
            if (ring.Type == GeometryType.LineString && ring.NumberOfPoints < 4)
                return $"Ring {i + 1} of the curve polygon has {ring.NumberOfPoints} points; a straight ring has at least four, the last being the first again.";

            var (first, last) = GetEnds(ring);

            if (!first.AreExactlyTheSame(last))
                return $"Ring {i + 1} of the curve polygon is not closed: its last point is not its first.";
        }

        return null;
    }

    private static string? FindPartsProblem<T>(Geometry<T> multi, string partName, params GeometryType[] allowed) where T : IPoint, new()
    {
        if (multi.Points is not null)
            return $"A {multi.Type} holds parts, not points.";

        for (int i = 0; i < multi.NumberOfGeometries; i++)
        {
            var part = multi.Geometries![i];

            if (part is null || Array.IndexOf(allowed, part.Type) < 0)
                return $"Part {i + 1} of the {multi.Type} is a {part?.Type.ToString() ?? "null"}, which is no {partName}.";

            var problem = FindProblem(part);

            if (problem is not null)
                return $"Part {i + 1} of the {multi.Type}: {problem}";
        }

        return null;
    }

    // the first and last point of a line string, an arc string or a compound curve that has points
    private static (T first, T last) GetEnds<T>(Geometry<T> curve) where T : IPoint, new()
    {
        if (curve.Type == GeometryType.CompoundCurve)
        {
            var parts = curve.Geometries!;

            return (parts[0].Points![0], parts[parts.Count - 1].Points![parts[parts.Count - 1].Points!.Count - 1]);
        }

        return (curve.Points![0], curve.Points[curve.Points.Count - 1]);
    }
}
