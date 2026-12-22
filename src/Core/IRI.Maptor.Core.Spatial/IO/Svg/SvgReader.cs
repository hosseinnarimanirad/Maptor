using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Svg;

/// <summary>
/// SVG reader for parsing SVG XML and converting to Geometry and Feature types
/// </summary>
public static class SvgReader
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>
    /// Reads SVG from file and converts to Geometry
    /// </summary>
    public static Geometry<Point> ReadFromFile(string filePath, int srid = 0)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("SVG file not found", filePath);

        var content = File.ReadAllText(filePath);
        return Read(content, srid);
    }

    /// <summary>
    /// Reads SVG from string and converts to Geometry
    /// </summary>
    public static Geometry<Point> Read(string svgContent, int srid = 0)
    {
        if (string.IsNullOrWhiteSpace(svgContent))
            return Geometry<Point>.Empty;

        try
        {
            var doc = XDocument.Parse(svgContent);
            var svgElement = doc.Root;

            if (svgElement == null || svgElement.Name.LocalName != "svg")
                throw new InvalidOperationException("SVG root element not found");

            // Find all geometry elements (circle, polyline, polygon, path, g)
            var geometries = new List<Geometry<Point>>();
            ParseSvgElement(svgElement, geometries, srid);

            if (geometries.Count == 0)
                return Geometry<Point>.Empty;

            if (geometries.Count == 1)
                return geometries[0];

            // Multiple geometries - create GeometryCollection
            return Geometry<Point>.Create(geometries, GeometryType.GeometryCollection, srid);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Error parsing SVG: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Reads SVG from file and converts to Feature
    /// </summary>
    public static Feature<Point> ReadFeatureFromFile(string filePath, int srid = 0, bool preserveAttributes = true)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("SVG file not found", filePath);

        var content = File.ReadAllText(filePath);
        return ReadFeature(content, srid, preserveAttributes);
    }

    /// <summary>
    /// Reads SVG from string and converts to Feature
    /// </summary>
    public static Feature<Point> ReadFeature(string svgContent, int srid = 0, bool preserveAttributes = true)
    {
        var geometry = Read(svgContent, srid);
        var attributes = new Dictionary<string, object>();

        if (preserveAttributes)
        {
            try
            {
                var doc = XDocument.Parse(svgContent);
                var svgElement = doc.Root;

                if (svgElement != null)
                {
                    // Extract attributes from the first geometry element found
                    var firstGeometryElement = FindFirstGeometryElement(svgElement);
                    if (firstGeometryElement != null)
                    {
                        ExtractAttributes(firstGeometryElement, attributes);
                    }
                }
            }
            catch
            {
                // If attribute extraction fails, continue with empty attributes
            }
        }

        return new Feature<Point>(geometry, attributes);
    }

    private static void ParseSvgElement(XElement element, List<Geometry<Point>> geometries, int srid)
    {
        var localName = element.Name.LocalName;

        switch (localName)
        {
            case "circle":
                var circleGeo = ParseCircle(element, srid);
                if (circleGeo != null)
                    geometries.Add(circleGeo);
                break;

            case "polyline":
                var polylineGeo = ParsePolyline(element, srid);
                if (polylineGeo != null)
                    geometries.Add(polylineGeo);
                break;

            case "polygon":
                var polygonGeo = ParsePolygon(element, srid);
                if (polygonGeo != null)
                    geometries.Add(polygonGeo);
                break;

            case "path":
                var pathGeos = ParsePath(element, srid);
                geometries.AddRange(pathGeos);
                break;

            case "g":
                // Group - recursively parse children
                foreach (var child in element.Elements())
                {
                    ParseSvgElement(child, geometries, srid);
                }
                break;

            case "svg":
                // Root element - parse children
                foreach (var child in element.Elements())
                {
                    ParseSvgElement(child, geometries, srid);
                }
                break;
        }
    }

    private static Geometry<Point>? ParseCircle(XElement element, int srid)
    {
        var cxAttr = element.Attribute("cx");
        var cyAttr = element.Attribute("cy");

        if (cxAttr == null || cyAttr == null)
            return null;

        if (double.TryParse(cxAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double cx) &&
            double.TryParse(cyAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double cy))
        {
            return Geometry<Point>.Create(cx, cy, srid);
        }

        return null;
    }

    private static Geometry<Point>? ParsePolyline(XElement element, int srid)
    {
        var pointsAttr = element.Attribute("points");
        if (pointsAttr == null || string.IsNullOrWhiteSpace(pointsAttr.Value))
            return null;

        var points = ParsePointsString(pointsAttr.Value);
        if (points.Count < 2)
            return null;

        return Geometry<Point>.Create(points, GeometryType.LineString, srid);
    }

    private static Geometry<Point>? ParsePolygon(XElement element, int srid)
    {
        var pointsAttr = element.Attribute("points");
        if (pointsAttr == null || string.IsNullOrWhiteSpace(pointsAttr.Value))
            return null;

        var points = ParsePointsString(pointsAttr.Value);
        if (points.Count < 3)
            return null;

        // Create polygon with single ring
        var ring = Geometry<Point>.Create(points, GeometryType.LineString, srid);
        return Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, srid);
    }

    private static List<Geometry<Point>> ParsePath(XElement element, int srid)
    {
        var dAttr = element.Attribute("d");
        if (dAttr == null || string.IsNullOrWhiteSpace(dAttr.Value))
            return new List<Geometry<Point>>();

        return ParsePathData(dAttr.Value, srid);
    }

    /// <summary>
    /// Parses SVG path data (SVG 1.1, section 8.3): all commands, absolute and relative, with implicit
    /// repeats. Curves and arcs are turned into line segments at the tolerance every reader uses
    /// (<see cref="CurveReading"/>). A subpath closed with Z becomes a polygon
    /// (its ring does not repeat the first point); an open subpath becomes a line string. Parsing stops at
    /// the first error and keeps what was read before it, as SVG renderers do.
    /// </summary>
    private static List<Geometry<Point>> ParsePathData(string pathData, int srid)
    {
        var geometries = new List<Geometry<Point>>();
        var points = new List<Point>();
        var scanner = new PathScanner(pathData);

        double x = 0, y = 0;            // current point
        double startX = 0, startY = 0;  // start of the subpath
        double controlX = 0, controlY = 0;
        char previous = ' ';            // previous command, upper case
        char command = ' ';

        void Flush(bool closed)
        {
            if (closed && points.Count > 1 && points[points.Count - 1].X == points[0].X && points[points.Count - 1].Y == points[0].Y)
                points.RemoveAt(points.Count - 1);

            if (closed && points.Count >= 3)
            {
                var ring = Geometry<Point>.Create(points.ToList(), GeometryType.LineString, srid);
                geometries.Add(Geometry<Point>.Create(new List<Geometry<Point>> { ring }, GeometryType.Polygon, srid));
            }
            else if (points.Count >= 2)
            {
                geometries.Add(Geometry<Point>.Create(points.ToList(), GeometryType.LineString, srid));
            }

            points.Clear();
        }

        void LineTo(double newX, double newY)
        {
            if (points.Count == 0)
                points.Add(new Point(x, y));

            points.Add(new Point(newX, newY));
            x = newX;
            y = newY;
        }

        try
        {
            while (!scanner.AtEnd)
            {
                if (scanner.TryReadCommand(out var letter))
                    command = letter;
                else if (command == ' ' || char.ToUpperInvariant(command) == 'Z')
                    break; // numbers without a command

                var relative = char.IsLower(command);
                var baseX = relative ? x : 0;
                var baseY = relative ? y : 0;
                var upper = char.ToUpperInvariant(command);

                switch (upper)
                {
                    case 'M':
                        Flush(closed: false);
                        x = baseX + scanner.ReadNumber();
                        y = baseY + scanner.ReadNumber();
                        startX = x;
                        startY = y;
                        points.Add(new Point(x, y));
                        command = relative ? 'l' : 'L'; // further pairs are line-tos
                        break;

                    case 'L':
                        var lx = baseX + scanner.ReadNumber();
                        LineTo(lx, baseY + scanner.ReadNumber());
                        break;

                    case 'H':
                        LineTo(baseX + scanner.ReadNumber(), y);
                        break;

                    case 'V':
                        LineTo(x, baseY + scanner.ReadNumber());
                        break;

                    case 'C':
                    case 'S':
                    {
                        double c1x, c1y;
                        if (upper == 'C')
                        {
                            c1x = baseX + scanner.ReadNumber();
                            c1y = baseY + scanner.ReadNumber();
                        }
                        else
                        {
                            // reflection of the previous cubic's second control point
                            var smooth = previous == 'C' || previous == 'S';
                            c1x = smooth ? 2 * x - controlX : x;
                            c1y = smooth ? 2 * y - controlY : y;
                        }

                        var c2x = baseX + scanner.ReadNumber();
                        var c2y = baseY + scanner.ReadNumber();
                        var ex = baseX + scanner.ReadNumber();
                        var ey = baseY + scanner.ReadNumber();

                        foreach (var p in CurveReading.BezierToPoints(new Point(x, y), new Point(c1x, c1y), new Point(c2x, c2y), new Point(ex, ey), srid).Skip(1))
                            LineTo(p.X, p.Y);

                        controlX = c2x;
                        controlY = c2y;
                        break;
                    }

                    case 'Q':
                    case 'T':
                    {
                        double qx, qy;
                        if (upper == 'Q')
                        {
                            qx = baseX + scanner.ReadNumber();
                            qy = baseY + scanner.ReadNumber();
                        }
                        else
                        {
                            var smooth = previous == 'Q' || previous == 'T';
                            qx = smooth ? 2 * x - controlX : x;
                            qy = smooth ? 2 * y - controlY : y;
                        }

                        var ex = baseX + scanner.ReadNumber();
                        var ey = baseY + scanner.ReadNumber();

                        // the same curve as a cubic: each control point two thirds of the way to the quadratic's one
                        var q1 = new Point(x + 2 * (qx - x) / 3, y + 2 * (qy - y) / 3);
                        var q2 = new Point(ex + 2 * (qx - ex) / 3, ey + 2 * (qy - ey) / 3);

                        foreach (var p in CurveReading.BezierToPoints(new Point(x, y), q1, q2, new Point(ex, ey), srid).Skip(1))
                            LineTo(p.X, p.Y);

                        controlX = qx;
                        controlY = qy;
                        break;
                    }

                    case 'A':
                    {
                        var rx = scanner.ReadNumber();
                        var ry = scanner.ReadNumber();
                        var rotation = scanner.ReadNumber();
                        var largeArc = scanner.ReadFlag();
                        var sweep = scanner.ReadFlag();
                        var ex = baseX + scanner.ReadNumber();
                        var ey = baseY + scanner.ReadNumber();

                        foreach (var p in FlattenArc(x, y, rx, ry, rotation, largeArc, sweep, ex, ey, srid))
                            LineTo(p.X, p.Y);
                        break;
                    }

                    case 'Z':
                        Flush(closed: true);
                        x = startX;
                        y = startY;
                        break;

                    default:
                        throw new FormatException($"Unknown path command '{command}'.");
                }

                previous = upper;
            }
        }
        catch (FormatException)
        {
            // keep the geometry read before the error
        }

        Flush(closed: false);

        return geometries;
    }

    /// <summary>
    /// Points along an elliptical arc from (x1, y1) to (x2, y2), excluding the start and ending exactly at
    /// (x2, y2). Endpoint-to-centre conversion of SVG 1.1, appendix F.6.5, with radii scaled up per F.6.6.
    /// </summary>
    private static List<Point> FlattenArc(double x1, double y1, double rx, double ry, double rotationDegrees,
        bool largeArc, bool sweep, double x2, double y2, int srid)
    {
        var result = new List<Point>();

        if (x1 == x2 && y1 == y2)
            return result;

        rx = Math.Abs(rx);
        ry = Math.Abs(ry);

        if (rx == 0 || ry == 0)
        {
            result.Add(new Point(x2, y2));
            return result;
        }

        var phi = rotationDegrees * Math.PI / 180.0;
        var cos = Math.Cos(phi);
        var sin = Math.Sin(phi);

        var dx2 = (x1 - x2) / 2;
        var dy2 = (y1 - y2) / 2;
        var x1p = cos * dx2 + sin * dy2;
        var y1p = -sin * dx2 + cos * dy2;

        var lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lambda > 1)
        {
            rx *= Math.Sqrt(lambda);
            ry *= Math.Sqrt(lambda);
        }

        var numerator = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
        var denominator = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
        var coefficient = Math.Sqrt(Math.Max(0, numerator / denominator)) * (largeArc == sweep ? -1 : 1);
        var cxp = coefficient * rx * y1p / ry;
        var cyp = -coefficient * ry * x1p / rx;

        var cx = cos * cxp - sin * cyp + (x1 + x2) / 2;
        var cy = sin * cxp + cos * cyp + (y1 + y2) / 2;

        var theta1 = Angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
        var deltaTheta = Angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);

        if (!sweep && deltaTheta > 0)
            deltaTheta -= 2 * Math.PI;
        else if (sweep && deltaTheta < 0)
            deltaTheta += 2 * Math.PI;

        result.AddRange(CurveReading.EllipticArcToPoints(new Point(cx, cy), rx, ry, phi, theta1, deltaTheta, srid).Skip(1));

        // the end is the given point, exactly
        result[result.Count - 1] = new Point(x2, y2);

        return result;
    }

    /// <summary>Signed angle from vector u to vector v, in radians.</summary>
    private static double Angle(double ux, double uy, double vx, double vy)
    {
        return Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
    }

    /// <summary>Reads the tokens of SVG path data: command letters, numbers and arc flags.</summary>
    private sealed class PathScanner
    {
        private const string Commands = "MmLlHhVvCcSsQqTtAaZz";

        private readonly string text;
        private int position;

        public PathScanner(string text)
        {
            this.text = text;
        }

        public bool AtEnd
        {
            get
            {
                SkipSeparators();
                return position >= text.Length;
            }
        }

        public bool TryReadCommand(out char command)
        {
            SkipSeparators();
            command = ' ';

            if (position >= text.Length || Commands.IndexOf(text[position]) < 0)
                return false;

            command = text[position++];
            return true;
        }

        public double ReadNumber()
        {
            SkipSeparators();
            var start = position;

            if (position < text.Length && (text[position] == '+' || text[position] == '-'))
                position++;

            var digits = SkipDigits();
            if (position < text.Length && text[position] == '.')
            {
                position++;
                digits += SkipDigits();
            }

            if (digits == 0)
                throw new FormatException($"Number expected at {start} in path data.");

            if (position < text.Length && (text[position] == 'e' || text[position] == 'E'))
            {
                var exponentStart = position;
                position++;
                if (position < text.Length && (text[position] == '+' || text[position] == '-'))
                    position++;
                if (SkipDigits() == 0)
                    position = exponentStart; // not an exponent
            }

            return double.Parse(text.Substring(start, position - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        /// <summary>An arc flag is a single 0 or 1 and may be written without a separator ("a1 1 0 015 5").</summary>
        public bool ReadFlag()
        {
            SkipSeparators();

            if (position < text.Length && (text[position] == '0' || text[position] == '1'))
                return text[position++] == '1';

            throw new FormatException($"Arc flag expected at {position} in path data.");
        }

        private int SkipDigits()
        {
            var start = position;
            while (position < text.Length && char.IsDigit(text[position]))
                position++;
            return position - start;
        }

        private void SkipSeparators()
        {
            while (position < text.Length && (char.IsWhiteSpace(text[position]) || text[position] == ','))
                position++;
        }
    }

    private static List<Point> ParsePointsString(string pointsString)
    {
        var points = new List<Point>();
        var pairs = ParseCoordinatePairs(pointsString);
        points.AddRange(pairs);
        return points;
    }

    private static List<Point> ParseCoordinatePairs(string coordinateString)
    {
        var points = new List<Point>();

        // Remove whitespace and split by spaces or commas
        var cleaned = Regex.Replace(coordinateString, @"\s+", " ").Trim();
        var parts = Regex.Split(cleaned, @"[\s,]+");

        for (int i = 0; i < parts.Length - 1; i += 2)
        {
            if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
                double.TryParse(parts[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
            {
                points.Add(new Point(x, y));
            }
        }

        return points;
    }

    private static XElement? FindFirstGeometryElement(XElement root)
    {
        foreach (var element in root.Descendants())
        {
            var localName = element.Name.LocalName;
            if (localName == "circle" || localName == "polyline" || localName == "polygon" || localName == "path")
            {
                return element;
            }
        }
        return null;
    }

    private static void ExtractAttributes(XElement element, Dictionary<string, object> attributes)
    {
        foreach (var attr in element.Attributes())
        {
            var name = attr.Name.LocalName;
            var value = attr.Value;

            // Skip SVG-specific attributes that don't map to Feature attributes
            if (name == "points" || name == "d" || name == "cx" || name == "cy" || name == "r" ||
                name == "viewBox" || name == "width" || name == "height" || name == "xmlns")
            {
                continue;
            }

            // Map SVG attributes to Feature attributes
            if (name == "id" || name == "class")
            {
                attributes[name] = value;
            }
            else if (name.StartsWith("data-", StringComparison.OrdinalIgnoreCase))
            {
                // Remove "data-" prefix for Feature attributes
                var key = name.Substring(5);
                attributes[key] = value;
            }
            else
            {
                // Store other attributes with original name
                attributes[name] = value;
            }
        }
    }
}

