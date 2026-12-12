using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Reads what an edit that may split (<see cref="GeometryEditSubject.CanSplit"/>) leaves: the parts of its line that
/// are to become features of their own, in order. It only tells the pieces apart from an ordinary edit and puts
/// them in order; what they become (features, drawings) is the caller's business.
/// </summary>
public static class SplitPieces
{
    /// <summary>
    /// The pieces of the line the edit gave back, when the user chose separate features
    /// (<see cref="EditableFeatureLayerOptions.SeparatePieces"/>) and <paramref name="after"/> is a line of
    /// several parts: each part as a line of its own. The first is the piece that stays what the feature was: the
    /// part at <paramref name="keeper"/> (<see cref="EditableFeatureLayerOptions.KeeperPartIndex"/>, the piece
    /// whose tag the user chose) when given, else the longest; the others follow, the longest first (of equal
    /// ones, the first along the line). One piece when all the others were deleted in the edit. Null when the
    /// result is one feature: the user chose that, the geometry was not a line, or it is a single line.
    /// </summary>
    public static IReadOnlyList<Geometry<Point>>? Of(Geometry<Point>? before, Geometry<Point>? after, bool separate, int? keeper = null)
    {
        if (!separate || before?.Type is not (GeometryType.LineString or GeometryType.MultiLineString))
            return null;

        if (after?.Type != GeometryType.MultiLineString || OfParts(after) is not { } pieces)
            return null;

        // the chosen piece first: found by its points, as empty parts were left out of the pieces
        if (keeper is { } index && after.Geometries is { } parts && index >= 0 && index < parts.Count &&
            parts[index]?.Points is { Count: >= 2 } chosen)
        {
            var first = pieces.FirstOrDefault(p => p.Points!.Count == chosen.Count &&
                                                   p.Points.Zip(chosen, (a, b) => a.X == b.X && a.Y == b.Y).All(same => same));

            if (first is not null)
                return pieces.Where(p => !ReferenceEquals(p, first)).Prepend(first).ToList();
        }

        return pieces;
    }

    /// <summary>
    /// The pieces as the edit's options left them: as the overload above when the pieces become separate
    /// features; when they stay one feature but single parts were taken out
    /// (<see cref="EditableFeatureLayerOptions.DetachedPartIndexes"/>), the parts that stay as one geometry first,
    /// then each part taken out as a line of its own. Null when the result is one feature.
    /// </summary>
    public static IReadOnlyList<Geometry<Point>>? Of(Geometry<Point>? before, Geometry<Point>? after, EditableFeatureLayerOptions options)
    {
        if (options.SeparatePieces)
            return Of(before, after, separate: true, options.KeeperPartIndex);

        if (before?.Type is not (GeometryType.LineString or GeometryType.MultiLineString) ||
            after is not { Type: GeometryType.MultiLineString, Geometries: { } parts })
            return null;

        var detached = options.DetachedPartIndexes.Where(i => i >= 0 && i < parts.Count && parts[i]?.Points is { Count: >= 2 }).Distinct().ToList();

        var staying = Enumerable.Range(0, parts.Count).Except(detached).Where(i => parts[i]?.Points is { Count: >= 2 }).ToList();

        if (detached.Count == 0 || staying.Count == 0)
            return null;

        var kept = staying.Count == 1
            ? parts[staying[0]].Clone()
            : Geometry<Point>.Create(staying.Select(i => parts[i].Clone()).ToList(), GeometryType.MultiLineString, after.Srid);

        return detached.Select(i => parts[i].Clone()).OrderByDescending(p => p.GetEuclideanLength()).Prepend(kept).ToList();
    }

    /// <summary>
    /// The parts of a multi-part geometry, each as a geometry of its own (a line, a polygon with its holes, a
    /// point), the biggest first: by length for lines, by area for polygons; of equal ones, the first in the
    /// geometry. Null when the geometry is not multi-part or has no part with content.
    /// </summary>
    public static IReadOnlyList<Geometry<Point>>? OfParts(Geometry<Point>? geometry)
    {
        if (geometry?.Geometries is null ||
            geometry.Type is not (GeometryType.MultiLineString or GeometryType.MultiPolygon or GeometryType.MultiPoint))
        {
            return null;
        }

        var parts = geometry.Geometries.Where(g => g is not null && !g.IsNullOrEmpty()).Select(g => g.Clone()).ToList();

        if (geometry.Type == GeometryType.MultiLineString)
            parts = parts.Where(g => g.Points is { Count: >= 2 }).ToList();

        if (parts.Count == 0)
            return null;

        // a stable sort: parts of one size keep their order
        return geometry.Type switch
        {
            GeometryType.MultiLineString => parts.OrderByDescending(p => p.GetEuclideanLength()).ToList(),
            GeometryType.MultiPolygon => parts.OrderByDescending(p => p.EuclideanArea).ToList(),
            _ => parts,
        };
    }
}
