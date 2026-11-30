using System.Globalization;
using System.Text;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Eps;

/// <summary>
/// EPS writer for converting Geometry and Feature types to EPS format
/// </summary>
public static class EpsWriter
{
    private const string EPS_VERSION = "3.0";

    /// <summary>
    /// Converts Geometry to EPS string
    /// </summary>
    public static string Write(Geometry<Point> geometry, EpsOptions? options = null)
    {
        if (geometry == null)
            throw new ArgumentNullException(nameof(geometry));

        options ??= new EpsOptions();

        var sb = new StringBuilder();

        // Write EPS header
        WriteEpsHeader(geometry, options, sb);

        // Write PostScript prolog (optional setup)
        WriteProlog(options, sb);

        // Write geometry as PostScript commands
        WriteGeometry(geometry, options, sb);

        // Write footer
        sb.AppendLine("%%EOF");

        return sb.ToString();
    }

    /// <summary>
    /// Converts Feature to EPS string
    /// </summary>
    public static string Write(Feature<Point> feature, EpsOptions? options = null)
    {
        if (feature == null)
            throw new ArgumentNullException(nameof(feature));

        options ??= new EpsOptions();

        var sb = new StringBuilder();

        // Write EPS header
        WriteEpsHeader(feature.TheGeometry, options, sb);

        // Write Feature attributes as comments if enabled
        if (options.PreserveFeatureAttributes && feature.Attributes != null)
        {
            foreach (var attr in feature.Attributes)
            {
                sb.AppendLine($"%%{attr.Key}: {attr.Value}");
            }
        }

        // Write PostScript prolog
        WriteProlog(options, sb);

        // Write geometry as PostScript commands
        WriteGeometry(feature.TheGeometry, options, sb);

        // Write footer
        sb.AppendLine("%%EOF");

        return sb.ToString();
    }

    /// <summary>
    /// Writes Geometry to EPS file
    /// </summary>
    public static string WriteToFile(Geometry<Point> geometry, string filePath, EpsOptions? options = null)
    {
        var epsContent = Write(geometry, options);
        File.WriteAllText(filePath, epsContent);
        return filePath;
    }

    /// <summary>
    /// Writes Feature to EPS file
    /// </summary>
    public static string WriteToFile(Feature<Point> feature, string filePath, EpsOptions? options = null)
    {
        var epsContent = Write(feature, options);
        File.WriteAllText(filePath, epsContent);
        return filePath;
    }

    /// <summary>
    /// One picture of many features (a whole layer), <paramref name="width"/> points wide (540 pt fits an A4 or
    /// Letter page): the features are scaled to fit (<see cref="PictureFrame"/>), north up, all drawn with the
    /// style in <paramref name="options"/> (line width and point radius in points). Empty geometries are skipped.
    /// </summary>
    public static string WriteFeatures(IEnumerable<Feature<Point>> features, EpsOptions? options = null, double width = 540, double margin = 18)
    {
        if (features == null)
            throw new ArgumentNullException(nameof(features));

        options ??= new EpsOptions();

        var list = features.Where(f => f?.TheGeometry != null && !f.TheGeometry.IsNullOrEmpty()).ToList();

        var sb = new StringBuilder();

        PictureFrame? frame = null;

        if (list.Count > 0)
        {
            var extent = BoundingBox.GetMergedBoundingBox(list.Select(f => f.TheGeometry.GetBoundingBox()));

            frame = PictureFrame.Fit(extent, width, margin, yDown: false);
        }

        var pictureWidth = frame?.Width ?? width;
        var pictureHeight = frame?.Height ?? width;

        sb.AppendLine($"%!PS-Adobe-{EPS_VERSION} EPSF-{EPS_VERSION}");
        sb.AppendLine($"%%Creator: {options.Creator}");

        if (!string.IsNullOrEmpty(options.Title))
            sb.AppendLine($"%%Title: {options.Title}");

        // the DSC bounding box is in whole points; the exact one follows
        sb.AppendLine(FormattableString.Invariant($"%%BoundingBox: 0 0 {(int)Math.Ceiling(pictureWidth)} {(int)Math.Ceiling(pictureHeight)}"));
        sb.AppendLine($"%%HiResBoundingBox: 0 0 {FormatCoordinate(pictureWidth, options)} {FormatCoordinate(pictureHeight, options)}");
        sb.AppendLine("%%EndComments");

        WriteProlog(options, sb);

        sb.AppendLine("1 setlinejoin 1 setlinecap");

        if (frame != null)
        {
            foreach (var feature in list)
                WriteGeometry(frame.ToPicture(feature.TheGeometry), options, sb);
        }

        sb.AppendLine("grestore");
        sb.AppendLine("saveobj restore");
        sb.AppendLine("%%EOF");

        return sb.ToString();
    }

    /// <inheritdoc cref="WriteFeatures(IEnumerable{Feature{Point}}, EpsOptions?, double, double)"/>
    public static string WriteFeaturesToFile(IEnumerable<Feature<Point>> features, string filePath, EpsOptions? options = null, double width = 540, double margin = 18)
    {
        File.WriteAllText(filePath, WriteFeatures(features, options, width, margin));
        return filePath;
    }

    /// <summary>
    /// Writes EPS header with bounding box
    /// </summary>
    private static void WriteEpsHeader(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        sb.AppendLine($"%!PS-Adobe-{EPS_VERSION} EPSF-{EPS_VERSION}");

        // Creator
        sb.AppendLine($"%%Creator: {options.Creator}");

        // Title
        if (!string.IsNullOrEmpty(options.Title))
        {
            sb.AppendLine($"%%Title: {options.Title}");
        }

        // Bounding Box
        if (geometry.IsNullOrEmpty())
        {
            sb.AppendLine("%%BoundingBox: 0 0 100 100");
        }
        else
        {
            var bbox = geometry.GetBoundingBox();
            var paddingX = bbox.Width * options.BoundingBoxPadding;
            var paddingY = bbox.Height * options.BoundingBoxPadding;

            var llx = bbox.XMin - paddingX;
            var lly = bbox.YMin - paddingY;
            var urx = bbox.XMax + paddingX;
            var ury = bbox.YMax + paddingY;

            sb.AppendLine($"%%BoundingBox: {FormatCoordinate(llx, options)} {FormatCoordinate(lly, options)} {FormatCoordinate(urx, options)} {FormatCoordinate(ury, options)}");
        }

        sb.AppendLine("%%EndComments");
    }

    /// <summary>
    /// Writes PostScript prolog (setup code)
    /// </summary>
    private static void WriteProlog(EpsOptions options, StringBuilder sb)
    {
        sb.AppendLine("%%BeginProlog");
        sb.AppendLine("/saveobj save def");
        sb.AppendLine("gsave");
        sb.AppendLine("%%EndProlog");
    }

    /// <summary>
    /// Writes geometry as PostScript commands
    /// </summary>
    private static void WriteGeometry(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.IsNullOrEmpty())
            return;

        switch (geometry.Type)
        {
            case GeometryType.Point:
                WritePoint(geometry, options, sb);
                break;

            case GeometryType.LineString:
                WriteLineString(geometry, options, sb);
                break;

            case GeometryType.Polygon:
                WritePolygon(geometry, options, sb);
                break;

            case GeometryType.MultiPoint:
                WriteMultiPoint(geometry, options, sb);
                break;

            case GeometryType.MultiLineString:
                WriteMultiLineString(geometry, options, sb);
                break;

            case GeometryType.MultiPolygon:
                WriteMultiPolygon(geometry, options, sb);
                break;

            case GeometryType.GeometryCollection:
                WriteGeometryCollection(geometry, options, sb);
                break;

            default:
                throw new NotImplementedException($"Geometry type {geometry.Type} is not supported for EPS export");
        }
    }

    /// <summary>
    /// Writes Point as PostScript commands
    /// </summary>
    private static void WritePoint(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Points == null || geometry.Points.Count == 0)
            throw new ArgumentException("Point geometry must have at least one point");

        // a circle: a path from a point to itself has no length and draws nothing
        var point = geometry.Points[0];
        sb.AppendLine("newpath");
        sb.AppendLine($"{FormatCoordinate(point.X, options)} {FormatCoordinate(point.Y, options)} {FormatCoordinate(options.PointRadius, options)} 0 360 arc closepath");

        FillAndStroke(options, sb, evenOdd: false);
    }

    /// <summary>
    /// Writes LineString as PostScript commands
    /// </summary>
    private static void WriteLineString(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Points == null || geometry.Points.Count < 2)
            throw new ArgumentException("LineString geometry must have at least two points");

        sb.AppendLine("newpath");
        var firstPoint = geometry.Points[0];
        sb.AppendLine($"{FormatCoordinate(firstPoint.X, options)} {FormatCoordinate(firstPoint.Y, options)} moveto");

        for (int i = 1; i < geometry.Points.Count; i++)
        {
            var point = geometry.Points[i];
            sb.AppendLine($"{FormatCoordinate(point.X, options)} {FormatCoordinate(point.Y, options)} lineto");
        }

        ApplyStyling(options, sb);
        sb.AppendLine("stroke");
    }

    /// <summary>
    /// Writes Polygon as PostScript commands
    /// </summary>
    private static void WritePolygon(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            throw new ArgumentException("Polygon geometry must have at least one ring");

        // Write exterior ring
        var exteriorRing = geometry.Geometries[0];
        if (exteriorRing.Points == null || exteriorRing.Points.Count < 3)
            throw new ArgumentException("Polygon exterior ring must have at least three points");

        sb.AppendLine("newpath");
        var firstPoint = exteriorRing.Points[0];
        sb.AppendLine($"{FormatCoordinate(firstPoint.X, options)} {FormatCoordinate(firstPoint.Y, options)} moveto");

        for (int i = 1; i < exteriorRing.Points.Count; i++)
        {
            var point = exteriorRing.Points[i];
            sb.AppendLine($"{FormatCoordinate(point.X, options)} {FormatCoordinate(point.Y, options)} lineto");
        }

        // every ring is closed on its own: closepath only closes the subpath it ends
        sb.AppendLine("closepath");

        // Write interior rings (holes) if any
        for (int ringIndex = 1; ringIndex < geometry.Geometries.Count; ringIndex++)
        {
            var ring = geometry.Geometries[ringIndex];
            if (ring.Points != null && ring.Points.Count > 0)
            {
                var holeFirstPoint = ring.Points[0];
                sb.AppendLine($"{FormatCoordinate(holeFirstPoint.X, options)} {FormatCoordinate(holeFirstPoint.Y, options)} moveto");
                for (int i = 1; i < ring.Points.Count; i++)
                {
                    var point = ring.Points[i];
                    sb.AppendLine($"{FormatCoordinate(point.X, options)} {FormatCoordinate(point.Y, options)} lineto");
                }
                sb.AppendLine("closepath");
            }
        }

        // holes are cut whatever the direction of their rings
        FillAndStroke(options, sb, evenOdd: true);
    }

    /// <summary>
    /// Fills the current path with the fill colour (if any) and then strokes it. The fill runs inside
    /// gsave/grestore because fill consumes the path, which would leave nothing to stroke.
    /// </summary>
    private static void FillAndStroke(EpsOptions options, StringBuilder sb, bool evenOdd)
    {
        if (options.FillColor.HasValue)
        {
            sb.AppendLine("gsave");
            sb.AppendLine($"{options.GetFillColorString()} setrgbcolor");
            sb.AppendLine(evenOdd ? "eofill" : "fill");
            sb.AppendLine("grestore");
        }

        ApplyStyling(options, sb);
        sb.AppendLine("stroke");
    }

    /// <summary>
    /// Writes MultiPoint as PostScript commands
    /// </summary>
    private static void WriteMultiPoint(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            throw new ArgumentException("MultiPoint geometry must have at least one point");

        foreach (var pointGeo in geometry.Geometries)
        {
            WritePoint(pointGeo, options, sb);
        }
    }

    /// <summary>
    /// Writes MultiLineString as PostScript commands
    /// </summary>
    private static void WriteMultiLineString(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            throw new ArgumentException("MultiLineString geometry must have at least one line string");

        foreach (var lineGeo in geometry.Geometries)
        {
            WriteLineString(lineGeo, options, sb);
        }
    }

    /// <summary>
    /// Writes MultiPolygon as PostScript commands
    /// </summary>
    private static void WriteMultiPolygon(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            throw new ArgumentException("MultiPolygon geometry must have at least one polygon");

        foreach (var polygonGeo in geometry.Geometries)
        {
            WritePolygon(polygonGeo, options, sb);
        }
    }

    /// <summary>
    /// Writes GeometryCollection as PostScript commands
    /// </summary>
    private static void WriteGeometryCollection(Geometry<Point> geometry, EpsOptions options, StringBuilder sb)
    {
        if (geometry.Geometries == null || geometry.Geometries.Count == 0)
            throw new ArgumentException("GeometryCollection must have at least one geometry");

        foreach (var subGeometry in geometry.Geometries)
        {
            WriteGeometry(subGeometry, options, sb);
        }
    }

    /// <summary>
    /// Applies styling (stroke color, line width) for non-polygon geometries
    /// </summary>
    private static void ApplyStyling(EpsOptions options, StringBuilder sb)
    {
        // Set stroke color
        if (options.StrokeColor.HasValue)
        {
            sb.AppendLine($"{options.GetStrokeColorString()} setrgbcolor");
        }
        else
        {
            sb.AppendLine("0 0 0 setrgbcolor"); // Default black
        }
        
        // Set line width
        sb.AppendLine($"{FormatCoordinate(options.StrokeWidth, options)} setlinewidth");
    }

    /// <summary>
    /// Formats coordinate with specified precision
    /// </summary>
    private static string FormatCoordinate(double value, EpsOptions options)
    {
        return value.ToString($"F{options.CoordinatePrecision}", CultureInfo.InvariantCulture);
    }
}
