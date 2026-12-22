using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// Reads one GML geometry element into the library's geometry model. Elements are matched by local
/// name, so the GML 2, GML 3.1 and GML 3.2 namespaces (and no namespace at all) are all accepted,
/// with either spelling of rings (<c>outerBoundaryIs</c> / <c>exterior</c>), members
/// (<c>pointMember</c> / <c>pointMembers</c>, …) and coordinates (<c>coordinates</c> / <c>pos</c> / <c>posList</c>).
/// The GML 3 curves (<c>Curve</c>, <c>CompositeCurve</c>, <c>OrientableCurve</c>, a <c>Ring</c> of curves, a
/// <c>Surface</c> of patches) are read as the straight geometry that follows them (<see cref="GmlCurveReader"/>).
/// </summary>
internal static class GmlGeometryReader
{
    public static IGeometry Read(string gmlString, int srid, string dialectName)
    {
        if (string.IsNullOrWhiteSpace(gmlString))
            return Geometry<Point>.Empty;

        try
        {
            var root = XDocument.Parse(gmlString).Root;

            if (root is null)
                return Geometry<Point>.Empty;

            return ReadElement(root, srid, fallbackSrsName: null);
        }
        catch (Exception ex) when (ex is not FormatException)
        {
            throw new FormatException($"Failed to parse {dialectName} string: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// One geometry element. Its own <c>srsName</c> decides the SRID and the axis order; without one,
    /// <paramref name="fallbackSrsName"/> (e.g. the srsName of the feature collection's envelope) does, and
    /// without either <paramref name="srid"/> is used as given. A non-zero <paramref name="srid"/> always wins
    /// for the SRID itself.
    /// </summary>
    public static IGeometry ReadElement(XElement element, int srid, string? fallbackSrsName)
    {
        var srsName = (string?)element.Attribute("srsName") ?? fallbackSrsName;

        if (srid == 0)
            srid = ParseSrid(srsName);

        var shape = ReadShape(element, srid);

        if (IsLatitudeFirst(srsName, srid))
            SwapXY(shape);

        return shape.ToGeometry(srid);
    }

    /// <summary>True for the elements <see cref="ReadElement"/> reads, when they are in a GML namespace (or none).</summary>
    public static bool IsGeometryElement(XElement element)
    {
        var ns = element.Name.NamespaceName;

        if (ns.Length > 0 && !ns.StartsWith("http://www.opengis.net/gml", StringComparison.Ordinal))
            return false;

        return element.Name.LocalName is "Point" or "LineString" or "LinearRing" or "Polygon" or "MultiPoint"
            or "MultiLineString" or "MultiCurve" or "MultiPolygon" or "MultiSurface" or "MultiGeometry"
            or "Surface" or "PolygonPatch" || GmlCurveReader.IsCurveElement(element) && element.Name.LocalName != "Ring";
    }

    /// <summary>
    /// The EPSG code at the end of an srsName such as <c>EPSG:4326</c>,
    /// <c>http://www.opengis.net/gml/srs/epsg.xml#4326</c> or <c>urn:ogc:def:crs:EPSG::4326</c>; 0 when there is none.
    /// </summary>
    public static int ParseSrid(string? srsName)
    {
        if (string.IsNullOrWhiteSpace(srsName))
            return 0;

        var last = srsName!.Split('#', ':', '/').Last();

        return int.TryParse(last, out var srid) ? srid : 0;
    }

    /// <summary>
    /// The URN and URL forms of srsName (<c>urn:ogc:def:crs:EPSG::4326</c>,
    /// <c>http://www.opengis.net/def/crs/EPSG/0/4326</c>) follow the axis order of the EPSG registry, which is
    /// latitude, longitude for geographic systems. The older forms (<c>EPSG:4326</c>, <c>…/epsg.xml#4326</c>)
    /// are longitude, latitude.
    /// </summary>
    private static bool IsLatitudeFirst(string? srsName, int srid)
    {
        if (string.IsNullOrWhiteSpace(srsName) || srid <= 0)
            return false;

        var followsRegistry = srsName!.StartsWith("urn:", StringComparison.OrdinalIgnoreCase)
            || srsName.IndexOf("/def/crs/", StringComparison.OrdinalIgnoreCase) >= 0;

        return followsRegistry && SrsBase.Create(srid) is NoProjection;
    }

    private static void SwapXY(GmlShape shape)
    {
        foreach (var c in shape.Coordinates)
            (c[0], c[1]) = (c[1], c[0]);

        foreach (var part in shape.Parts)
            SwapXY(part);
    }

    // srid: only for the tolerance at which the arcs of a curve are followed
    private static GmlShape ReadShape(XElement element, int srid)
    {
        switch (element.Name.LocalName)
        {
            case "Point":
                return new GmlShape(GeometryType.Point, ReadCoordinates(element).Take(1).ToList());

            case "LineString":
            case "LinearRing":
                return new GmlShape(GeometryType.LineString, ReadCoordinates(element));

            case "Polygon":
            case "PolygonPatch":
                return ReadPolygon(element, srid);

            case "Surface":
                return ReadSurface(element, srid);

            case "MultiPoint":
                return ReadMulti(element, GeometryType.MultiPoint, srid, "pointMember", "pointMembers");

            case "MultiLineString":
            case "MultiCurve":
                return ReadMulti(element, GeometryType.MultiLineString, srid, "lineStringMember", "curveMember", "curveMembers");

            case "MultiPolygon":
            case "MultiSurface":
                return ReadMulti(element, GeometryType.MultiPolygon, srid, "polygonMember", "surfaceMember", "surfaceMembers");

            case "MultiGeometry":
                return ReadMulti(element, GeometryType.GeometryCollection, srid, "geometryMember", "geometryMembers");

            default:
                // a curve is read as the line that follows it
                if (GmlCurveReader.IsCurveElement(element))
                    return new GmlShape(GeometryType.LineString, GmlCurveReader.Read(element, srid));

                throw new FormatException($"'{element.Name.LocalName}' is not a GML geometry element this reader supports.");
        }
    }

    // a Surface is its patches: one polygon, or several
    private static GmlShape ReadSurface(XElement surface, int srid)
    {
        var patches = surface.Elements()
            .Where(e => e.Name.LocalName == "patches")
            .SelectMany(p => p.Elements())
            .Select(patch => ReadShape(patch, srid))
            .ToList();

        return patches.Count == 1 ? patches[0] : new GmlShape(GeometryType.MultiPolygon, parts: patches);
    }

    private static GmlShape ReadPolygon(XElement polygon, int srid)
    {
        var rings = new List<GmlShape>();

        // the outer ring comes first, whatever order the file has them in
        foreach (var names in new[] { new[] { "exterior", "outerBoundaryIs" }, new[] { "interior", "innerBoundaryIs" } })
        {
            foreach (var boundary in polygon.Elements().Where(e => names.Contains(e.Name.LocalName)))
            {
                // a LinearRing, or a Ring made of curves, which is read as the ring that follows them
                var ring = boundary.Elements().FirstOrDefault(e => e.Name.LocalName is "LinearRing" or "Ring")
                    ?? throw new FormatException($"'{boundary.Name.LocalName}' holds no LinearRing.");

                var positions = ring.Name.LocalName == "Ring" ? GmlCurveReader.Read(ring, srid) : ReadCoordinates(ring);

                rings.Add(new GmlShape(GeometryType.LineString, WithoutClosingPoint(positions)));
            }
        }

        return new GmlShape(GeometryType.Polygon, parts: rings);
    }

    private static GmlShape ReadMulti(XElement element, GeometryType type, int srid, params string[] memberNames)
    {
        var parts = element.Elements()
            .Where(e => memberNames.Contains(e.Name.LocalName))
            .SelectMany(member => member.Elements())
            .Select(member => ReadShape(member, srid))
            // a Surface of several patches among the members of a MultiSurface: its polygons, not a multi polygon inside one
            .SelectMany(part => type == GeometryType.MultiPolygon && part.Type == GeometryType.MultiPolygon ? part.Parts : new List<GmlShape> { part })
            .ToList();

        return new GmlShape(type, parts: parts);
    }

    /// <summary>The positions directly inside a Point, LineString or LinearRing, in whichever element they are given.</summary>
    internal static List<double[]> ReadCoordinates(XElement geometry)
    {
        var result = new List<double[]>();

        foreach (var child in geometry.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "posList":
                    result.AddRange(GmlCoordinateText.ParsePositionList(child.Value, Dimension(child) ?? 2));
                    break;

                case "pos":
                    result.Add(GmlCoordinateText.ParsePosition(child.Value));
                    break;

                case "coordinates":
                    result.AddRange(GmlCoordinateText.ParseCoordinates(child));
                    break;

                case "coord":
                    result.Add(new[] { "X", "Y", "Z" }
                        .Select(n => child.Elements().FirstOrDefault(e => e.Name.LocalName == n))
                        .Where(e => e != null)
                        .Select(e => GmlCoordinateText.ParsePosition(e!.Value)[0])
                        .ToArray());
                    break;

                case "pointProperty":
                case "pointRep":
                    result.AddRange(child.Elements().Where(e => e.Name.LocalName == "Point").SelectMany(ReadCoordinates));
                    break;
            }
        }

        if (result.Any(c => c.Length < 2))
            throw new FormatException($"A position inside '{geometry.Name.LocalName}' has fewer than two values.");

        return result;
    }

    /// <summary>The srsDimension of a position list: on the element itself, or on the nearest geometry above it.</summary>
    private static int? Dimension(XElement element)
    {
        for (var e = element; e != null; e = e.Parent)
        {
            if (int.TryParse((string?)e.Attribute("srsDimension"), out var dimension))
                return dimension;
        }

        return null;
    }

    /// <summary>GML repeats a ring's first position at its end; the library's rings do not.</summary>
    private static List<double[]> WithoutClosingPoint(List<double[]> ring)
    {
        if (ring.Count > 1 && ring[0].SequenceEqual(ring[ring.Count - 1]))
            ring.RemoveAt(ring.Count - 1);

        return ring;
    }
}
