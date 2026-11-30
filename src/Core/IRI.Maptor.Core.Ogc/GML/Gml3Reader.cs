using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// Reads a GML 3 geometry element (<c>pos</c>/<c>posList</c>, <c>exterior</c>; namespaces 3.1 and 3.2). The element reader behind it also accepts the other dialect's spelling.
/// </summary>
public static class Gml3Reader
{
    /// <summary>
    /// Parses one geometry element. Returns <c>Geometry&lt;PointZ&gt;</c> when every position has a Z value,
    /// otherwise <c>Geometry&lt;Point&gt;</c>. When <paramref name="srid"/> is 0 it is taken from the element's
    /// <c>srsName</c>. Throws <see cref="System.FormatException"/> for text that is not a GML geometry.
    /// </summary>
    public static IGeometry Parse(string gmlString, int srid = 0) => GmlGeometryReader.Read(gmlString, srid, "GML 3");
}
