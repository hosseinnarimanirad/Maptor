using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>Writes a geometry as a GML 3.1.1 element (<c>pos</c>/<c>posList</c>, <c>exterior</c>).</summary>
public static class Gml3Writer
{
    /// <summary>
    /// The geometry as one GML element with the <c>gml</c> prefix; an empty string for an empty geometry.
    /// <paramref name="includeSrid"/> adds an <c>srsName</c> attribute (coordinates stay in x, y order).
    /// </summary>
    public static string AsGml3(IGeometry geometry, bool includeSrid = false)
        => GmlGeometryWriter.Write(geometry, GmlDialect.Gml3, includeSrid);
}
