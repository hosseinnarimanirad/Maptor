using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>Writes a geometry as a GML 2.1.2 element (<c>coordinates</c>, <c>outerBoundaryIs</c>).</summary>
public static class Gml2Writer
{
    /// <summary>
    /// The geometry as one GML element with the <c>gml</c> prefix; an empty string for an empty geometry.
    /// <paramref name="includeSrid"/> adds an <c>srsName</c> attribute (coordinates stay in x, y order).
    /// </summary>
    public static string AsGml2(IGeometry geometry, bool includeSrid = false)
        => GmlGeometryWriter.Write(geometry, GmlDialect.Gml2, includeSrid);
}
