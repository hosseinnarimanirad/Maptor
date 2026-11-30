using System.Collections.Generic;
using System.Linq;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// A geometry as GML states it: a type, its coordinate tuples, and its parts. It sits between the XML
/// and <see cref="Geometry{T}"/>, so reading XML and choosing the point type are two separate jobs.
/// </summary>
internal sealed class GmlShape
{
    public GmlShape(GeometryType type, List<double[]>? coordinates = null, List<GmlShape>? parts = null)
    {
        Type = type;
        Coordinates = coordinates ?? new List<double[]>();
        Parts = parts ?? new List<GmlShape>();
    }

    public GeometryType Type { get; }

    /// <summary>X, Y and optionally Z of each position; used by points and line strings (rings included).</summary>
    public List<double[]> Coordinates { get; }

    /// <summary>Rings of a polygon, members of a multi-geometry.</summary>
    public List<GmlShape> Parts { get; }

    public bool IsEmpty => Coordinates.Count == 0 && Parts.All(p => p.IsEmpty);

    /// <summary>True when every position carries a third value.</summary>
    public bool HasZ => !IsEmpty && Coordinates.All(c => c.Length >= 3) && Parts.All(p => p.IsEmpty || p.HasZ);

    /// <summary>The geometry with Z (<see cref="PointZ"/>) when every position has one, otherwise 2D (<see cref="Point"/>).</summary>
    public IGeometry ToGeometry(int srid)
    {
        if (IsEmpty)
            return Geometry<Point>.Empty;

        return HasZ
            ? Build(this, srid, c => new PointZ { X = c[0], Y = c[1], Z = c[2] })
            : Build(this, srid, c => new Point(c[0], c[1]));
    }

    private static Geometry<T> Build<T>(GmlShape shape, int srid, System.Func<double[], T> toPoint) where T : IPoint, new()
    {
        if (shape.Type is GeometryType.Point or GeometryType.LineString)
            return Geometry<T>.Create(shape.Coordinates.Select(toPoint).ToList(), shape.Type, srid);

        if (shape.Type == GeometryType.MultiPoint && shape.Parts.Count == 0)
            return Geometry<T>.Create(shape.Coordinates.Select(toPoint).ToList(), GeometryType.MultiPoint, srid);

        return Geometry<T>.Create(shape.Parts.Select(p => Build(p, srid, toPoint)).ToList(), shape.Type, srid);
    }
}
