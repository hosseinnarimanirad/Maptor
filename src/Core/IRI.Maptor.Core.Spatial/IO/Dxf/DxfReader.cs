using System.Globalization;
using System.Text;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.IO.Cad;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.IO.Dxf;

/// <summary>
/// Result of DXF preview extraction: detected SRID from file and sample of coordinate points.
/// </summary>
public class DxfPreviewResult
{
    public int DetectedSrid { get; }

    public IReadOnlyList<Point> SamplePoints { get; }

    public DxfPreviewResult(int detectedSrid, IReadOnlyList<Point> samplePoints)
    {
        DetectedSrid = detectedSrid;
        SamplePoints = samplePoints ?? Array.Empty<Point>();
    }
}

/// <summary>
/// A geometry extracted from a DXF file together with the CAD context it came from:
/// the source DXF layer, the entity type, the resolved color and whether the entity
/// is drawing annotation (text, dimensions, leaders, arrowheads, ...) rather than a
/// real-world feature.
/// </summary>
public class DxfFeature
{
    public Geometry<Point> Geometry { get; set; } = Geometry<Point>.Empty;

    /// <summary>
    /// Name of the DXF layer the source entity was drawn on (group code 8).
    /// </summary>
    public string DxfLayerName { get; set; } = "0";

    /// <summary>
    /// DXF entity type of the source entity (LINE, LWPOLYLINE, INSERT, TEXT, ...).
    /// </summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>
    /// Resolved color as #RRGGBB: the entity's true color (420) or ACI color (62),
    /// falling back to the color of its DXF layer. Null when no color is defined anywhere.
    /// </summary>
    public string? Color { get; set; }

    /// <summary>
    /// Text content for TEXT/MTEXT/ATTRIB entities; null otherwise.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// True for CAD annotation/decoration — text, dimensions, leaders, SOLID/TRACE arrowheads,
    /// anonymous (*) block references and anything on the DEFPOINTS layer — as opposed to
    /// geometry representing real-world features.
    /// </summary>
    public bool IsAnnotation { get; set; }
}

/// <summary>
/// DXF (Drawing Exchange Format) reader for converting DXF files to Geometry types
/// </summary>
public class DxfReader
{
    /// <summary>
    /// Extracts preview data from a DXF file: detected SRID (if any) and up to maxSamplePoints coordinate pairs.
    /// The sample is taken from the same geometries <see cref="ReadFeatures(string, int?)"/> returns, so
    /// block content (drawings placed through an INSERT) is previewed exactly as it will be drawn.
    /// </summary>
    public static async Task<DxfPreviewResult> GetPreviewAsync(string filePath, int maxSamplePoints = 50)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("DXF file not found", filePath);

        var content = await File.ReadAllTextAsync(filePath);
        var lines = DxfEncoding.Decode(content).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

        var detectedSrid = ExtractSridFromDxf(lines);

        // the SRID only labels the geometries here; sample coordinates are the file's raw values
        var features = ReadFeatures(lines, detectedSrid > 0 ? detectedSrid : SridHelper.GeodeticWGS84);

        var samplePoints = ExtractSamplePoints(features, maxSamplePoints);

        return new DxfPreviewResult(detectedSrid, samplePoints);
    }

    public static async Task<List<Geometry<Point>>> ReadFromFile(string filePath, int? defaultSrid)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("DXF file not found", filePath);

        var content = await File.ReadAllTextAsync(filePath);
        return Read(content, defaultSrid);
    }

    public static List<Geometry<Point>> Read(string dxfContent, int? defaultSrid)
    {
        var features = ReadFeatures(dxfContent, defaultSrid);

        if (features.Count == 0)
            return [Geometry<Point>.Empty];

        return features.Select(f => f.Geometry).ToList();
    }

    public static async Task<List<DxfFeature>> ReadFeaturesFromFile(string filePath, int? defaultSrid)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("DXF file not found", filePath);

        var content = await File.ReadAllTextAsync(filePath);
        return ReadFeatures(content, defaultSrid);
    }

    /// <summary>
    /// Reads DXF content into geometries carrying their CAD context (DXF layer, entity type,
    /// resolved color, annotation flag) so callers can separate real-world features from
    /// drawing annotation and expose the CAD context as feature attributes.
    /// </summary>
    public static List<DxfFeature> ReadFeatures(string dxfContent, int? defaultSrid)
    {
        if (string.IsNullOrWhiteSpace(dxfContent))
            return [];

        var lines = DxfEncoding.Decode(dxfContent).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

        return ReadFeatures(lines, defaultSrid);
    }

    private static List<DxfFeature> ReadFeatures(string[] lines, int? defaultSrid)
    {
        // Use detected SRID from DXF only when user did not provide one
        if (!defaultSrid.HasValue || defaultSrid == 0)
        {
            var detectedSrid = ExtractSridFromDxf(lines);
            if (detectedSrid > 0)
                defaultSrid = detectedSrid;
        }

        defaultSrid = defaultSrid ?? SridHelper.GeodeticWGS84;

        var drawing = new CadDrawing
        {
            LayerColors = ParseLayerColors(lines),
            Blocks = ParseBlocks(lines, defaultSrid.Value),
            Entities = ParseEntities(lines, defaultSrid.Value),
        };

        // blocks, annotation, colors and polygons with holes are the same for every CAD format
        return CadFeatureBuilder.Build(drawing, defaultSrid.Value);
    }

    /// <summary>
    /// Extracts SRID from spatial reference system information in DXF file
    /// Searches for GEOGCS or PROJCS WKT strings in XRECORD entities
    /// </summary>
    private static int ExtractSridFromDxf(string[] lines)
    {
        if (lines == null || lines.Length == 0)
            return 0;

        // Search for GEOGCS or PROJCS WKT strings
        // These typically appear in XRECORD entities where group code 1 contains the WKT string
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();

            // Look for WKT strings starting with GEOGCS or PROJCS
            if (line.StartsWith("GEOGCS", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("PROJCS", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    // Parse the WKT string to extract SRID
                    var prjFile = EsriPrjFile.Parse(line);
                    var detectedSrid = prjFile.Srid;

                    if (detectedSrid > 0)
                    {
                        return detectedSrid;
                    }
                }
                catch
                {
                    // If parsing fails, continue searching
                    continue;
                }
            }
        }

        return 0;
    }

    /// <summary>
    /// Takes up to maxSamplePoints vertices of the geometries the map will draw: real features
    /// first, then annotation. The insertion point of an anonymous block (*U, *D, ...) is skipped:
    /// it is drawing machinery (usually 0,0), not a location in the drawing.
    /// </summary>
    internal static List<Point> ExtractSamplePoints(List<DxfFeature> features, int maxSamplePoints)
    {
        return features
            .Where(f => !(f.EntityType == "INSERT" && f.IsAnnotation && f.Geometry.Type == GeometryType.Point))
            .OrderBy(f => f.IsAnnotation)
            .SelectMany(f => f.Geometry.GetAllPoints())
            .Take(maxSamplePoints)
            .ToList();
    }

    /// <summary>
    /// Decodes the ENTITIES section into CAD entities, in file order. An entity whose data is
    /// malformed is still listed, with no geometry; the feature builder leaves it out.
    /// </summary>
    private static List<CadEntity> ParseEntities(string[] lines, int srid)
    {
        var entities = new List<CadEntity>();

        // Find ENTITIES section
        int entitiesStart = -1;
        for (int i = 0; i < lines.Length - 1; i++)
        {
            if (lines[i].Trim() == "0" && lines[i + 1].Trim() == "SECTION")
            {
                if (i + 3 < lines.Length && lines[i + 2].Trim() == "2" && lines[i + 3].Trim() == "ENTITIES")
                {
                    entitiesStart = i + 4;
                    break;
                }
            }
        }

        if (entitiesStart == -1)
            return entities;

        // Parse entities
        int i_entity = entitiesStart;
        while (i_entity < lines.Length)
        {
            if (lines[i_entity].Trim() == "0")
            {
                i_entity++;
                if (i_entity >= lines.Length)
                    break;

                var entityType = lines[i_entity].Trim();

                if (entityType == "ENDSEC" || entityType == "EOF")
                    break;

                var entity = ScanEntityHeader(lines, i_entity, entityType);

                if (entityType == "INSERT")
                {
                    entity.Insert = ParseInsert(lines, ref i_entity);
                    entities.Add(entity);
                }
                else if (entityType == "TEXT" || entityType == "MTEXT" || entityType == "ATTRIB")
                {
                    // TEXT/ATTRIB insertion points are OCS, MTEXT's is WCS
                    (entity.Geometry, entity.Text) = ParseTextEntity(lines, ref i_entity, srid, applyOcs: entityType != "MTEXT");
                    entities.Add(entity);
                }
                else if (entityType == "LEADER")
                {
                    entity.Geometry = ParseLeader(lines, ref i_entity, srid);
                    entities.Add(entity);
                }
                else if (entityType == "HATCH")
                {
                    entity.Geometry = ParseHatch(lines, ref i_entity, srid);
                    entities.Add(entity);
                }
                else if (entityType == "WIPEOUT")
                {
                    entity.Geometry = ParseWipeout(lines, ref i_entity, srid);
                    entities.Add(entity);
                }
                else if (entityType == "DIMENSION")
                {
                    // A DIMENSION renders through an anonymous block (group 2)
                    entity.BlockName = ParseDimensionBlockName(lines, ref i_entity);
                    entities.Add(entity);
                }
                else if (TryParseDrawableEntity(entityType, lines, ref i_entity, srid, out var geometry))
                {
                    entity.Geometry = geometry;
                    entities.Add(entity);
                }
                else if (entityType == "SEQEND")
                {
                    // the end of the attributes of an INSERT
                    SkipToNextEntity(lines, ref i_entity);
                }
                else
                {
                    // Skip unknown entity
                    i_entity++;
                }
            }
            else
            {
                i_entity++;
            }
        }

        return entities;
    }

    /// <summary>
    /// Moves from the type line of an entity to the "0" group code that starts the next one, reading the
    /// entity's own data as code/value pairs. SEQEND needs this: its last pair is usually its layer, and
    /// the name of the default layer is "0". Looking for the next line that says "0" stops on that layer
    /// name, and the real marker after it is then taken for an entity type, so the next entity is lost.
    /// </summary>
    private static void SkipToNextEntity(string[] lines, ref int index)
    {
        index++; // past the type line

        while (index < lines.Length - 1 && lines[index].Trim() != "0")
            index += 2;
    }

    /// <summary>
    /// Starts the entity at <paramref name="index"/> (positioned at the entity type value) with the
    /// group codes shared by every DXF entity: 8 (layer), 62 (ACI color), 420 (true color). Nothing
    /// is consumed. Stops at the next group 0, so for POLYLINE only the header, where these codes
    /// live, is inspected.
    /// </summary>
    private static CadEntity ScanEntityHeader(string[] lines, int index, string entityType)
    {
        var entity = new CadEntity { Type = entityType };

        for (int i = index + 1; i < lines.Length - 1; i += 2)
        {
            var groupCode = lines[i].Trim();

            if (groupCode == "0")
                break;

            var value = lines[i + 1].Trim();

            switch (groupCode)
            {
                case "8":
                    entity.Layer = value;
                    break;

                case "62":
                    if (int.TryParse(value, out var colorIndex))
                        entity.Aci = colorIndex;
                    break;

                case "420":
                    if (int.TryParse(value, out var rgb))
                        entity.TrueColor = rgb;
                    break;
            }
        }

        return entity;
    }

    /// <summary>
    /// Parses the LAYER table (TABLES section) into a layer name → #RRGGBB lookup. A negative
    /// color (layer switched off) keeps its color with the sign stripped. Returns an empty
    /// dictionary when the section is absent.
    /// </summary>
    private static Dictionary<string, string> ParseLayerColors(string[] lines)
    {
        var colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        int tablesStart = -1;
        for (int i = 0; i < lines.Length - 3; i++)
        {
            if (lines[i].Trim() == "0" && lines[i + 1].Trim() == "SECTION" &&
                lines[i + 2].Trim() == "2" && lines[i + 3].Trim() == "TABLES")
            {
                tablesStart = i + 4;
                break;
            }
        }

        if (tablesStart == -1)
            return colors;

        string? layerName = null;
        int? aci = null, trueColor = null;
        bool inLayerRecord = false;

        // a DXF section is a strict sequence of (group code, value) pairs
        for (int i = tablesStart; i < lines.Length - 1; i += 2)
        {
            var groupCode = lines[i].Trim();
            var value = lines[i + 1].Trim();

            if (groupCode == "0")
            {
                CommitLayerColor(colors, layerName, aci, trueColor);
                layerName = null;
                aci = null;
                trueColor = null;

                if (value == "ENDSEC" || value == "EOF")
                    return colors;

                inLayerRecord = value == "LAYER";
            }
            else if (inLayerRecord)
            {
                switch (groupCode)
                {
                    case "2":
                        layerName = value;
                        break;

                    case "62":
                        if (int.TryParse(value, out var colorIndex))
                            aci = colorIndex;
                        break;

                    case "420":
                        if (int.TryParse(value, out var rgb))
                            trueColor = rgb;
                        break;
                }
            }
        }

        CommitLayerColor(colors, layerName, aci, trueColor);

        return colors;
    }

    private static void CommitLayerColor(Dictionary<string, string> colors, string? layerName, int? aci, int? trueColor)
    {
        if (string.IsNullOrEmpty(layerName))
            return;

        var color = CadColor.OfLayer(aci, trueColor);

        if (color != null)
            colors[layerName] = color;
    }

    /// <summary>
    /// Parses TEXT/MTEXT/ATTRIB into a Point at the insertion point plus the text content
    /// (group 1, preceded by 250-char group 3 chunks for long MTEXT).
    /// </summary>
    private static (Geometry<Point>? Geometry, string? Text) ParseTextEntity(string[] lines, ref int index, int srid, bool applyOcs)
    {
        double x = 0, y = 0;
        bool hasX = false, hasY = false;
        var text = new StringBuilder();
        var ocs = new Ocs();

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // Insertion X
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out x))
                        hasX = true;
                    break;

                case "20": // Insertion Y
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                        hasY = true;
                    break;

                case "3": // MTEXT: additional text chunks (precede group 1)
                case "1": // text value (the final chunk for MTEXT)
                    text.Append(value);
                    break;

                default:
                    if (applyOcs)
                        ocs.Read(groupCode, value);
                    break;
            }
        }

        if (!hasX || !hasY)
            return (null, null);

        return (CadGeometryFactory.Point(x, y, srid, ocs.IsMirrored), text.Length == 0 ? null : text.ToString());
    }

    /// <summary>
    /// Parses a LEADER (annotation arrow/callout line) from its WCS vertices (repeated 10/20).
    /// </summary>
    private static Geometry<Point>? ParseLeader(string[] lines, ref int index, int srid)
    {
        var points = new List<Point>();
        double pendingX = 0;
        bool hasPendingX = false;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // Vertex X
                    hasPendingX = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out pendingX);
                    break;

                case "20": // Vertex Y
                    if (hasPendingX && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double vy))
                    {
                        points.Add(new Point(pendingX, vy));
                        hasPendingX = false;
                    }
                    break;
            }
        }

        return CadGeometryFactory.Leader(points, srid);
    }

    /// <summary>
    /// Consumes a DIMENSION entity and returns the name of the anonymous block (group 2)
    /// holding its rendered geometry, or null when absent.
    /// </summary>
    private static string? ParseDimensionBlockName(string[] lines, ref int index)
    {
        string? blockName = null;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            if (groupCode == "2")
                blockName = value;
        }

        return blockName;
    }

    /// <summary>
    /// Parses a HATCH boundary into a (multi-ring) polygon. Both boundary path flavors are
    /// supported: polyline paths (92 bit 1 set; vertices as 10/20, bulged segments followed) and edge
    /// paths (line edges contribute their start point — consecutive edges share endpoints — and
    /// arc edges are sampled). The elevation point (10/20 before 91) and the seed points
    /// (after 98) are not boundary data and are ignored. Pattern data is skipped.
    /// </summary>
    private static Geometry<Point>? ParseHatch(string[] lines, ref int index, int srid)
    {
        var rings = new List<List<Point>>();
        var bulgesOfRing = new Dictionary<List<Point>, List<double>>();
        List<Point>? currentRing = null;

        int pathsRemaining = 0;
        bool inPolylinePath = false;
        int edgeType = 0;
        double pendingX = 0;
        bool hasPendingX = false;

        // arc edge data (72 = 2): 10/20 center, 40 radius, 50/51 angles, 73 ccw flag (terminal)
        double arcCenterX = 0, arcCenterY = 0, arcRadius = 0, arcStartDeg = 0, arcEndDeg = 0;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "91": // Number of boundary paths
                    int.TryParse(value, out pathsRemaining);
                    break;

                case "92": // Boundary path type flag — starts a new path
                    if (pathsRemaining > 0 && int.TryParse(value, out int pathFlag))
                    {
                        currentRing = new List<Point>();
                        rings.Add(currentRing);
                        inPolylinePath = (pathFlag & 2) != 0;
                        edgeType = 0;
                        pathsRemaining--;
                    }
                    break;

                case "72": // Polyline path: has-bulge flag; edge path: edge type (1 line, 2 arc, 3 ellipse, 4 spline)
                    if (currentRing != null && !inPolylinePath)
                        int.TryParse(value, out edgeType);
                    break;

                case "10": // Vertex / line-edge start / arc-edge center X
                    if (currentRing != null)
                        hasPendingX = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out pendingX);
                    break;

                case "20": // Vertex / line-edge start / arc-edge center Y
                    if (currentRing != null && hasPendingX &&
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                    {
                        if (!inPolylinePath && edgeType == 2)
                        {
                            arcCenterX = pendingX;
                            arcCenterY = y;
                        }
                        else if (inPolylinePath || edgeType == 1)
                        {
                            currentRing.Add(new Point(pendingX, y));
                        }
                        // ellipse/spline edge coordinates (center/control points) are not ring vertices

                        hasPendingX = false;
                    }
                    break;

                case "42": // Polyline path: bulge of the segment that starts at the vertex just read
                    if (currentRing != null && inPolylinePath && currentRing.Count > 0 &&
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double bulge))
                    {
                        if (!bulgesOfRing.TryGetValue(currentRing, out var ringBulges))
                            bulgesOfRing[currentRing] = ringBulges = new List<double>();

                        while (ringBulges.Count < currentRing.Count)
                            ringBulges.Add(0);

                        ringBulges[currentRing.Count - 1] = bulge;
                    }
                    break;

                case "40": // Arc edge radius
                    if (currentRing != null && edgeType == 2)
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out arcRadius);
                    break;

                case "50": // Arc edge start angle (degrees)
                    if (currentRing != null && edgeType == 2)
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out arcStartDeg);
                    break;

                case "51": // Arc edge end angle (degrees)
                    if (currentRing != null && edgeType == 2)
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out arcEndDeg);
                    break;

                case "73": // Arc edge ccw flag — the arc edge's terminal code: sample it now
                    if (currentRing != null && !inPolylinePath && edgeType == 2 && arcRadius > 0)
                    {
                        CadGeometryFactory.AppendArc(currentRing, arcCenterX, arcCenterY, arcRadius, arcStartDeg, arcEndDeg,
                            counterClockwise: value != "0", srid);
                        arcRadius = 0;
                    }
                    break;

                case "98": // Seed point count — boundary data is over
                    currentRing = null;
                    pathsRemaining = 0;
                    break;
            }
        }

        for (int i = 0; i < rings.Count; i++)
        {
            if (bulgesOfRing.TryGetValue(rings[i], out var ringBulges))
                rings[i] = CadGeometryFactory.FollowBulges(rings[i], ringBulges, isClosed: true, srid);
        }

        return CadGeometryFactory.Hatch(rings, srid);
    }

    /// <summary>
    /// Parses a WIPEOUT (masking frame) into a polygon. Clip boundary vertices (14/24) live in a
    /// unit square centered on the image — (-0.5,-0.5)..(0.5,0.5) with +Y pointing down — so
    /// world = insertion (10/20) + U (11/21)·(x + 0.5) + V (12/22)·(0.5 − y). A rectangular clip
    /// (2 vertices) is expanded to its 4 corners.
    /// </summary>
    private static Geometry<Point>? ParseWipeout(string[] lines, ref int index, int srid)
    {
        double insertX = 0, insertY = 0, uX = 0, uY = 0, vX = 0, vY = 0;
        var boundary = new List<Point>(); // image space
        double pendingX = 0;
        bool hasPendingX = false;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insertX);
                    break;

                case "20":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insertY);
                    break;

                case "11":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out uX);
                    break;

                case "21":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out uY);
                    break;

                case "12":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out vX);
                    break;

                case "22":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out vY);
                    break;

                case "14": // Clip boundary vertex X (image space)
                    hasPendingX = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out pendingX);
                    break;

                case "24": // Clip boundary vertex Y (image space)
                    if (hasPendingX && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double by))
                    {
                        boundary.Add(new Point(pendingX, by));
                        hasPendingX = false;
                    }
                    break;
            }
        }

        return CadGeometryFactory.Wipeout(insertX, insertY, uX, uY, vX, vY, boundary, srid);
    }

    /// <summary>
    /// Dispatches a drawable entity to its parser. Returns false when the entity type is not
    /// supported (index untouched, caller skips it); true when it was parsed — geometry may still
    /// be null for malformed/degenerate entities.
    /// </summary>
    private static bool TryParseDrawableEntity(string entityType, string[] lines, ref int index, int srid, out Geometry<Point>? geometry)
    {
        switch (entityType)
        {
            case "POINT":
                geometry = ParsePoint(lines, ref index, srid);
                return true;

            case "LINE":
                geometry = ParseLine(lines, ref index, srid);
                return true;

            case "LWPOLYLINE":
                geometry = ParseLwPolyline(lines, ref index, srid);
                return true;

            case "POLYLINE":
                geometry = ParsePolyline(lines, ref index, srid);
                return true;

            case "CIRCLE":
                // Circles are approximated as polygons
                geometry = ParseCircle(lines, ref index, srid);
                return true;

            case "ARC":
                // Arcs are approximated as line strings
                geometry = ParseArc(lines, ref index, srid);
                return true;

            case "ELLIPSE":
                // Full ellipses become polygons, elliptical arcs become line strings
                geometry = ParseEllipse(lines, ref index, srid);
                return true;

            case "SPLINE":
                // Approximated as a line string (or polygon when closed)
                geometry = ParseSpline(lines, ref index, srid);
                return true;

            case "SOLID":
            case "TRACE": // TRACE has the same structure as SOLID
                geometry = ParseFourCornerShape(lines, ref index, srid, zigzagOrder: true, applyOcs: true);
                return true;

            case "3DFACE":
                // True-3D entity: corners are WCS and already in ring order
                geometry = ParseFourCornerShape(lines, ref index, srid, zigzagOrder: false, applyOcs: false);
                return true;

            default:
                geometry = null;
                return false;
        }
    }

    /// <summary>
    /// Tracks the extrusion direction (group codes 210/220/230) of an entity.
    /// Planar entities (LWPOLYLINE, 2D POLYLINE, CIRCLE, ARC, SOLID, INSERT) store their
    /// coordinates in the Object Coordinate System (OCS) defined by this direction; when the
    /// extrusion is (0,0,-1) the OCS is the WCS mirrored about the Y axis, so every X must be
    /// negated to get world coordinates. True-3D entities (POINT, LINE, ELLIPSE, SPLINE, 3DFACE)
    /// store WCS coordinates and must NOT be mirrored. Entities with an arbitrary (tilted)
    /// extrusion axis are left untouched — they are rare and need the full Arbitrary Axis Algorithm.
    /// </summary>
    private struct Ocs
    {
        private double _x, _y, _z;

        private bool _hasZ;

        public void Read(string groupCode, string value)
        {
            switch (groupCode)
            {
                case "210":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _x);
                    break;

                case "220":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _y);
                    break;

                case "230":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _z))
                        _hasZ = true;
                    break;
            }
        }

        /// <summary>
        /// True when the entity is drawn on a plane whose normal is (0,0,-1); its X values are mirrored.
        /// </summary>
        public bool IsMirrored => _hasZ && _z < 0 && Math.Abs(_x) < 1e-10 && Math.Abs(_y) < 1e-10;
    }

    private static Geometry<Point>? ParsePoint(string[] lines, ref int index, int srid)
    {
        double x = 0, y = 0;
        bool hasX = false, hasY = false;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--; // Back up to let main loop handle it
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // X coordinate
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out x))
                        hasX = true;
                    break;

                case "20": // Y coordinate
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                        hasY = true;
                    break;
            }
        }

        return hasX && hasY ? CadGeometryFactory.Point(x, y, srid) : null;
    }

    private static Geometry<Point>? ParseLine(string[] lines, ref int index, int srid)
    {
        double x1 = 0, y1 = 0, x2 = 0, y2 = 0;
        bool hasStart = false, hasEnd = false;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--; // Back up
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // Start X
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out x1))
                        hasStart = true;
                    break;

                case "20": // Start Y
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out y1))
                        hasStart = true;
                    break;

                case "11": // End X
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out x2))
                        hasEnd = true;
                    break;

                case "21": // End Y
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out y2))
                        hasEnd = true;
                    break;
            }
        }

        return hasStart && hasEnd ? CadGeometryFactory.Line(x1, y1, x2, y2, srid) : null;
    }

    private static Geometry<Point>? ParseLwPolyline(string[] lines, ref int index, int srid)
    {
        var points = new List<Point>();
        var bulges = new List<double>();
        bool isClosed = false;
        int numVertices = 0;
        var ocs = new Ocs();

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--; // Back up
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "90": // Number of vertices
                    int.TryParse(value, out numVertices);
                    break;

                case "70": // Polyline flag; bit 0 (value 1) = closed, other bits (e.g. 128 = plinegen) may also be set
                    if (int.TryParse(value, out int flag))
                        isClosed = (flag & 1) != 0;
                    break;

                case "10": // X coordinate
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x))
                    {
                        // Next should be Y (group code 20)
                        if (index < lines.Length - 1 && lines[index].Trim() == "20")
                        {
                            index++;
                            if (double.TryParse(lines[index].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                            {
                                points.Add(new Point(x, y));
                                bulges.Add(0);
                                index++;
                            }
                        }
                    }
                    break;

                case "42": // Bulge of the segment that starts at the vertex just read
                    if (bulges.Count > 0 && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double bulge))
                        bulges[bulges.Count - 1] = bulge;
                    break;

                default:
                    ocs.Read(groupCode, value);
                    break;
            }
        }

        return CadGeometryFactory.Polyline(points, isClosed, ocs.IsMirrored, srid, bulges);
    }

    private static Geometry<Point>? ParsePolyline(string[] lines, ref int index, int srid)
    {
        var points = new List<Point>();
        var bulges = new List<double>();
        bool isClosed = false;
        var ocs = new Ocs();

        index++; // Move past entity type

        // Parse POLYLINE header
        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0")
            {
                var nextEntity = lines[index].Trim();
                if (nextEntity == "VERTEX")
                {
                    // Start parsing vertices. Step back to the "0" before VERTEX: the vertex loop below
                    // starts on that marker. Without it the first vertex was skipped, and a polyline on
                    // layer "0" lost every vertex (the layer name was taken for the marker).
                    index--;
                    break;
                }
                else if (nextEntity == "SEQEND" || nextEntity != "VERTEX")
                {
                    index--;
                    break;
                }
            }

            var value = lines[index].Trim();
            index++;

            if (groupCode == "70") // Polyline flag
            {
                if (int.TryParse(value, out int flag))
                {
                    isClosed = (flag & 1) != 0; // Bit 0 indicates closed
                }
            }
            else
            {
                ocs.Read(groupCode, value);
            }
        }

        // Parse VERTEX entities
        while (index < lines.Length - 1)
        {
            if (lines[index].Trim() == "0")
            {
                index++;
                var entityType = lines[index].Trim();

                if (entityType == "VERTEX")
                {
                    index++;
                    double x = 0, y = 0, bulge = 0;
                    bool hasX = false, hasY = false;

                    while (index < lines.Length - 1)
                    {
                        var groupCode = lines[index].Trim();
                        index++;

                        if (groupCode == "0")
                        {
                            index--;
                            break;
                        }

                        var value = lines[index].Trim();
                        index++;

                        switch (groupCode)
                        {
                            case "10":
                                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out x))
                                    hasX = true;
                                break;
                            case "20":
                                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                                    hasY = true;
                                break;
                            case "42": // Bulge of the segment that starts at this vertex
                                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out bulge);
                                break;
                        }
                    }

                    if (hasX && hasY)
                    {
                        points.Add(new Point(x, y));
                        bulges.Add(bulge);
                    }
                }
                else if (entityType == "SEQEND")
                {
                    // leave the position on the marker of the entity after SEQEND, as every parser does
                    SkipToNextEntity(lines, ref index);
                    break;
                }
                else
                {
                    index--;
                    break;
                }
            }
            else
            {
                index++;
            }
        }

        return CadGeometryFactory.Polyline(points, isClosed, ocs.IsMirrored, srid, bulges);
    }

    private static Geometry<Point>? ParseCircle(string[] lines, ref int index, int srid)
    {
        double centerX = 0, centerY = 0, radius = 0;
        bool hasCenter = false, hasRadius = false;
        var ocs = new Ocs();

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // Center X
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerX))
                        hasCenter = true;
                    break;

                case "20": // Center Y
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerY))
                        hasCenter = true;
                    break;

                case "40": // Radius
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out radius))
                        hasRadius = true;
                    break;

                default:
                    ocs.Read(groupCode, value);
                    break;
            }
        }

        return hasCenter && hasRadius ? CadGeometryFactory.Circle(centerX, centerY, radius, ocs.IsMirrored, srid) : null;
    }

    private static Geometry<Point>? ParseArc(string[] lines, ref int index, int srid)
    {
        double centerX = 0, centerY = 0, radius = 0;
        double startAngle = 0, endAngle = 0;
        bool hasCenter = false, hasRadius = false;
        bool hasStartAngle = false, hasEndAngle = false;
        var ocs = new Ocs();

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // Center X
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerX))
                        hasCenter = true;
                    break;

                case "20": // Center Y
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerY))
                        hasCenter = true;
                    break;

                case "40": // Radius
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out radius))
                        hasRadius = true;
                    break;

                case "50": // Start angle (degrees)
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out startAngle))
                        hasStartAngle = true;
                    break;

                case "51": // End angle (degrees)
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out endAngle))
                        hasEndAngle = true;
                    break;

                default:
                    ocs.Read(groupCode, value);
                    break;
            }
        }

        if (hasCenter && hasRadius && hasStartAngle && hasEndAngle)
            return CadGeometryFactory.Arc(centerX, centerY, radius, startAngle, endAngle, ocs.IsMirrored, srid);

        return null;
    }

    #region Blocks & INSERT

    /// <summary>
    /// Parses the BLOCKS section into a name → definition lookup. Block names are
    /// case-insensitive in DXF. Returns an empty dictionary when the section is absent.
    /// </summary>
    private static Dictionary<string, CadBlock> ParseBlocks(string[] lines, int srid)
    {
        var blocks = new Dictionary<string, CadBlock>(StringComparer.OrdinalIgnoreCase);

        // Find BLOCKS section
        int blocksStart = -1;
        for (int i = 0; i < lines.Length - 3; i++)
        {
            if (lines[i].Trim() == "0" && lines[i + 1].Trim() == "SECTION" &&
                lines[i + 2].Trim() == "2" && lines[i + 3].Trim() == "BLOCKS")
            {
                blocksStart = i + 4;
                break;
            }
        }

        if (blocksStart == -1)
            return blocks;

        int index = blocksStart;
        while (index < lines.Length)
        {
            if (lines[index].Trim() == "0")
            {
                index++;
                if (index >= lines.Length)
                    break;

                var marker = lines[index].Trim();

                if (marker == "ENDSEC" || marker == "EOF")
                    break;

                if (marker == "BLOCK")
                {
                    var block = ParseBlock(lines, ref index, srid);

                    if (block != null && block.Name.Length > 0 && !blocks.ContainsKey(block.Name))
                        blocks.Add(block.Name, block);
                }
                else
                {
                    index++;
                }
            }
            else
            {
                index++;
            }
        }

        return blocks;
    }

    private static CadBlock? ParseBlock(string[] lines, ref int index, int srid)
    {
        var block = new CadBlock();

        index++; // Move past "BLOCK"

        // Parse BLOCK header (name and base point) until the first contained entity
        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // First contained entity (or ENDBLK)
            {
                index--; // Back up
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "2": // Block name (group 3 repeats it; keep the first)
                    if (block.Name.Length == 0)
                        block.Name = value;
                    break;

                case "10": // Base point X
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out block.BaseX);
                    break;

                case "20": // Base point Y
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out block.BaseY);
                    break;
            }
        }

        // Parse contained entities until ENDBLK
        while (index < lines.Length)
        {
            if (lines[index].Trim() == "0")
            {
                index++;
                if (index >= lines.Length)
                    break;

                var entityType = lines[index].Trim();

                if (entityType == "ENDBLK" || entityType == "ENDSEC" || entityType == "EOF")
                    break;

                if (entityType == "INSERT")
                {
                    var insert = ParseInsert(lines, ref index);

                    if (insert != null)
                        block.NestedInserts.Add(insert);
                }
                else if (TryParseDrawableEntity(entityType, lines, ref index, srid, out var geometry))
                {
                    if (geometry != null)
                        block.LocalGeometries.Add(geometry);
                }
                else if (entityType == "SEQEND")
                {
                    SkipToNextEntity(lines, ref index);
                }
                else
                {
                    index++; // Skip unknown entity
                }
            }
            else
            {
                index++;
            }
        }

        return block;
    }

    private static CadInsert? ParseInsert(string[] lines, ref int index)
    {
        var insert = new CadInsert();
        var ocs = new Ocs();

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--; // Back up
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "2": // Block name
                    insert.BlockName = value;
                    break;

                case "10": // Insertion X
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insert.X);
                    break;

                case "20": // Insertion Y
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insert.Y);
                    break;

                case "41": // X scale
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sx) && sx != 0)
                        insert.ScaleX = sx;
                    break;

                case "42": // Y scale
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sy) && sy != 0)
                        insert.ScaleY = sy;
                    break;

                case "50": // Rotation angle (degrees)
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insert.RotationDeg);
                    break;

                case "70": // Column count (MINSERT)
                    if (int.TryParse(value, out int cols) && cols > 1)
                        insert.Columns = cols;
                    break;

                case "71": // Row count (MINSERT)
                    if (int.TryParse(value, out int rows) && rows > 1)
                        insert.Rows = rows;
                    break;

                case "44": // Column spacing (MINSERT)
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insert.ColumnSpacing);
                    break;

                case "45": // Row spacing (MINSERT)
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out insert.RowSpacing);
                    break;

                default:
                    ocs.Read(groupCode, value);
                    break;
            }
        }

        insert.IsMirrored = ocs.IsMirrored;

        return insert.BlockName.Length > 0 ? insert : null;
    }

    #endregion

    private static Geometry<Point>? ParseEllipse(string[] lines, ref int index, int srid)
    {
        // ELLIPSE coordinates are WCS (no OCS): center 10/20, major-axis endpoint 11/21 as a
        // vector RELATIVE to the center, 40 = minor/major ratio, 41/42 = start/end parameters
        // in radians (0 and 2π for a full ellipse).
        double centerX = 0, centerY = 0, majorX = 0, majorY = 0;
        double ratio = 1, startParam = 0, endParam = 2 * Math.PI;
        bool hasCenter = false, hasMajor = false;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": // Center X
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerX))
                        hasCenter = true;
                    break;

                case "20": // Center Y
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out centerY))
                        hasCenter = true;
                    break;

                case "11": // Major axis endpoint X (relative to center)
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out majorX))
                        hasMajor = true;
                    break;

                case "21": // Major axis endpoint Y (relative to center)
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out majorY))
                        hasMajor = true;
                    break;

                case "40": // Ratio of minor axis to major axis
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out ratio);
                    break;

                case "41": // Start parameter (radians)
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out startParam);
                    break;

                case "42": // End parameter (radians)
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out endParam);
                    break;
            }
        }

        if (!hasCenter || !hasMajor)
            return null;

        return CadGeometryFactory.Ellipse(centerX, centerY, majorX, majorY, ratio, startParam, endParam, srid);
    }

    private static Geometry<Point>? ParseSpline(string[] lines, ref int index, int srid)
    {
        // SPLINE coordinates are WCS: 70 flags (bit 0 = closed), 71 degree, repeated 40 = knots,
        // repeated 41 = weights, repeated 10/20 = control points, repeated 11/21 = fit points.
        var controlPoints = new List<Point>();
        var fitPoints = new List<Point>();
        var knots = new List<double>();
        var weights = new List<double>();
        int degree = 3;
        bool isClosed = false;
        double pendingControlX = 0, pendingFitX = 0;
        bool hasPendingControlX = false, hasPendingFitX = false;

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "70": // Spline flag
                    if (int.TryParse(value, out int flag))
                        isClosed = (flag & 1) != 0;
                    break;

                case "71": // Degree
                    int.TryParse(value, out degree);
                    break;

                case "40": // Knot value
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double knot))
                        knots.Add(knot);
                    break;

                case "41": // Weight
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double weight))
                        weights.Add(weight);
                    break;

                case "10": // Control point X
                    hasPendingControlX = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out pendingControlX);
                    break;

                case "20": // Control point Y
                    if (hasPendingControlX && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double cy))
                    {
                        controlPoints.Add(new Point(pendingControlX, cy));
                        hasPendingControlX = false;
                    }
                    break;

                case "11": // Fit point X
                    hasPendingFitX = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out pendingFitX);
                    break;

                case "21": // Fit point Y
                    if (hasPendingFitX && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double fy))
                    {
                        fitPoints.Add(new Point(pendingFitX, fy));
                        hasPendingFitX = false;
                    }
                    break;
            }
        }

        return CadGeometryFactory.Spline(controlPoints, fitPoints, knots, weights, degree, isClosed, srid);
    }

    /// <summary>
    /// Parses SOLID/TRACE (zigzag corner order 1,2,4,3; OCS coordinates) and 3DFACE
    /// (ring order 1,2,3,4; WCS coordinates) into a polygon. A duplicated or missing
    /// fourth corner yields a triangle.
    /// </summary>
    private static Geometry<Point>? ParseFourCornerShape(string[] lines, ref int index, int srid, bool zigzagOrder, bool applyOcs)
    {
        var corners = new double[4, 2];
        var hasCorner = new bool[4];
        var ocs = new Ocs();

        index++; // Move past entity type

        while (index < lines.Length - 1)
        {
            var groupCode = lines[index].Trim();
            index++;

            if (groupCode == "0") // Next entity
            {
                index--;
                break;
            }

            var value = lines[index].Trim();
            index++;

            switch (groupCode)
            {
                case "10": case "11": case "12": case "13":
                    {
                        int corner = groupCode[1] - '0';
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out corners[corner, 0]))
                            hasCorner[corner] = true;
                    }
                    break;

                case "20": case "21": case "22": case "23":
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out corners[groupCode[1] - '0', 1]);
                    break;

                default:
                    if (applyOcs)
                        ocs.Read(groupCode, value);
                    break;
            }
        }

        return CadGeometryFactory.FourCornerShape(corners, hasCorner, zigzagOrder, ocs.IsMirrored, srid);
    }
}

