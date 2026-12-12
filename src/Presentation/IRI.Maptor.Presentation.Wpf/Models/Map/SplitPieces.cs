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
    /// several parts: each part as a line of its own, the longest first (the piece that stays what the feature
    /// was; of equal ones, the first along the line). One piece when all the others were deleted in the edit. Null
    /// when the result is one feature: the user chose that, the geometry was not a line, or it is a single line.
    /// </summary>
    public static IReadOnlyList<Geometry<Point>>? Of(Geometry<Point>? before, Geometry<Point>? after, bool separate)
    {
        if (!separate || before?.Type is not (GeometryType.LineString or GeometryType.MultiLineString))
            return null;

        return after?.Type == GeometryType.MultiLineString ? OfParts(after) : null;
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
