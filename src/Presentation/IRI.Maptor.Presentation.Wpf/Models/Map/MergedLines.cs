using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// The geometry line features or line drawings make when merged into the first of them: the lines of all of them,
/// joined where two ends are at exactly the same place (<see cref="LineMerge"/>, in the direction of the first),
/// and parts of a multi-line where they are not. One line stays a line when the first was one; a first that was a
/// multi-line stays one. It only works the geometry out.
/// </summary>
public static class MergedLines
{
    public static bool IsLine(Geometry<Point>? geometry)
        => geometry?.Type is GeometryType.LineString or GeometryType.MultiLineString;

    /// <summary>The merged geometry; null for fewer than two geometries, or one that is not a line.</summary>
    public static Geometry<Point>? Of(IReadOnlyList<Geometry<Point>> geometries)
    {
        if (geometries is null || geometries.Count < 2 || geometries.Any(g => !IsLine(g)))
            return null;

        var lines = geometries
            .SelectMany(g => g.Type == GeometryType.LineString ? new[] { g } : g.Geometries.ToArray())
            .Select(g => (IReadOnlyList<Point>)g.Points)
            .ToList();

        if (LineMerge.Join<Point>(lines) is not { } joined)
            return null;

        var first = geometries[0];

        var srid = first.Srid;

        var parts = joined.Lines.Select(l => Geometry<Point>.Create(l.ToList(), GeometryType.LineString, srid)).ToList();

        return parts.Count == 1 && first.Type == GeometryType.LineString
            ? parts[0]
            : Geometry<Point>.Create(parts, GeometryType.MultiLineString, srid);
    }
}
