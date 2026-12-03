using System;
using System.Collections.Generic;
using System.Globalization;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// The order in which features get their labels: the first placed wins a contested place, so
/// the order decides which labels are left out. Nothing else.
/// </summary>
/// <remarks>
/// With a priority attribute, the feature with the higher value comes first (a value that is
/// missing or not a number comes last). Then, and without one, the larger feature comes first:
/// a polygon by its area, a line by its length, both as drawn. Features that are equal keep their
/// order in the data, so a layer of points with no priority keeps its order exactly.
/// </remarks>
public static class LabelOrder
{
    /// <summary>
    /// The indices of <paramref name="features"/> in label order; null when it is the data's own
    /// order (nothing to sort).
    /// </summary>
    public static int[]? Create(IReadOnlyList<Feature<Point>> features, string? priorityAttribute)
    {
        var count = features.Count;

        if (count < 2)
            return null;

        var hasPriority = !string.IsNullOrWhiteSpace(priorityAttribute);

        var priorities = hasPriority ? new double[count] : null;

        var sizes = new double[count];

        var allEqual = true;

        for (var i = 0; i < count; i++)
        {
            var feature = features[i];

            sizes[i] = feature?.TheGeometry is { } geometry ? GetSize(geometry) : 0;

            if (priorities is not null)
                priorities[i] = GetPriority(feature, priorityAttribute!);

            if (allEqual && i > 0 && (sizes[i] != sizes[0] || (priorities is not null && !priorities[i].Equals(priorities[0]))))
                allEqual = false;
        }

        if (allEqual)
            return null;

        var order = new int[count];

        for (var i = 0; i < count; i++)
            order[i] = i;

        Array.Sort(order, (a, b) =>
        {
            if (priorities is not null)
            {
                var byPriority = priorities[b].CompareTo(priorities[a]);

                if (byPriority != 0)
                    return byPriority;
            }

            var bySize = sizes[b].CompareTo(sizes[a]);

            // the index decides last: Array.Sort is not stable on its own
            return bySize != 0 ? bySize : a.CompareTo(b);
        });

        return order;
    }

    /// <summary>The size a label's priority goes by: a polygon's area, a line's length, nothing for a point.</summary>
    public static double GetSize(Geometry<Point> geometry)
    {
        switch (geometry.Type)
        {
            case GeometryType.Polygon:
                return GetPolygonArea(geometry);

            case GeometryType.MultiPolygon:
                return SumParts(geometry, GetPolygonArea);

            case GeometryType.LineString:
                return GetLineLength(geometry);

            case GeometryType.MultiLineString:
                return SumParts(geometry, GetLineLength);

            default:
                return 0;
        }
    }

    private static double GetPriority(Feature<Point>? feature, string attribute)
    {
        if (feature?.Attributes is null || !feature.Attributes.TryGetValue(attribute, out var value) || value is null)
            return double.NegativeInfinity;

        switch (value)
        {
            case double number:
                return double.IsNaN(number) ? double.NegativeInfinity : number;

            case IConvertible convertible when value is not string:
                try
                {
                    return convertible.ToDouble(CultureInfo.InvariantCulture);
                }
                catch (Exception)
                {
                    return double.NegativeInfinity;
                }

            default:
                return double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && !double.IsNaN(parsed)
                    ? parsed
                    : double.NegativeInfinity;
        }
    }

    private static double SumParts(Geometry<Point> geometry, Func<Geometry<Point>, double> size)
    {
        var sum = 0.0;

        if (geometry.Geometries is { } parts)
        {
            foreach (var part in parts)
                sum += size(part);
        }

        return sum;
    }

    // the outer ring's area less its holes'
    private static double GetPolygonArea(Geometry<Point> polygon)
    {
        if (polygon.Geometries is not { Count: > 0 } rings)
            return 0;

        var area = GetRingArea(rings[0].Points);

        for (var i = 1; i < rings.Count; i++)
            area -= GetRingArea(rings[i].Points);

        return Math.Max(0, area);
    }

    private static double GetRingArea(List<Point>? ring)
    {
        if (ring is not { Count: > 2 })
            return 0;

        var sum = 0.0;

        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            sum += (ring[j].X - ring[i].X) * (ring[j].Y + ring[i].Y);

        return Math.Abs(sum / 2);
    }

    private static double GetLineLength(Geometry<Point> line)
    {
        if (line.Points is not { Count: > 1 } points)
            return 0;

        var length = 0.0;

        for (var i = 1; i < points.Count; i++)
        {
            var dx = points[i].X - points[i - 1].X;
            var dy = points[i].Y - points[i - 1].Y;

            length += Math.Sqrt(dx * dx + dy * dy);
        }

        return length;
    }
}
