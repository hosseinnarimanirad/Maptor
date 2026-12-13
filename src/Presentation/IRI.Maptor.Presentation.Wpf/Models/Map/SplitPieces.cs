using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// Reads what an edit that may split (<see cref="GeometryEditSubject.CanSplit"/>) leaves: the features its line is
/// to become, in order. It only tells the pieces apart from an ordinary edit and puts
/// them in order; what they become (features, drawings) is the caller's business.
/// </summary>
public static class SplitPieces
{
    /// <summary>
    /// The features the line or polygon the edit gave back is to become, when it was cut into features:
    /// <paramref name="partFeatures"/> (<see cref="EditableFeatureLayerOptions.PartFeatures"/>) says for each part
    /// of <paramref name="after"/> which feature it is in (for a polygon the parts are its rings, and the rings of
    /// one polygon are in one feature). Each feature is a line or a polygon, or a multi-part one of several.
    /// The first is the one that stays what the feature was (number 0; the longest when all its parts were
    /// deleted in the edit); the others follow, the longest first. Null when the result is one feature: the line
    /// was not cut into features, the geometry was not a line, or the numbers are not those of its parts.
    /// </summary>
    public static IReadOnlyList<Geometry<Point>>? Of(Geometry<Point>? before, Geometry<Point>? after, IReadOnlyList<int>? partFeatures)
        => WithFirstParts(before, after, partFeatures)?.Select(feature => feature.Geometry).ToList();

    /// <summary>
    /// As <see cref="Of"/>, each feature with the index of its first part in <paramref name="after"/>: what was
    /// kept for each part (<see cref="EditableFeatureLayerOptions.PartColors"/>) can be read with it.
    /// </summary>
    public static IReadOnlyList<(Geometry<Point> Geometry, int FirstPart)>? WithFirstParts(Geometry<Point>? before, Geometry<Point>? after, IReadOnlyList<int>? partFeatures)
    {
        if (before?.Type is GeometryType.Polygon or GeometryType.MultiPolygon)
            return PolygonsWithFirstParts(after, partFeatures);

        if (before?.Type is not (GeometryType.LineString or GeometryType.MultiLineString) ||
            after is not { Type: GeometryType.MultiLineString, Geometries: { } parts } ||
            partFeatures is null || partFeatures.Count != parts.Count)
        {
            return null;
        }

        var features = Enumerable.Range(0, parts.Count)
            .Where(i => parts[i]?.Points is { Count: >= 2 })
            .GroupBy(i => partFeatures[i])
            .ToList();

        if (features.Count < 2)
            return null;

        Geometry<Point> Make(IEnumerable<int> indexes)
        {
            var lines = indexes.Select(i => parts[i].Clone()).ToList();

            return lines.Count == 1 ? lines[0] : Geometry<Point>.Create(lines, GeometryType.MultiLineString, after.Srid);
        }

        // a stable sort: features of one length keep the order of the line
        return features
            .OrderBy(feature => feature.Key == 0 ? 0 : 1)
            .ThenByDescending(feature => feature.Sum(i => parts[i].GetEuclideanLength()))
            .Select(feature => (Make(feature), feature.First()))
            .ToList();
    }

    // a polygon cut into features: the parts are the rings, in order, polygon by polygon, and all the rings of a
    // polygon are in its feature; each feature is a polygon, or a multipolygon of several
    private static IReadOnlyList<(Geometry<Point> Geometry, int FirstPart)>? PolygonsWithFirstParts(Geometry<Point>? after, IReadOnlyList<int>? partFeatures)
    {
        if (after is not { Type: GeometryType.MultiPolygon, Geometries: { } polygons } || partFeatures is null)
            return null;

        // the index of the first ring of each polygon among the parts
        var firstRings = new List<int>(polygons.Count);

        var rings = 0;

        foreach (var polygon in polygons)
        {
            firstRings.Add(rings);

            rings += polygon?.Geometries?.Count ?? 0;
        }

        if (rings != partFeatures.Count)
            return null;

        var features = Enumerable.Range(0, polygons.Count)
            .Where(i => polygons[i]?.Geometries is { Count: > 0 })
            .GroupBy(i => partFeatures[firstRings[i]])
            .ToList();

        if (features.Count < 2)
            return null;

        Geometry<Point> Make(IEnumerable<int> indexes)
        {
            var parts = indexes.Select(i => polygons[i].Clone()).ToList();

            return parts.Count == 1 ? parts[0] : Geometry<Point>.Create(parts, GeometryType.MultiPolygon, after.Srid);
        }

        return features
            .OrderBy(feature => feature.Key == 0 ? 0 : 1)
            .ThenByDescending(feature => feature.Sum(i => polygons[i].EuclideanArea))
            .Select(feature => (Make(feature), firstRings[feature.First()]))
            .ToList();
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
