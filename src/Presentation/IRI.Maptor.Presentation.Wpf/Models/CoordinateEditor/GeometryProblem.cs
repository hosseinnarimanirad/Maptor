using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

namespace IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor;

/// <summary>
/// One problem of the geometry being edited, as the geometry details window lists it: what it is, where it is, and
/// the address of that place (the polygon, ring or part, and the point when there is one) to go to it.
/// </summary>
public class GeometryProblem
{
    public GeometryProblem(string title, int? polygonIndex, int partIndex, int? pointIndex)
    {
        Title = title;
        PolygonIndex = polygonIndex;
        PartIndex = partIndex;
        PointIndex = pointIndex;
    }

    public string Title { get; }

    /// <summary>The polygon of a multipolygon; null for every other geometry.</summary>
    public int? PolygonIndex { get; }

    /// <summary>The ring of its polygon, or the part of the geometry (0 for a line or a point).</summary>
    public int PartIndex { get; }

    /// <summary>The point of that ring or part where the problem is, when it is at a point.</summary>
    public int? PointIndex { get; }

    /// <summary>"Polygon 2 · Hole 1 · Point 5", in the names of the window's list.</summary>
    public string Where { get; init; } = string.Empty;
}

/// <summary>
/// Finds the problems of a geometry being edited: those the layer checks find (<see cref="GeometryValidator"/>:
/// a repeated point, too few points, a ring with no area, a coordinate that is not a number), and two more that
/// matter while it is drawn by hand: edges of one line or ring that cross, and a hole that is not inside its polygon.
/// A ring wound the wrong way is not one: it is turned when the edit is saved.
/// </summary>
public static class GeometryProblemFinder
{
    /// <summary>Lines and rings with more points are not searched for crossing edges (the search grows as n²).</summary>
    public const int MaxPointsForCrossingSearch = 3000;

    private static string L(string key) => LocalizationManager.Instance[key];

    public static List<GeometryProblem> Find(Geometry<Point>? geometry)
    {
        var result = new List<GeometryProblem>();

        if (geometry is null || geometry.IsNullOrEmpty())
            return result;

        var isRingBase = geometry.IsRingBase();

        var validation = GeometryValidator.Validate(new Feature<Point>(geometry));

        foreach (var issue in validation?.Issues ?? Enumerable.Empty<GeometryIssue<Point>>())
        {
            if (issue.Kind is GeometryIssueKind.WrongRingOrientation or GeometryIssueKind.NoGeometry)
                continue;

            var (polygon, part) = geometry.Type switch
            {
                GeometryType.MultiPolygon => (issue.PartIndex, issue.RingIndex ?? 0),
                GeometryType.Polygon => ((int?)null, issue.RingIndex ?? 0),
                _ => ((int?)null, issue.PartIndex ?? 0)
            };

            var points = LeafAt(geometry, polygon, part)?.Points;

            int? point = issue.Kind switch
            {
                GeometryIssueKind.RepeatedPoint => FirstRepeat(points, isRingBase),
                GeometryIssueKind.InvalidCoordinate => FirstInvalid(points),
                _ => null
            };

            result.Add(Make(GeometryIssueTexts.KindTitle(issue.Kind), geometry, polygon, part, point));
        }

        foreach (var (polygon, part, leaf) in Leaves(geometry))
        {
            if (FirstCrossing(leaf.Points, isRingBase) is int crossing)
                result.Add(Make(L("geometryIssue_kind_selfCrossing"), geometry, polygon, part, crossing));
        }

        foreach (var (polygon, rings) in Polygons(geometry))
        {
            if (rings.Count < 2 || rings[0].Points is not { Count: >= 3 })
                continue;

            for (int r = 1; r < rings.Count; r++)
            {
                var outside = rings[r].Points?.FindIndex(p => !TopologyUtility.IsPointInRing(rings[0], p));

                if (outside is >= 0)
                    result.Add(Make(L("geometryIssue_kind_holeOutside"), geometry, polygon, r, outside));
            }
        }

        return result;
    }

    private static GeometryProblem Make(string title, Geometry<Point> geometry, int? polygon, int part, int? point)
        => new(title, polygon, part, point) { Where = WhereText(geometry, polygon, part, point) };

    private static string WhereText(Geometry<Point> geometry, int? polygon, int part, int? point)
    {
        var names = new List<string>();

        if (polygon is int p)
            names.Add(string.Format(L("geometryDetails_tree_polygon"), p + 1));

        if (geometry.IsRingBase())
            names.Add(part == 0 ? L("geometryDetails_tree_outerRing") : string.Format(L("geometryDetails_tree_hole"), part));
        else if (geometry.Points is null)
            names.Add(string.Format(L("geometryDetails_tree_part"), part + 1));

        if (point is int i)
            names.Add(string.Format(L("geometryDetails_tree_point"), i + 1));

        return string.Join(" · ", names);
    }

    private static Geometry<Point>? LeafAt(Geometry<Point> geometry, int? polygon, int part)
    {
        var owner = geometry;

        if (polygon is int p)
        {
            if (owner.Geometries is null || p < 0 || p >= owner.Geometries.Count)
                return null;

            owner = owner.Geometries[p];
        }

        if (owner.Points is not null)
            return owner;

        return owner.Geometries is not null && part >= 0 && part < owner.Geometries.Count ? owner.Geometries[part] : null;
    }

    private static IEnumerable<(int? Polygon, int Part, Geometry<Point> Leaf)> Leaves(Geometry<Point> geometry)
    {
        if (geometry.Points is not null)
        {
            yield return (null, 0, geometry);
            yield break;
        }

        for (int i = 0; i < (geometry.Geometries?.Count ?? 0); i++)
        {
            var child = geometry.Geometries![i];

            if (child.Points is not null)
            {
                yield return (null, i, child);
                continue;
            }

            for (int r = 0; r < (child.Geometries?.Count ?? 0); r++)
                if (child.Geometries![r].Points is not null)
                    yield return (i, r, child.Geometries[r]);
        }
    }

    private static IEnumerable<(int? Polygon, List<Geometry<Point>> Rings)> Polygons(Geometry<Point> geometry)
    {
        if (geometry.Type == GeometryType.Polygon && geometry.Geometries is not null)
            yield return (null, geometry.Geometries);

        if (geometry.Type == GeometryType.MultiPolygon && geometry.Geometries is not null)
            for (int p = 0; p < geometry.Geometries.Count; p++)
                if (geometry.Geometries[p].Geometries is { } rings)
                    yield return (p, rings);
    }

    private static int? FirstRepeat(List<Point>? points, bool isRing)
    {
        if (points is null || points.Count < 2)
            return null;

        var last = isRing ? points.Count : points.Count - 1;

        for (int i = 0; i < last; i++)
        {
            var next = points[(i + 1) % points.Count];

            if (points[i].X == next.X && points[i].Y == next.Y)
                return (i + 1) % points.Count;
        }

        return null;
    }

    private static int? FirstInvalid(List<Point>? points)
    {
        var index = points?.FindIndex(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y)) ?? -1;

        return index >= 0 ? index : null;
    }

    /// <summary>The first point of an edge that crosses another edge of the same line or ring (not one next to it).</summary>
    private static int? FirstCrossing(List<Point>? points, bool isRing)
    {
        if (points is null || points.Count < 4 || points.Count > MaxPointsForCrossingSearch)
            return null;

        var edges = isRing ? points.Count : points.Count - 1;

        for (int i = 0; i < edges; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];

            for (int j = i + 2; j < edges; j++)
            {
                // the closing edge of a ring is next to the first one
                if (isRing && i == 0 && j == edges - 1)
                    continue;

                if (Cross(a, b, points[j], points[(j + 1) % points.Count]))
                    return i;
            }
        }

        return null;
    }

    /// <summary>True when the two edges cross each other: each has the ends of the other on its two sides.</summary>
    private static bool Cross(Point a, Point b, Point c, Point d)
    {
        static double Side(Point p, Point q, Point r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);

        var d1 = Side(a, b, c);
        var d2 = Side(a, b, d);
        var d3 = Side(c, d, a);
        var d4 = Side(c, d, b);

        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }
}
