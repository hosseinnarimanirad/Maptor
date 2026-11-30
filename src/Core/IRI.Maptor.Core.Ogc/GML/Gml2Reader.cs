using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// Reads a GML 2.1.2 geometry element (<c>coordinates</c>, <c>outerBoundaryIs</c>). The element reader behind it also accepts the other dialect's spelling.
/// </summary>
public static class Gml2Reader
{
    /// <summary>
    /// Parses one geometry element. Returns <c>Geometry&lt;PointZ&gt;</c> when every position has a Z value,
    /// otherwise <c>Geometry&lt;Point&gt;</c>. When <paramref name="srid"/> is 0 it is taken from the element's
    /// <c>srsName</c>. Throws <see cref="System.FormatException"/> for text that is not a GML geometry.
    /// </summary>
    public static IGeometry Parse(string gmlString, int srid = 0) => GmlGeometryReader.Read(gmlString, srid, "GML 2");
}
