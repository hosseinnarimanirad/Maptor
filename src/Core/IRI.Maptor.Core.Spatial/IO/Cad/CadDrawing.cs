using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Cad;

/// <summary>
/// What a CAD file reader hands to <see cref="CadFeatureBuilder"/>: the layer colors, the block
/// definitions and the entities of the drawing, in file order. It is the meeting point of the
/// format readers (DXF text, DWG binary): a reader only decodes its format into this model.
/// </summary>
internal class CadDrawing
{
    /// <summary>
    /// Layer name → #RRGGBB (see <see cref="CadColor.OfLayer"/>). Layer names are case-insensitive.
    /// </summary>
    public Dictionary<string, string> LayerColors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Block name → definition. Block names are case-insensitive.
    /// </summary>
    public Dictionary<string, CadBlock> Blocks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The entities of the drawing itself (model space), in file order.
    /// </summary>
    public List<CadEntity> Entities = new();
}

/// <summary>
/// One entity of the drawing: its CAD context plus the one payload its type carries.
/// </summary>
internal class CadEntity
{
    /// <summary>
    /// Entity type by its DXF name (LINE, LWPOLYLINE, INSERT, TEXT, ...).
    /// </summary>
    public string Type = string.Empty;

    public string Layer = "0";

    /// <summary>
    /// AutoCAD Color Index of the entity; 0 = ByBlock, 256 = ByLayer, null = not given.
    /// </summary>
    public int? Aci;

    /// <summary>
    /// 24-bit true color (0xRRGGBB) of the entity, when it has one.
    /// </summary>
    public int? TrueColor;

    /// <summary>
    /// The geometry of a drawable, text, leader, hatch or wipeout entity, already in world
    /// coordinates; null when the entity is malformed or degenerate.
    /// </summary>
    public Geometry<Point>? Geometry;

    /// <summary>
    /// Text content of TEXT/MTEXT/ATTRIB.
    /// </summary>
    public string? Text;

    /// <summary>
    /// The block reference of an INSERT.
    /// </summary>
    public CadInsert? Insert;

    /// <summary>
    /// The anonymous block that holds the drawn geometry of a DIMENSION.
    /// </summary>
    public string? BlockName;
}

/// <summary>
/// A block definition: geometry in block-local coordinates plus any nested block references,
/// expanded lazily on INSERT. Of the entities inside a block only the drawable ones
/// (<see cref="CadEntityTypes.IsDrawable"/>) and INSERT are kept.
/// </summary>
internal class CadBlock
{
    public string Name = string.Empty;

    public double BaseX, BaseY;

    public List<Geometry<Point>> LocalGeometries = new();

    public List<CadInsert> NestedInserts = new();
}

/// <summary>
/// A block reference: which block to place, where, and how it is scaled/rotated.
/// Columns/rows describe MINSERT arrays (a grid of copies).
/// </summary>
internal class CadInsert
{
    public string BlockName = string.Empty;

    public double X, Y;                       // insertion point (in the insert's OCS)

    public double ScaleX = 1, ScaleY = 1;     // negative = mirrored

    public double RotationDeg;

    /// <summary>
    /// True when the insert lies on a plane whose normal is (0,0,-1): its X values are mirrored.
    /// </summary>
    public bool IsMirrored;

    public int Columns = 1, Rows = 1;         // MINSERT

    public double ColumnSpacing, RowSpacing;  // MINSERT
}

/// <summary>
/// Which entity types are what, by DXF name.
/// </summary>
internal static class CadEntityTypes
{
    /// <summary>
    /// The entities that are plain geometry: the only ones (besides INSERT) kept inside a block.
    /// </summary>
    public static bool IsDrawable(string entityType) => entityType is
        "POINT" or "LINE" or "LWPOLYLINE" or "POLYLINE" or "CIRCLE" or "ARC" or "ELLIPSE" or "SPLINE" or
        "SOLID" or "TRACE" or "3DFACE";

    /// <summary>
    /// SOLID/TRACE are filled 2D shapes used almost exclusively for arrowheads and hatching
    /// decoration; 3DFACE is a 3D visualization facet (TIN/model surface), not a mapped feature.
    /// </summary>
    public static bool IsAnnotation(string entityType) => entityType is "SOLID" or "TRACE" or "3DFACE";

    /// <summary>
    /// DEFPOINTS is AutoCAD's non-plotting layer holding dimension definition points.
    /// </summary>
    public static bool IsAnnotationLayer(string layerName) =>
        layerName.Equals("DEFPOINTS", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Turns CAD color values into #RRGGBB.
/// </summary>
internal static class CadColor
{
    /// <summary>
    /// Color of a layer: its true color, else its ACI color. A negative ACI (layer switched off)
    /// keeps its color with the sign stripped. Null when the layer defines no usable color.
    /// </summary>
    public static string? OfLayer(int? aci, int? trueColor)
    {
        if (trueColor.HasValue)
            return $"#{trueColor.Value & 0xFFFFFF:X6}";

        if (aci.HasValue && Math.Abs(aci.Value) is >= 1 and <= 255)
            return Dxf.DxfAciColor.ToHex(Math.Abs(aci.Value));

        return null;
    }

    /// <summary>
    /// Color of an entity: its true color wins over an explicit ACI color; 0 (ByBlock),
    /// 256 (ByLayer) and negative values fall back to the color of the entity's layer.
    /// </summary>
    public static string? OfEntity(CadEntity entity, Dictionary<string, string> layerColors)
    {
        if (entity.TrueColor.HasValue)
            return $"#{entity.TrueColor.Value & 0xFFFFFF:X6}";

        if (entity.Aci is > 0 and < 256)
            return Dxf.DxfAciColor.ToHex(entity.Aci.Value);

        return layerColors.TryGetValue(entity.Layer, out var layerColor) ? layerColor : null;
    }
}
