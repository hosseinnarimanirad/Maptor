using System.Diagnostics;
using System.IO;
using System.Linq;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.Advanced;
using PdfSharpCore.Drawing;
using static PdfSharpCore.Pdf.PdfDictionary;

namespace IRI.Maptor.Core.Pdf;

/// <summary>
/// PDF writer for converting Geometry and Feature types to PDF format
/// </summary>
public static class PdfWriter
{
    /// <summary>
    /// Data structure for layer information when writing multiple layers to PDF
    /// </summary>
    public class LayerPdfData
    {
        public List<Feature<Point>> Features { get; set; } = new();
        public PdfOptions Options { get; set; } = new();
        public int ZIndex { get; set; }
        public double Opacity { get; set; } = 1.0;
        public string LayerName { get; set; } = string.Empty;

        /// <summary>
        /// Feature labels to draw on top of this layer's geometry (crisp vector glyphs at a map-space
        /// anchor). Null/empty means no labels. Kept in the layer's toggleable content group.
        /// </summary>
        public List<PdfFeatureLabel>? Labels { get; set; }

        /// <summary>
        /// How the labels are placed and give way to each other, as on the screen; the labels of
        /// all the layers that set it are placed together (<see cref="PdfLabelLayout"/>). Null
        /// draws every label beside its anchor on a white box, as before.
        /// </summary>
        public IRI.Maptor.Core.Spatial.Labeling.LabelPlacementOptions? LabelPlacement { get; set; }

        /// <summary>The gap (pixels) between a point and a label beside it: half the point symbol plus a little air.</summary>
        public double LabelPointDistance { get; set; } = 6;

        /// <summary>Half the width (pixels) of the line a label is written along.</summary>
        public double LabelLineDistance { get; set; }

        /// <summary>The colour of the outline around the letters; null writes none.</summary>
        public IRI.Maptor.Core.Spatial.IO.Dxf.RgbColor? LabelHalo { get; set; }

        /// <summary>How far (pixels) the outline reaches around the letters.</summary>
        public double LabelHaloRadius { get; set; } = 1;

        /// <summary>
        /// Text-on-map labels (user-placed text drawings) to draw on top of this layer's geometry and
        /// labels. Null/empty means none. Kept in the layer's toggleable content group.
        /// </summary>
        public List<PdfMapText>? Texts { get; set; }
    }

    /// <summary>
    /// A single feature label: pre-shaped vector glyph outlines drawn centered on a map-space anchor.
    /// </summary>
    public class PdfFeatureLabel
    {
        public PdfVectorLogo Glyphs { get; set; } = new();

        /// <summary>Anchor point in map coordinates (same space as the geometry / map extent).</summary>
        public Point Anchor { get; set; } = new(0, 0);

        /// <summary>Text color; null draws black.</summary>
        public IRI.Maptor.Core.Spatial.IO.Dxf.RgbColor? Color { get; set; }

        /// <summary>The label's text: labels with the same text along lines are kept apart.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>The feature's geometry (map coordinates) when it is a line or a polygon: the label is placed along or inside it.</summary>
        public Geometry<Point>? Geometry { get; set; }

        /// <summary>True for a point feature: its label goes beside the point.</summary>
        public bool IsPoint { get; set; }

        // where PdfLabelLayout put the label (page coordinates), or that it left it out
        internal bool HasLayout { get; set; }

        internal bool IsLeftOut { get; set; }

        internal XPoint PageCentre { get; set; }

        internal double Angle { get; set; }
    }

    /// <summary>
    /// A text-on-map label: filled vector shapes (frame, text field, halo, glyphs) drawn in order at a
    /// fixed paper size, with the block's anchor point (by default its bottom-centre, where the
    /// on-screen marker is anchored) on a map-space anchor. Unlike <see cref="PdfFeatureLabel"/> it
    /// carries its own colours and gets no readability box.
    /// </summary>
    public class PdfMapText
    {
        /// <summary>Anchor point in map coordinates (same space as the geometry / map extent).</summary>
        public Point Anchor { get; set; } = new(0, 0);

        /// <summary>Block width in screen pixels (1/96"); printed at the same physical size.</summary>
        public double Width { get; set; }

        /// <summary>Block height in screen pixels (1/96").</summary>
        public double Height { get; set; }

        /// <summary>
        /// Where in the block (px from its left edge) the anchor sits; null is the horizontal centre.
        /// A rotated label's block is its turned bounds, so its anchor is elsewhere.
        /// </summary>
        public double? AnchorX { get; set; }

        /// <summary>Where in the block (px from its top edge) the anchor sits; null is the bottom edge.</summary>
        public double? AnchorY { get; set; }

        /// <summary>Shapes drawn first to last; their figures are in block pixels, top-left origin.</summary>
        public List<PdfMapTextPart> Parts { get; set; } = new();

        public bool IsValid => Width > 0 && Height > 0 && Parts.Any(p => p?.Shape is { IsValid: true });
    }

    /// <summary>
    /// One filled shape of a <see cref="PdfMapText"/>, filled even-odd: callers pass outlined
    /// (non-overlapping) geometry so overlapping glyphs or strokes leave no holes.
    /// </summary>
    public class PdfMapTextPart
    {
        public PdfVectorLogo Shape { get; set; } = new();

        public IRI.Maptor.Core.Spatial.IO.Dxf.RgbColor Color { get; set; } = new(0, 0, 0);
    }

    /// <summary>
    /// Data structure for raster tile information when writing raster layers to PDF
    /// </summary>
    public class RasterTileData
    {
        public byte[] ImageBytes { get; set; } = Array.Empty<byte>();
        public BoundingBox WebMercatorExtent { get; set; }
        public double Opacity { get; set; } = 1.0;
    }

    /// <summary>
    /// Data structure for raster layer information when writing raster layers to PDF
    /// </summary>
    public class RasterLayerPdfData
    {
        public List<RasterTileData> Tiles { get; set; } = new();
        public int ZIndex { get; set; }
        public double Opacity { get; set; } = 1.0;
        public string LayerName { get; set; } = string.Empty;
    }
    private const double POINTS_PER_INCH = 72.0;
    private const double A4_WIDTH = 595.0;  // A4 width in points (Auto/Custom fallback base)
    private const double A4_HEIGHT = 842.0;  // A4 height in points (Auto/Custom fallback base)

    /// <summary>
    /// Converts Geometry to PDF bytes
    /// </summary>
    public static byte[] Write(Geometry<Point> geometry, PdfOptions? options = null)
    {
        if (geometry == null)
            throw new ArgumentNullException(nameof(geometry));

        options ??= new PdfOptions();

        using var document = CreatePdfDocument(geometry, options);
        var page = document.AddPage();

        // Calculate and set page size
        var (pageWidth, pageHeight) = CalculatePageSize(geometry, options);
        page.Width = pageWidth;
        page.Height = pageHeight;

        if (!geometry.IsNullOrEmpty())
        {
            var gfx = XGraphics.FromPdfPage(page);
            WriteGeometry(gfx, geometry, options);
            gfx.Dispose();
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Converts Feature to PDF bytes
    /// </summary>
    public static byte[] Write(Feature<Point> feature, PdfOptions? options = null)
    {
        if (feature == null)
            throw new ArgumentNullException(nameof(feature));

        options ??= new PdfOptions();

        // Apply Feature attributes to options if enabled
        if (options.PreserveFeatureAttributes && feature.Attributes != null)
        {
            if (feature.Attributes.TryGetValue("Title", out var title) && title != null)
                options.Title = title.ToString();
            if (feature.Attributes.TryGetValue("Author", out var author) && author != null)
                options.Author = author.ToString();
            if (feature.Attributes.TryGetValue("Creator", out var creator) && creator != null)
                options.Creator = creator.ToString();
            if (feature.Attributes.TryGetValue("Subject", out var subject) && subject != null)
                options.Subject = subject.ToString();
            if (feature.Attributes.TryGetValue("Keywords", out var keywords) && keywords != null)
                options.Keywords = keywords.ToString();
        }

        return Write(feature.TheGeometry, options);
    }

    /// <summary>
    /// Writes Geometry to PDF file
    /// </summary>
    public static string WriteToFile(Geometry<Point> geometry, string filePath, PdfOptions? options = null)
    {
        var pdfBytes = Write(geometry, options);
        File.WriteAllBytes(filePath, pdfBytes);
        return filePath;
    }

    /// <summary>
    /// Writes Feature to PDF file
    /// </summary>
    public static string WriteToFile(Feature<Point> feature, string filePath, PdfOptions? options = null)
    {
        var pdfBytes = Write(feature, options);
        File.WriteAllBytes(filePath, pdfBytes);
        return filePath;
    }

    /// <summary>
    /// Creates PDF document with appropriate page size
    /// </summary>
    private static PdfDocument CreatePdfDocument(Geometry<Point> geometry, PdfOptions options)
    {
        var document = new PdfDocument();

        // Set document metadata
        document.Info.Title = options.Title ?? "PDF Document";
        document.Info.Author = options.Author ?? string.Empty;
        document.Info.Creator = options.Creator;
        document.Info.Subject = options.Subject ?? string.Empty;
        document.Info.Keywords = options.Keywords ?? string.Empty;

        return document;
    }

    /// <summary>
    /// Calculates page size based on geometry and options
    /// </summary>
    private static (double width, double height) CalculatePageSize(Geometry<Point> geometry, PdfOptions options)
    {
        switch (options.PageSize)
        {
            case PdfPageSize.Auto:
                if (geometry.IsNullOrEmpty())
                {
                    // Default size if geometry is empty
                    return (A4_WIDTH, A4_HEIGHT);
                }

                var bbox = geometry.GetBoundingBox();
                if (bbox.IsNaN() || !bbox.IsValid())
                {
                    return (A4_WIDTH, A4_HEIGHT);
                }

                var paddingX = bbox.Width * options.BoundingBoxPadding;
                var paddingY = bbox.Height * options.BoundingBoxPadding;

                var contentWidth = bbox.Width + (2 * paddingX);
                var contentHeight = bbox.Height + (2 * paddingY);

                // Ensure minimum size
                if (contentWidth < 100) contentWidth = 100;
                if (contentHeight < 100) contentHeight = 100;

                return (contentWidth, contentHeight);

            case PdfPageSize.Custom:
                if (options.CustomPageWidth.HasValue && options.CustomPageHeight.HasValue)
                {
                    return (options.CustomPageWidth.Value, options.CustomPageHeight.Value);
                }
                // Fallback to A4 if custom size not specified
                return (A4_WIDTH, A4_HEIGHT);

            default:
                // Any fixed preset (A0…A5, B2…B4, Letter, Legal, Tabloid); Get falls back to A4.
                return PdfPageDimensions.Get(options.PageSize, options.PageOrientation);
        }
    }

    /// <summary>
    /// Transforms geometry coordinates to PDF page coordinates
    /// </summary>
    private static XPoint TransformPoint(Point point, BoundingBox geometryBbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometryBbox.IsNaN() || !geometryBbox.IsValid())
        {
            return new XPoint(0, 0);
        }

        var paddingX = geometryBbox.Width * options.BoundingBoxPadding;
        var paddingY = geometryBbox.Height * options.BoundingBoxPadding;

        // Calculate scale factors
        var contentWidth = geometryBbox.Width + (2 * paddingX);
        var contentHeight = geometryBbox.Height + (2 * paddingY);

        // Avoid division by zero
        if (contentWidth <= 0) contentWidth = 1;
        if (contentHeight <= 0) contentHeight = 1;

        var scaleX = pageWidth / contentWidth;
        var scaleY = pageHeight / contentHeight;
        var scale = Math.Min(scaleX, scaleY); // Maintain aspect ratio

        // Transform coordinates
        // PDF uses bottom-left origin, so we need to flip Y
        var x = (point.X - geometryBbox.XMin + paddingX) * scale;
        var y = pageHeight - ((point.Y - geometryBbox.YMin + paddingY) * scale);

        return new XPoint(x, y);
    }

    /// <summary>
    /// Writes geometry to PDF page
    /// </summary>
    private static void WriteGeometry(XGraphics gfx, Geometry<Point> geometry, PdfOptions options)
    {
        if (geometry.IsNullOrEmpty())
            return;

        var page = gfx.PdfPage;
        var pageWidth = page.Width;
        var pageHeight = page.Height;

        var bbox = geometry.GetBoundingBox();

        // Handle invalid bounding box
        if (bbox.IsNaN() || !bbox.IsValid())
        {
            return;
        }

        switch (geometry.Type)
        {
            case GeometryType.Point:
                WritePoint(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            case GeometryType.LineString:
                WriteLineString(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            case GeometryType.Polygon:
                WritePolygon(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            case GeometryType.MultiPoint:
                WriteMultiPoint(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            case GeometryType.MultiLineString:
                WriteMultiLineString(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            case GeometryType.MultiPolygon:
                WriteMultiPolygon(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            case GeometryType.GeometryCollection:
                WriteGeometryCollection(gfx, geometry, bbox, pageWidth, pageHeight, options);
                break;

            default:
                throw new NotImplementedException($"Geometry type {geometry.Type} is not supported for PDF export");
        }
    }

    /// <summary>
    /// Writes Point as circle
    /// </summary>
    private static void WritePoint(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Points == null || geometry.Points.Count == 0)
            return;

        var point = geometry.Points[0];
        var pdfPoint = TransformPoint(point, bbox, pageWidth, pageHeight, options);
        var radius = options.PointCircleRadius;

        ApplyStyling(gfx, options, isPolygon: false);

        // Fill if a non-transparent fill is specified.
        var brush = GetBrush(options);
        if (brush != null)
        {
            gfx.DrawEllipse(brush, pdfPoint.X - radius, pdfPoint.Y - radius, radius * 2, radius * 2);
        }

        // Draw circle outline if the stroke is not transparent.
        var pen = GetPen(options);
        if (pen != null)
        {
            gfx.DrawEllipse(pen, pdfPoint.X - radius, pdfPoint.Y - radius, radius * 2, radius * 2);
        }
    }

    /// <summary>
    /// Writes LineString as lines
    /// </summary>
    private static void WriteLineString(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Points == null || geometry.Points.Count < 2)
            return;

        var pdfPoints = geometry.Points.Select(p => TransformPoint(p, bbox, pageWidth, pageHeight, options)).ToArray();

        ApplyStyling(gfx, options, isPolygon: false);

        var pen = GetPen(options);
        if (pen != null)
            gfx.DrawLines(pen, pdfPoints);
    }

    /// <summary>
    /// Writes Polygon with fill and stroke
    /// </summary>
    private static void WritePolygon(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            return;

        // Write exterior ring
        var exteriorRing = geometry.Geometries[0];
        if (exteriorRing.Points == null || exteriorRing.Points.Count < 3)
            return;

        var exteriorPoints = exteriorRing.Points.Select(p => TransformPoint(p, bbox, pageWidth, pageHeight, options)).ToArray();

        ApplyStyling(gfx, options, isPolygon: true);

        var brush = GetBrush(options);
        var pen = GetPen(options);

        // Fill polygon only if a non-transparent fill is specified.
        if (brush != null)
        {
            gfx.DrawPolygon(brush, exteriorPoints, XFillMode.Alternate);
        }

        // Draw polygon outline only if the stroke is not transparent.
        if (pen != null)
        {
            gfx.DrawPolygon(pen, exteriorPoints);
        }

        // Draw interior rings (holes) if any
        for (int ringIndex = 1; ringIndex < geometry.Geometries.Count; ringIndex++)
        {
            var ring = geometry.Geometries[ringIndex];
            if (ring.Points != null && ring.Points.Count > 0)
            {
                var holePoints = ring.Points.Select(p => TransformPoint(p, bbox, pageWidth, pageHeight, options)).ToArray();

                if (brush != null)
                {
                    gfx.DrawPolygon(brush, holePoints, XFillMode.Alternate);
                }

                if (pen != null)
                {
                    gfx.DrawPolygon(pen, holePoints);
                }
            }
        }
    }

    /// <summary>
    /// Writes MultiPoint
    /// </summary>
    private static void WriteMultiPoint(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            return;

        foreach (var pointGeo in geometry.Geometries)
        {
            WritePoint(gfx, pointGeo, bbox, pageWidth, pageHeight, options);
        }
    }

    /// <summary>
    /// Writes MultiLineString
    /// </summary>
    private static void WriteMultiLineString(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            return;

        foreach (var lineGeo in geometry.Geometries)
        {
            WriteLineString(gfx, lineGeo, bbox, pageWidth, pageHeight, options);
        }
    }

    /// <summary>
    /// Writes MultiPolygon
    /// </summary>
    private static void WriteMultiPolygon(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            return;

        foreach (var polygonGeo in geometry.Geometries)
        {
            WritePolygon(gfx, polygonGeo, bbox, pageWidth, pageHeight, options);
        }
    }

    /// <summary>
    /// Writes GeometryCollection
    /// </summary>
    private static void WriteGeometryCollection(XGraphics gfx, Geometry<Point> geometry, BoundingBox bbox, double pageWidth, double pageHeight, PdfOptions options)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            return;

        foreach (var subGeometry in geometry.Geometries)
        {
            WriteGeometry(gfx, subGeometry, options);
        }
    }

    /// <summary>
    /// Applies styling (stroke color, fill color, line width)
    /// </summary>
    private static void ApplyStyling(XGraphics gfx, PdfOptions options, bool isPolygon)
    {
        // Styling is applied via Pen and Brush objects
        // This method is called before drawing operations
    }

    /// <summary>
    /// Gets the pen for drawing strokes, or null when the stroke is fully transparent
    /// (so a transparent stroke is never painted as a visible/white outline).
    /// When no stroke color is specified, a default black pen is used.
    /// </summary>
    private static XPen? GetPen(PdfOptions options)
    {
        var color = options.GetStrokeColor();
        if (color.HasValue)
        {
            // Explicitly transparent stroke => no outline.
            if (color.Value.A <= 0)
                return null;

            return new XPen(color.Value, options.StrokeWidth);
        }

        // No stroke color specified: keep the default black outline.
        return new XPen(XColors.Black, options.StrokeWidth);
    }

    /// <summary>
    /// Gets the brush for filling, or null when there is no fill color or the fill is fully
    /// transparent. A transparent fill must NOT be painted (never as white).
    /// </summary>
    private static XBrush? GetBrush(PdfOptions options)
    {
        var color = options.GetFillColor();
        if (!color.HasValue || color.Value.A <= 0)
            return null;

        return new XSolidBrush(color.Value);
    }

    /// <summary>
    /// Writes multiple layers to PDF with their symbology
    /// </summary>
    public static byte[] WriteLayers(
        List<LayerPdfData> layers,
        BoundingBox mapExtent,
        double mapScale,
        PdfOptions? baseOptions = null,
        List<RasterLayerPdfData>? rasterLayers = null,
        bool supportPdfLayers = true,
        PdfMapDecorations? decorations = null)
    {
        if (layers == null)
            layers = new List<LayerPdfData>();

        if (mapExtent.IsNaN() || !mapExtent.IsValid())
            throw new ArgumentException("Map extent must be valid", nameof(mapExtent));

        // Check if we have any layers to export (raster or vector)
        if ((layers.Count == 0) && (rasterLayers == null || rasterLayers.Count == 0))
            throw new ArgumentException("At least one layer (vector or raster) must be provided", nameof(layers));

        baseOptions ??= new PdfOptions();

        var isDecorated = decorations?.HasAny == true;

        var (pageWidth, pageHeight) = ComputeLayersPageSize(baseOptions, mapExtent, isDecorated, decorations);

        // Create PDF document
        var document = new PdfDocument();
        document.Info.Title = baseOptions.Title ?? "Map Export";
        document.Info.Author = baseOptions.Author ?? string.Empty;
        document.Info.Creator = baseOptions.Creator;
        document.Info.Subject = baseOptions.Subject ?? string.Empty;
        document.Info.Keywords = baseOptions.Keywords ?? string.Empty;

        var page = document.AddPage();
        page.Width = pageWidth;
        page.Height = pageHeight;

        // Decorated exports render the map into the layout's map frame (and clip to it);
        // plain exports keep the classic full-bleed page.
        PdfMapLayout layout = default;
        MapPageTransform pageTransform;

        if (isDecorated)
        {
            layout = PdfMapLayout.Create(pageWidth, pageHeight, decorations!);
            var frame = layout.MapFrameRect;
            pageTransform = MapPageTransform.Create(mapExtent, frame.X, frame.Y, frame.Width, frame.Height, baseOptions.BoundingBoxPadding, pageHeight);
        }
        else
        {
            pageTransform = MapPageTransform.CreateFullPage(mapExtent, pageWidth, pageHeight, baseOptions.BoundingBoxPadding);
        }

        // A text label prints when its box reaches the printed area (the map frame, or the whole
        // plain page), even with its anchor outside; one that does not is dropped before the
        // units are built, so it never gets an empty PDF layer of its own.
        var printedArea = isDecorated ? layout.MapFrameRect : new XRect(0, 0, pageWidth, pageHeight);

        bool IsTextPrinted(PdfMapText? text)
            => text is { IsValid: true } && text.Anchor != null
               && PdfMapComposer.GetMapTextRect(text, pageTransform.ToPage(text.Anchor)).IntersectsWith(printedArea);

        // Group layers into render units; each unit becomes one toggleable PDF layer.
        var units = BuildRenderUnits(layers, rasterLayers, GroupByLayerName, IsTextPrinted);

        // Where every feature label goes is decided here, for all the layers together and the top
        // one first, so labels keep clear of each other across layers. Each label is still drawn
        // with its own layer, inside that layer's toggleable group.
        PdfLabelLayout.Place(
            Enumerable.Reverse(units).SelectMany(unit => Enumerable.Reverse(unit.Vectors)), pageTransform, printedArea);

        void DrawClippedUnit(XGraphics target, RenderUnit unit)
        {
            if (isDecorated)
            {
                target.Save();
                target.IntersectClip(layout.MapFrameRect);
            }

            DrawUnit(target, unit, pageTransform, baseOptions, IsTextPrinted);

            if (isDecorated)
                target.Restore();
        }

        // Graticule lines sit above the basemap but below all vector data: draw them just before
        // the first vector-bearing unit (or after all rasters if there are none).
        var drawGraticuleBelowData = isDecorated && decorations!.ShowGraticule;
        var firstVectorUnitIndex = drawGraticuleBelowData
            ? units.FindIndex(u => u.Vectors.Any(v => v.Features is { Count: > 0 } || (v.Texts?.Any(IsTextPrinted) ?? false)))
            : -1;
        var graticuleLinesDrawn = false;

        void DrawGraticuleLinesOnce()
        {
            if (!drawGraticuleBelowData || graticuleLinesDrawn)
                return;

            graticuleLinesDrawn = true;

            using var graticuleGfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            PdfMapComposer.DrawGraticuleLines(graticuleGfx, layout.MapFrameRect, pageTransform, decorations!.GraticuleIntervalDegrees);
        }

        if (supportPdfLayers)
        {
            // Draw each layer into its own appended content stream, then wrap that finalized
            // stream in marked content (/OC /ocN BDC ... EMC) bound to an Optional Content Group,
            // so PDF viewers can toggle the layer. Each layer uses its own XGraphics, disposed
            // before the next, so its content stream is complete before we wrap its bytes.
            for (int i = 0; i < units.Count; i++)
            {
                if (i == firstVectorUnitIndex)
                    DrawGraticuleLinesOnce();

                var unit = units[i];

                var ocgRef = CreatePdfLayer(document, unit.LayerName);
                var propertyName = RegisterOptionalContentProperty(page, ocgRef, i);

                var existingContents = SnapshotContentStreams(page);
                using (var layerGfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
                {
                    DrawClippedUnit(layerGfx, unit);
                }
                WrapNewContentStreamsWithOptionalContent(page, existingContents, propertyName);
            }
        }
        else
        {
            // Non-layered path: draw everything directly on the page.
            using var gfx = XGraphics.FromPdfPage(page);
            for (int i = 0; i < units.Count; i++)
            {
                if (i == firstVectorUnitIndex && drawGraticuleBelowData)
                {
                    PdfMapComposer.DrawGraticuleLines(gfx, layout.MapFrameRect, pageTransform, decorations!.GraticuleIntervalDegrees);
                    graticuleLinesDrawn = true;
                }

                DrawClippedUnit(gfx, units[i]);
            }

            if (drawGraticuleBelowData && !graticuleLinesDrawn)
            {
                PdfMapComposer.DrawGraticuleLines(gfx, layout.MapFrameRect, pageTransform, decorations!.GraticuleIntervalDegrees);
                graticuleLinesDrawn = true;
            }
        }

        // No vector layers were present (only basemap): graticule still belongs above the tiles.
        DrawGraticuleLinesOnce();

        if (isDecorated)
        {
            // Appended after (and outside) the per-layer OCG streams, so decorations stay
            // visible whatever layers the viewer toggles off.
            using var decorationGfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            PdfMapComposer.DrawDecorations(decorationGfx, layout, pageTransform, decorations!);
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Expands the extent so it fills the decorated layout's map frame edge-to-edge
    /// (no letterboxing inside the neat line). Call it before fetching tiles/features
    /// so the whole printed frame has content, and pass the result to WriteLayers.
    /// </summary>
    public static BoundingBox ComputeDecoratedMapExtent(BoundingBox mapExtent, PdfOptions options, PdfMapDecorations decorations)
    {
        // Preserve-scale sizes the page from this exact extent, so there is nothing to expand.
        if (options.PreserveMapScale && options.PreservedWebMercatorScale is > 0)
            return mapExtent;

        var (pageWidth, pageHeight) = ComputeLayersPageSize(options, mapExtent, isDecorated: true, decorations);

        var frame = PdfMapLayout.Create(pageWidth, pageHeight, decorations).MapFrameRect;

        var frameAspect = frame.Width / frame.Height;
        var extentAspect = mapExtent.Width / mapExtent.Height;

        if (extentAspect < frameAspect)
            return new BoundingBox(mapExtent.Center, mapExtent.Height * frameAspect, mapExtent.Height);

        return new BoundingBox(mapExtent.Center, mapExtent.Width, mapExtent.Width / frameAspect);
    }

    // 1 PDF point (1/72 inch) expressed in meters — shared with PdfScaleBarHelper's scale math.
    private const double MetersPerPoint = 0.0254 / 72.0;

    // PdfSharp/Acrobat practical maximum page dimension (~200 inches).
    private const double MaxPageDimensionPoints = 14400.0;

    /// <summary>
    /// Sizes a custom page so the map is drawn at <paramref name="webMercatorScale"/> (the viewer's
    /// on-screen scale) instead of being rescaled to fit a preset. Points-per-mercator-unit =
    /// webMercatorScale / MetersPerPoint; the frame is extent × that, and the page adds the layout
    /// chrome via <see cref="PdfMapLayout.PageSizeForFrame"/>. Orientation falls out of the extent.
    /// </summary>
    internal static (double PageWidth, double PageHeight) ComputePreserveScalePageSize(BoundingBox extent, double webMercatorScale, PdfMapDecorations decorations)
    {
        var pointsPerMercatorUnit = webMercatorScale / MetersPerPoint;

        var frameWidth = extent.Width * pointsPerMercatorUnit;
        var frameHeight = extent.Height * pointsPerMercatorUnit;

        var (pageWidth, pageHeight) = PdfMapLayout.PageSizeForFrame(frameWidth, frameHeight, decorations);

        if (pageWidth > MaxPageDimensionPoints || pageHeight > MaxPageDimensionPoints)
        {
            System.Diagnostics.Debug.WriteLine(
                $"ComputePreserveScalePageSize: required page {pageWidth:F0}x{pageHeight:F0}pt exceeds {MaxPageDimensionPoints}pt; clamping (map scale not fully preserved).");
            pageWidth = Math.Min(pageWidth, MaxPageDimensionPoints);
            pageHeight = Math.Min(pageHeight, MaxPageDimensionPoints);
        }

        return (pageWidth, pageHeight);
    }

    /// <summary>
    /// Page size for WriteLayers: preserve-scale sizes a custom page from the map scale; standard
    /// sizes honor orientation; Auto derives the page from the extent aspect ratio (disallowed for
    /// decorated exports, where the frame must be predictable — it falls back to A4 oriented by the extent).
    /// </summary>
    private static (double PageWidth, double PageHeight) ComputeLayersPageSize(PdfOptions baseOptions, BoundingBox mapExtent, bool isDecorated, PdfMapDecorations? decorations)
    {
        double pageWidth, pageHeight;

        if (isDecorated && decorations != null && baseOptions.PreserveMapScale && baseOptions.PreservedWebMercatorScale is > 0)
        {
            return ComputePreserveScalePageSize(mapExtent, baseOptions.PreservedWebMercatorScale.Value, decorations);
        }

        if (baseOptions.PageSize == PdfPageSize.Auto && isDecorated)
        {
            var landscape = mapExtent.Width > mapExtent.Height;
            pageWidth = landscape ? A4_HEIGHT : A4_WIDTH;
            pageHeight = landscape ? A4_WIDTH : A4_HEIGHT;
        }
        else if (baseOptions.PageSize == PdfPageSize.Auto)
        {
            // Calculate page size based on map extent aspect ratio
            var aspectRatio = mapExtent.Width / mapExtent.Height;

            // Use A4 as base, but adjust to match aspect ratio
            var baseWidth = A4_WIDTH;
            var baseHeight = A4_HEIGHT;

            pageWidth = Math.Max(baseWidth, baseHeight * aspectRatio);
            pageHeight = Math.Max(baseHeight, baseWidth / aspectRatio);

            // Ensure reasonable limits (PDF max is typically around 14,400 points)
            pageWidth = Math.Min(pageWidth, 14400);
            pageHeight = Math.Min(pageHeight, 14400);

            // Ensure minimum size
            pageWidth = Math.Max(pageWidth, 100);
            pageHeight = Math.Max(pageHeight, 100);
        }
        else if (baseOptions.PageSize == PdfPageSize.Custom)
        {
            pageWidth = baseOptions.CustomPageWidth ?? A4_WIDTH;
            pageHeight = baseOptions.CustomPageHeight ?? A4_HEIGHT;
        }
        else
        {
            // Any fixed preset (A0…A5, B2…B4, Letter, Legal, Tabloid); Get falls back to A4.
            (pageWidth, pageHeight) = PdfPageDimensions.Get(baseOptions.PageSize, baseOptions.PageOrientation);
        }

        return (pageWidth, pageHeight);
    }

    /// <summary>
    /// Writes geometry to PDF page using map extent transformation
    /// </summary>
    private static void WriteGeometryForLayer(
        XGraphics gfx,
        Geometry<Point> geometry,
        in MapPageTransform pageTransform,
        PdfOptions options)
    {
        if (geometry.IsNullOrEmpty())
            return;

        var transform = pageTransform;

        // Transform point from map coordinates to PDF coordinates
        XPoint TransformPoint(Point point) => transform.ToPage(point);

        // Write geometry based on type
        switch (geometry.Type)
        {
            case GeometryType.Point:
                WritePointForLayer(gfx, geometry, TransformPoint, options);
                break;

            case GeometryType.LineString:
                WriteLineStringForLayer(gfx, geometry, TransformPoint, options);
                break;

            case GeometryType.Polygon:
                WritePolygonForLayer(gfx, geometry, TransformPoint, options);
                break;

            case GeometryType.MultiPoint:
                if (geometry.Geometries != null)
                {
                    foreach (var pointGeo in geometry.Geometries)
                    {
                        WritePointForLayer(gfx, pointGeo, TransformPoint, options);
                    }
                }
                break;

            case GeometryType.MultiLineString:
                if (geometry.Geometries != null)
                {
                    foreach (var lineGeo in geometry.Geometries)
                    {
                        WriteLineStringForLayer(gfx, lineGeo, TransformPoint, options);
                    }
                }
                break;

            case GeometryType.MultiPolygon:
                if (geometry.Geometries != null)
                {
                    foreach (var polygonGeo in geometry.Geometries)
                    {
                        WritePolygonForLayer(gfx, polygonGeo, TransformPoint, options);
                    }
                }
                break;

            case GeometryType.GeometryCollection:
                if (geometry.Geometries != null)
                {
                    foreach (var subGeometry in geometry.Geometries)
                    {
                        WriteGeometryForLayer(gfx, subGeometry, pageTransform, options);
                    }
                }
                break;
        }
    }

    private static void WritePointForLayer(XGraphics gfx, Geometry<Point> geometry, Func<Point, XPoint> transform, PdfOptions options)
    {
        if (geometry.Points == null || geometry.Points.Count == 0)
            return;

        var point = geometry.Points[0];
        var pdfPoint = transform(point);

        var marker = options.PointMarker;

        // Reproduce the on-screen symbol when we have one; a fixed paper-size stamp centered on the point.
        if (marker != null && marker.HasVector)
        {
            DrawVectorMarker(gfx, marker, pdfPoint, options);
            return;
        }

        if (marker != null && marker.HasImage)
        {
            DrawImageMarker(gfx, marker, pdfPoint);
            return;
        }

        // Fallback: a filled/outlined circle.
        var radius = options.PointCircleRadius;

        // Fill first, then outline. Skip whichever is transparent (never paint white).
        var brush = GetBrush(options);
        if (brush != null)
        {
            gfx.DrawEllipse(brush, pdfPoint.X - radius, pdfPoint.Y - radius, radius * 2, radius * 2);
        }

        var pen = GetPen(options);
        if (pen != null)
        {
            gfx.DrawEllipse(pen, pdfPoint.X - radius, pdfPoint.Y - radius, radius * 2, radius * 2);
        }
    }

    private static void DrawVectorMarker(XGraphics gfx, PdfPointMarker marker, XPoint center, PdfOptions options)
    {
        var brush = GetBrush(options);
        var pen = GetPen(options);

        foreach (var figure in marker.Figures!)
        {
            if (figure.Points == null || figure.Points.Count < 2)
                continue;

            var pts = figure.Points.Select(p => new XPoint(center.X + p.X, center.Y + p.Y)).ToArray();

            // Mirror on-screen DrawGeometry(brush, pen, ...): fill then stroke.
            if (figure.IsClosed)
            {
                if (figure.IsFilled && brush != null)
                    gfx.DrawPolygon(brush, pts, XFillMode.Alternate);

                if (pen != null)
                    gfx.DrawPolygon(pen, pts);
            }
            else if (pen != null)
            {
                gfx.DrawLines(pen, pts);
            }
        }
    }

    private static void DrawImageMarker(XGraphics gfx, PdfPointMarker marker, XPoint center)
    {
        try
        {
            using var stream = new MemoryStream(marker.ImagePngBytes!, 0, marker.ImagePngBytes!.Length, false, true);
            var xImage = XImage.FromStream(() => stream);

            gfx.DrawImage(xImage, center.X - marker.Width / 2.0, center.Y - marker.Height / 2.0, marker.Width, marker.Height);

            xImage.Dispose();
        }
        catch (Exception)
        {
            // Unreadable marker image: skip rather than fail the export.
        }
    }

    private static void WriteLineStringForLayer(XGraphics gfx, Geometry<Point> geometry, Func<Point, XPoint> transform, PdfOptions options)
    {
        if (geometry.Points == null || geometry.Points.Count < 2)
            return;

        var pdfPoints = geometry.Points.Select(transform).ToArray();
        var pen = GetPen(options);
        if (pen != null)
            gfx.DrawLines(pen, pdfPoints);
    }

    private static void WritePolygonForLayer(XGraphics gfx, Geometry<Point> geometry, Func<Point, XPoint> transform, PdfOptions options)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            return;

        // Write exterior ring
        var exteriorRing = geometry.Geometries[0];
        if (exteriorRing.Points == null || exteriorRing.Points.Count < 3)
            return;

        var exteriorPoints = exteriorRing.Points.Select(transform).ToArray();

        var brush = GetBrush(options);
        var pen = GetPen(options);

        // Fill polygon only if a non-transparent fill is specified.
        if (brush != null)
        {
            gfx.DrawPolygon(brush, exteriorPoints, XFillMode.Alternate);
        }

        // Draw polygon outline only if the stroke is not transparent.
        if (pen != null)
        {
            gfx.DrawPolygon(pen, exteriorPoints);
        }

        // Draw interior rings (holes) if any
        for (int ringIndex = 1; ringIndex < geometry.Geometries.Count; ringIndex++)
        {
            var ring = geometry.Geometries[ringIndex];
            if (ring.Points != null && ring.Points.Count > 0)
            {
                var holePoints = ring.Points.Select(transform).ToArray();

                if (brush != null)
                {
                    gfx.DrawPolygon(brush, holePoints, XFillMode.Alternate);
                }

                if (pen != null)
                {
                    gfx.DrawPolygon(pen, holePoints);
                }
            }
        }
    }

    /// <summary>
    /// Writes raster tiles to PDF page using map extent transformation
    /// </summary>
    private static void WriteRasterTilesForLayer(
        XGraphics gfx,
        List<RasterTileData> tiles,
        in MapPageTransform pageTransform,
        PdfOptions baseOptions,
        double layerOpacity)
    {
        if (tiles == null || tiles.Count == 0)
            return;

        var transform = pageTransform;

        // Transform tile extent from map coordinates to PDF coordinates
        XRect TransformExtent(BoundingBox tileExtent) => transform.ToPage(tileExtent);

        // Draw each tile
        foreach (var tile in tiles)
        {
            try
            {
                if (tile.ImageBytes == null || tile.ImageBytes.Length == 0)
                    continue;

                // Convert byte[] to XImage
                using var stream = new MemoryStream(tile.ImageBytes, 0, tile.ImageBytes.Length, false, true);
                stream.Position = 0; // Reset position
                var xImage = XImage.FromStream(() => stream);

                // Transform tile extent to PDF coordinates
                var rect = TransformExtent(tile.WebMercatorExtent);

                // Apply opacity (note: PdfSharpCore doesn't directly support opacity in DrawImage,
                // but we can use a workaround with XGraphicsState if needed)
                // For now, draw the image - opacity is typically handled at the layer level
                gfx.DrawImage(xImage, rect);

                xImage.Dispose();
            }
            catch (Exception)
            {
                // Skip invalid tiles - continue with next tile
            }
        }
    }

    /// <summary>
    /// Default grouping policy: true => one OCG per map layer (grouped by LayerName);
    /// false => one OCG per symbolizer/raster entry.
    /// </summary>
    private const bool GroupByLayerName = true;

    /// <summary>
    /// A single toggleable PDF layer, aggregating all the input entries (raster + vector
    /// symbolizers) that belong to the same map layer.
    /// </summary>
    private sealed class RenderUnit
    {
        public string LayerName = string.Empty;
        public int OrderZIndex;
        public int FirstIndex;
        public List<RasterLayerPdfData> Rasters = new();
        public List<LayerPdfData> Vectors = new();

        public bool HasContent(Func<PdfMapText?, bool> isTextPrinted) =>
            Rasters.Any(r => r.Tiles != null && r.Tiles.Count > 0) ||
            Vectors.Any(v => (v.Features != null && v.Features.Count > 0) || (v.Labels != null && v.Labels.Count > 0) || (v.Texts != null && v.Texts.Any(isTextPrinted)));
    }

    /// <summary>
    /// Groups raster and vector layer entries into render units (one per toggleable PDF layer),
    /// preserving draw order by ZIndex and skipping units that have nothing to draw.
    /// </summary>
    private static List<RenderUnit> BuildRenderUnits(
        List<LayerPdfData> vectors,
        List<RasterLayerPdfData>? rasters,
        bool groupByLayerName,
        Func<PdfMapText?, bool> isTextPrinted)
    {
        // Flatten to a common list, preserving input order for stable tie-breaking.
        var items = new List<(int ZIndex, int Index, bool IsRaster, string Name, object Data)>();
        int index = 0;

        if (rasters != null)
        {
            foreach (var r in rasters)
            {
                var name = string.IsNullOrWhiteSpace(r.LayerName) ? "Raster Layer" : r.LayerName;
                items.Add((r.ZIndex, index++, true, name, r));
            }
        }

        foreach (var v in vectors)
        {
            var name = string.IsNullOrWhiteSpace(v.LayerName) ? "Vector Layer" : v.LayerName;
            items.Add((v.ZIndex, index++, false, name, v));
        }

        var units = new List<RenderUnit>();
        var byKey = new Dictionary<string, RenderUnit>();

        foreach (var item in items)
        {
            // Group key: by layer name, or unique per item to disable grouping.
            var key = groupByLayerName ? item.Name : ("__" + item.Index);

            if (!byKey.TryGetValue(key, out var unit))
            {
                unit = new RenderUnit
                {
                    LayerName = item.Name,
                    OrderZIndex = item.ZIndex,
                    FirstIndex = item.Index
                };
                byKey[key] = unit;
                units.Add(unit);
            }
            else if (item.ZIndex < unit.OrderZIndex)
            {
                unit.OrderZIndex = item.ZIndex;
            }

            if (item.IsRaster)
                unit.Rasters.Add((RasterLayerPdfData)item.Data);
            else
                unit.Vectors.Add((LayerPdfData)item.Data);
        }

        // Keep only units with drawable content; order by ZIndex then first appearance.
        return units
            .Where(u => u.HasContent(isTextPrinted))
            .OrderBy(u => u.OrderZIndex)
            .ThenBy(u => u.FirstIndex)
            .ToList();
    }

    /// <summary>
    /// Draws a render unit (rasters beneath vectors) onto the given graphics target.
    /// Shared by the layered (per-form) and non-layered (direct page) paths.
    /// </summary>
    private static void DrawUnit(
        XGraphics target,
        RenderUnit unit,
        in MapPageTransform pageTransform,
        PdfOptions baseOptions,
        Func<PdfMapText?, bool> isTextPrinted)
    {
        // Rasters first (drawn beneath the vector features).
        foreach (var rasterLayerData in unit.Rasters)
        {
            if (rasterLayerData.Tiles == null || rasterLayerData.Tiles.Count == 0)
                continue;

            var combinedOpacity = baseOptions.Opacity * rasterLayerData.Opacity;
            WriteRasterTilesForLayer(target, rasterLayerData.Tiles, pageTransform, baseOptions, combinedOpacity);
        }

        // Then vector symbolizer entries, in their original order.
        foreach (var layerData in unit.Vectors)
        {
            var hasFeatures = layerData.Features is { Count: > 0 };
            var hasLabels = layerData.Labels is { Count: > 0 };
            var hasTexts = layerData.Texts?.Any(isTextPrinted) ?? false;

            if (!hasFeatures && !hasLabels && !hasTexts)
                continue;

            var combinedOpacity = baseOptions.Opacity * layerData.Opacity;

            if (hasFeatures)
            {
                var layerOptions = new PdfOptions
                {
                    StrokeColor = layerData.Options.StrokeColor,
                    FillColor = layerData.Options.FillColor,
                    StrokeWidth = layerData.Options.StrokeWidth,
                    Opacity = combinedOpacity,
                    PointCircleRadius = layerData.Options.PointCircleRadius,
                    PointMarker = layerData.Options.PointMarker
                };

                foreach (var feature in layerData.Features)
                {
                    if (feature?.TheGeometry == null || feature.TheGeometry.IsNullOrEmpty())
                        continue;

                    WriteGeometryForLayer(target, feature.TheGeometry, pageTransform, layerOptions);
                }
            }

            // Labels sit on top of this layer's geometry, at their transformed map-space anchors.
            if (hasLabels)
            {
                foreach (var label in layerData.Labels!)
                {
                    if (label?.Glyphs is not { IsValid: true } || label.Anchor == null)
                        continue;

                    if (label.HasLayout)
                    {
                        if (!label.IsLeftOut)
                            PdfMapComposer.DrawPlacedFeatureLabel(target, label.Glyphs, label.PageCentre, label.Angle, label.Color, layerData.LabelHalo, layerData.LabelHaloRadius);

                        continue;
                    }

                    var anchor = pageTransform.ToPage(label.Anchor);
                    PdfMapComposer.DrawFeatureLabel(target, label.Glyphs, anchor, label.Color);
                }
            }

            if (hasTexts)
            {
                foreach (var text in layerData.Texts!)
                {
                    if (!isTextPrinted(text))
                        continue;

                    PdfMapComposer.DrawMapText(target, text!, pageTransform.ToPage(text!.Anchor), combinedOpacity);
                }
            }
        }
    }

    /// <summary>
    /// Creates a PDF Optional Content Group (OCG / toggleable layer) and returns its indirect
    /// reference. The OCG is made an indirect object so the reference is valid immediately.
    /// </summary>
    private static PdfReference CreatePdfLayer(PdfDocument document, string layerName)
    {
        // Create the OCG dictionary and make it an indirect object. Without this,
        // PdfArray.Add embeds the dictionary inline and ocg.Reference stays null.
        var ocg = new PdfDictionary(document);
        ocg.Elements["/Type"] = new PdfName("/OCG");
        ocg.Elements["/Name"] = new PdfString(layerName ?? string.Empty, PdfStringEncoding.Unicode);
        document.Internals.AddObject(ocg);

        var catalog = document.Internals.Catalog;

        // Create the /OCProperties tree once, with a default configuration (/D).
        if (catalog.Elements["/OCProperties"] == null)
        {
            var ocProperties = new PdfDictionary(document);
            ocProperties.Elements["/OCGs"] = new PdfArray(document);

            var d = new PdfDictionary(document);
            d.Elements["/Name"] = new PdfString("Default", PdfStringEncoding.Unicode);
            d.Elements["/BaseState"] = new PdfName("/ON");
            d.Elements["/Order"] = new PdfArray(document);
            d.Elements["/ON"] = new PdfArray(document);
            ocProperties.Elements["/D"] = d;

            catalog.Elements["/OCProperties"] = ocProperties;
        }

        var ocProps = (PdfDictionary)catalog.Elements["/OCProperties"];
        var dDict = (PdfDictionary)ocProps.Elements["/D"];

        // Register the OCG's indirect reference in /OCGs, the default /Order, and /ON (visible).
        ((PdfArray)ocProps.Elements["/OCGs"]).Elements.Add(ocg.Reference);
        ((PdfArray)dDict.Elements["/Order"]).Elements.Add(ocg.Reference);
        ((PdfArray)dDict.Elements["/ON"]).Elements.Add(ocg.Reference);

        return ocg.Reference;
    }

    /// <summary>
    /// Registers the OCG reference under a unique name in the page's /Resources /Properties
    /// dictionary and returns that name (e.g. "/oc0") for use as a BDC marked-content operand.
    /// </summary>
    private static string RegisterOptionalContentProperty(PdfPage page, PdfReference ocgRef, int index)
    {
        var document = page.Owner;

        // page.Resources is the same resource dictionary the page's XGraphics uses.
        var resources = page.Resources;

        var properties = resources.Elements.GetDictionary("/Properties");
        if (properties == null)
        {
            properties = new PdfDictionary(document);
            resources.Elements["/Properties"] = properties;
        }

        var name = "/oc" + index;
        properties.Elements[name] = ocgRef;
        return name;
    }

    /// <summary>
    /// Captures the set of content-stream dictionaries currently attached to the page.
    /// </summary>
    private static HashSet<PdfDictionary> SnapshotContentStreams(PdfPage page)
    {
        var set = new HashSet<PdfDictionary>();
        foreach (var item in page.Contents.Elements)
        {
            var dict = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
            if (dict != null)
                set.Add(dict);
        }
        return set;
    }

    /// <summary>
    /// Wraps every content stream added to the page since <paramref name="existing"/> was captured
    /// in an optional-content marked-content sequence (/OC name BDC ... EMC). The streams are
    /// already finalized (their XGraphics is disposed) and not yet compressed, so the byte
    /// prepend/append is safe; PdfSharpCore compresses them on save.
    /// </summary>
    private static void WrapNewContentStreamsWithOptionalContent(PdfPage page, HashSet<PdfDictionary> existing, string propertyName)
    {
        var bdcBytes = System.Text.Encoding.ASCII.GetBytes("/OC " + propertyName + " BDC\n");
        var emcBytes = System.Text.Encoding.ASCII.GetBytes("\nEMC\n");

        foreach (var item in page.Contents.Elements)
        {
            var dict = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
            if (dict == null || existing.Contains(dict))
                continue;

            var currentBytes = dict.Stream?.Value;
            if (currentBytes == null)
            {
                dict.CreateStream(ConcatBytes(bdcBytes, emcBytes));
            }
            else
            {
                dict.Stream.Value = ConcatBytes(bdcBytes, currentBytes, emcBytes);
            }
        }
    }

    private static byte[] ConcatBytes(params byte[][] arrays)
    {
        var length = arrays.Sum(a => a.Length);
        var result = new byte[length];
        var offset = 0;
        foreach (var a in arrays)
        {
            Buffer.BlockCopy(a, 0, result, offset, a.Length);
            offset += a.Length;
        }
        return result;
    }


}