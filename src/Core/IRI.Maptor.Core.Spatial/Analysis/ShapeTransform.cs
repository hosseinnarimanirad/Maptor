using System;

using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// A geometry moved by a vector or turned round a point, as a shape is moved or turned on a plan. Coordinates are
/// flat (a projected SRS such as Web Mercator, which keeps angles, so a turn on the map is the same turn on the
/// ground); the order of the parts and points is kept, and so is the SRID.
/// </summary>
public static class ShapeTransform
{
    /// <summary><paramref name="geometry"/> with every point moved by (<paramref name="dx"/>, <paramref name="dy"/>), in coordinate units.</summary>
    public static Geometry<T> Move<T>(Geometry<T> geometry, double dx, double dy) where T : IPoint, new()
    {
        if (geometry is null)
            throw new ArgumentNullException(nameof(geometry));

        return geometry.Transform(p => new T { X = p.X + dx, Y = p.Y + dy }, geometry.Srid);
    }

    /// <summary>
    /// <paramref name="geometry"/> turned round <paramref name="pivot"/> by <paramref name="degrees"/>: positive is
    /// clockwise, as a bearing grows (north up, east to the right).
    /// </summary>
    public static Geometry<T> Rotate<T>(Geometry<T> geometry, T pivot, double degrees) where T : IPoint, new()
    {
        if (geometry is null)
            throw new ArgumentNullException(nameof(geometry));

        return geometry.Transform(p => Rotate(p, pivot, degrees), geometry.Srid);
    }

    /// <summary><paramref name="point"/> turned round <paramref name="pivot"/> by <paramref name="degrees"/>, clockwise for a positive angle.</summary>
    public static T Rotate<T>(T point, T pivot, double degrees) where T : IPoint, new()
    {
        var radians = -degrees * Math.PI / 180;

        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);

        var x = point.X - pivot.X;
        var y = point.Y - pivot.Y;

        return new T { X = pivot.X + x * cos - y * sin, Y = pivot.Y + x * sin + y * cos };
    }
}
