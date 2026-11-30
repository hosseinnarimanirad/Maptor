using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>The words in which GML 2 and GML 3 differ; the structure of a geometry is the same in both.</summary>
internal sealed class GmlDialect
{
    public static readonly GmlDialect Gml2 = new GmlDialect
    {
        UsesPositionLists = false,
        OuterRing = "outerBoundaryIs",
        InnerRing = "innerBoundaryIs",
        MultiLineString = "MultiLineString",
        MultiPolygon = "MultiPolygon",
        PointMember = "pointMember",
        LineStringMember = "lineStringMember",
        PolygonMember = "polygonMember",
        OneMemberElementForAll = false,
    };

    /// <summary>GML 3.1.1, in the same shape SQL Server's <c>AsGml()</c> gives.</summary>
    public static readonly GmlDialect Gml3 = new GmlDialect
    {
        UsesPositionLists = true,
        OuterRing = "exterior",
        InnerRing = "interior",
        MultiLineString = "MultiCurve",
        MultiPolygon = "MultiSurface",
        PointMember = "pointMembers",
        LineStringMember = "curveMembers",
        PolygonMember = "surfaceMembers",
        OneMemberElementForAll = true,
    };

    /// <summary>True: <c>pos</c>/<c>posList</c>; false: <c>coordinates</c>.</summary>
    public bool UsesPositionLists { get; private set; }
    public string OuterRing { get; private set; } = string.Empty;
    public string InnerRing { get; private set; } = string.Empty;
    public string MultiLineString { get; private set; } = string.Empty;
    public string MultiPolygon { get; private set; } = string.Empty;
    public string PointMember { get; private set; } = string.Empty;
    public string LineStringMember { get; private set; } = string.Empty;
    public string PolygonMember { get; private set; } = string.Empty;

    /// <summary>True: one member element holds every part; false: one member element per part.</summary>
    public bool OneMemberElementForAll { get; private set; }
}

/// <summary>Writes a geometry as one GML element, in the given dialect.</summary>
internal static class GmlGeometryWriter
{
    private static readonly XNamespace Gml = "http://www.opengis.net/gml";

    /// <summary>Writes a <see cref="Geometry{T}"/> whose point type is only known at run time.</summary>
    public static string Write(IGeometry geometry, GmlDialect dialect, bool includeSrid)
    {
        if (geometry is null)
            throw new ArgumentNullException(nameof(geometry));

        var type = geometry.GetType();

        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Geometry<>))
            throw new ArgumentException($"Geometry must be of type Geometry<T>. Actual type: {type.FullName}", nameof(geometry));

        var method = typeof(GmlGeometryWriter)
            .GetMethod(nameof(WriteTyped), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type.GetGenericArguments()[0]);

        try
        {
            return (string)method.Invoke(null, new object[] { geometry, dialect, includeSrid })!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            // show the caller the real error, not the reflection wrapper
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static string WriteTyped<T>(Geometry<T> geometry, GmlDialect dialect, bool includeSrid) where T : IPoint, new()
    {
        if (geometry is null || !geometry.HasAnyPoint())
            return string.Empty;

        var withZ = typeof(IHasZ).IsAssignableFrom(typeof(T));

        var root = Element(geometry, dialect, withZ);

        root.Add(new XAttribute(XNamespace.Xmlns + "gml", Gml.NamespaceName));

        if (includeSrid && geometry.Srid > 0)
            root.Add(new XAttribute("srsName", $"http://www.opengis.net/gml/srs/epsg.xml#{geometry.Srid}"));

        return root.ToString(SaveOptions.DisableFormatting);
    }

    private static XElement Element<T>(Geometry<T> geometry, GmlDialect dialect, bool withZ) where T : IPoint, new()
    {
        switch (geometry.Type)
        {
            case GeometryType.Point:
                return new XElement(Gml + "Point", Coordinates(geometry.Points.Take(1), dialect, withZ, single: true));

            case GeometryType.LineString:
                return new XElement(Gml + "LineString", Coordinates(geometry.Points, dialect, withZ));

            case GeometryType.Polygon:
                return new XElement(Gml + "Polygon",
                    geometry.Geometries.Select((ring, index) =>
                        new XElement(Gml + (index == 0 ? dialect.OuterRing : dialect.InnerRing),
                            new XElement(Gml + "LinearRing", Coordinates(Closed(ring.Points), dialect, withZ)))));

            case GeometryType.MultiPoint:
                return Multi("MultiPoint", dialect.PointMember, geometry, dialect, withZ);

            case GeometryType.MultiLineString:
                return Multi(dialect.MultiLineString, dialect.LineStringMember, geometry, dialect, withZ);

            case GeometryType.MultiPolygon:
                return Multi(dialect.MultiPolygon, dialect.PolygonMember, geometry, dialect, withZ);

            default:
                throw new NotImplementedException($"GML writing is not supported for geometry type {geometry.Type}");
        }
    }

    private static XElement Multi<T>(string name, string memberName, Geometry<T> geometry, GmlDialect dialect, bool withZ) where T : IPoint, new()
    {
        var parts = geometry.Geometries.Where(g => g.HasAnyPoint()).Select(g => Element(g, dialect, withZ)).ToList();

        return dialect.OneMemberElementForAll
            ? new XElement(Gml + name, new XElement(Gml + memberName, parts))
            : new XElement(Gml + name, parts.Select(p => new XElement(Gml + memberName, p)));
    }

    private static XElement Coordinates<T>(IEnumerable<T> points, GmlDialect dialect, bool withZ, bool single = false) where T : IPoint
    {
        if (!dialect.UsesPositionLists)
            return new XElement(Gml + "coordinates", GmlCoordinateText.FormatCoordinates(points, withZ));

        var element = new XElement(Gml + (single ? "pos" : "posList"), GmlCoordinateText.FormatPositionList(points, withZ));

        // without this a reader takes a list of 3D positions for pairs
        if (withZ)
            element.Add(new XAttribute("srsDimension", "3"));

        return element;
    }

    /// <summary>GML repeats a ring's first position at its end; the library's rings do not.</summary>
    private static List<T> Closed<T>(List<T> ring) where T : IPoint
    {
        if (ring is null || ring.Count == 0)
            return ring ?? new List<T>();

        var first = ring[0];
        var last = ring[ring.Count - 1];

        var closed = first.X == last.X && first.Y == last.Y
            && (!(first is IHasZ fz && last is IHasZ lz) || fz.Z == lz.Z);

        return closed ? ring : new List<T>(ring) { first };
    }
}
