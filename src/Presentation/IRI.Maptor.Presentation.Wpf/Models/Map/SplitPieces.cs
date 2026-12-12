using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Reads the result of an edit that may split (<see cref="GeometryEditSubject.CanSplit"/>): a single line that
/// came back as several lines was cut, and each line is a piece of it. It only tells the pieces apart from an
/// ordinary edit and puts them in order; what they become (features, drawings) is the caller's business.
/// </summary>
public static class SplitPieces
{
    /// <summary>
    /// The pieces of <paramref name="before"/>, a single line, when the edit gave <paramref name="after"/> as a
    /// multi-line: each as a line of its own, the longest first (the piece that stays what the line was; of equal
    /// ones, the first along the line). One piece when all the others were deleted in the edit. Null when the edit
    /// was not a split: the geometry was not a single line (a line that already had parts stays one geometry), or
    /// it is still one.
    /// </summary>
    public static IReadOnlyList<Geometry<Point>>? Of(Geometry<Point>? before, Geometry<Point>? after)
    {
        if (before?.Type != GeometryType.LineString || after?.Type != GeometryType.MultiLineString || after.Geometries is null)
            return null;

        var pieces = after.Geometries
            .Where(g => g?.Points is { Count: >= 2 })
            .Select(g => Geometry<Point>.Create(g.Points!.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, after.Srid))
            .ToList();

        if (pieces.Count == 0)
            return null;

        // a stable sort: pieces of one length keep the order of the line
        return pieces.OrderByDescending(p => p.GetEuclideanLength()).ToList();
    }
}
