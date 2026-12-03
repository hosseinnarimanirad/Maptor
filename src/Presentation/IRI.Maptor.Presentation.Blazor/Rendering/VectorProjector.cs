using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Blazor.Toc;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// Turns vector layers into screen-space draw commands for the canvas.
///
/// Everything expensive is decided here rather than in JS: which layers draw at all, which
/// features are even near the viewport, and how many vertices survive. The canvas module stays a
/// dumb painter, which is what keeps the per-frame interop to one call.
/// </summary>
public static class VectorProjector
{
    /// <summary>
    /// Vertices closer together than this on screen add nothing a viewer can see, so consecutive
    /// near-duplicates are dropped. At country-wide zooms a transmission line digitised at metre
    /// precision collapses from thousands of vertices to a handful, which is the difference
    /// between a responsive pan and a stuttering one.
    /// </summary>
    private const double MinimumVertexSpacingPixels = 0.75;

    private const double HighlightHaloWidthPixels = 10;
    private const double HighlightCoreWidthPixels = 2.5;
    private const double HighlightPointRadiusPixels = 6;

    public static List<VectorDrawCommand> Project(IEnumerable<MapVectorLayer> layers, MapViewport viewport, double marginPixels = 0)
    {
        var commands = new List<VectorDrawCommand>();

        var visibleExtent = viewport.GetVisibleWebMercatorExtent(marginPixels);

        // Rules are limited by scale denominator (the x of 1:x), which follows from the zoom level.
        var scaleDenominator = 1.0 / WebMercatorUtility.GetGoogleMapScale(viewport.ZoomLevel);

        foreach (var layer in layers.Where(l => l.IsDrawnAt(viewport.ZoomLevel)).OrderBy(l => l.DrawOrder))
        {
            var features = layer.FeatureList;

            if (features.Count == 0)
                continue;

            var kind = layer.Features!.GeometryType.GetCategory() switch
            {
                GeometryCategory.Point => "point",
                GeometryCategory.Polyline => "polyline",
                GeometryCategory.Polygon => "polygon",
                _ => "polyline",
            };

            var alpha = Math.Clamp(layer.Opacity, 0, 1);

            if (layer.Rules is { Count: > 0 } rules)
            {
                var ruleFeatures = layer.RuleFeatures;

                for (var r = 0; r < rules.Count; r++)
                {
                    var rule = rules[r];

                    if (!rule.IsInScaleRange(scaleDenominator))
                        continue;

                    var paths = CollectPaths(layer, ruleFeatures[r], viewport, visibleExtent);

                    if (paths.Count == 0)
                        continue;

                    commands.Add(new VectorDrawCommand
                    {
                        Key = $"{layer.Id}/{r}",
                        Kind = kind,
                        Fill = rule.Fill,
                        Stroke = rule.Stroke,
                        LineWidth = rule.LineWidth,
                        Dash = rule.Dash,
                        PointRadius = rule.PointRadius,
                        PointShape = rule.PointShape,
                        Alpha = alpha,
                        Paths = paths,
                    });
                }
            }
            else
            {
                var paths = CollectPaths(layer, null, viewport, visibleExtent);

                if (paths.Count > 0)
                {
                    commands.Add(new VectorDrawCommand
                    {
                        Key = layer.Id,
                        Kind = kind,
                        Fill = HexColor.ToCss(layer.FillColor, "transparent"),
                        Stroke = HexColor.ToCss(layer.StrokeColor, "transparent"),
                        LineWidth = Math.Clamp(layer.StrokeThickness <= 0 ? 1 : layer.StrokeThickness, 0.5, 12),
                        Alpha = alpha,
                        Paths = paths,
                    });
                }
            }

            var labels = CollectLabels(layer, viewport, visibleExtent);

            if (labels is not null)
            {
                commands.Add(new VectorDrawCommand
                {
                    Key = $"{layer.Id}/labels",
                    Kind = "labels",
                    Alpha = alpha,
                    Paths = [],
                    Labels = labels,
                });
            }
        }

        return commands;
    }

    /// <summary>
    /// Screen paths of the features at <paramref name="indexes"/> (every feature when null) that
    /// are in or near the view.
    /// </summary>
    private static List<double[]> CollectPaths(MapVectorLayer layer, int[]? indexes, MapViewport viewport, BoundingBox visibleExtent)
    {
        var features = layer.FeatureList;

        // Cached, computed once per fetch — see MapVectorLayer.FeatureExtents. Recomputing a
        // bounding box here meant walking (and allocating a flat list of) every vertex in the
        // layer on every frame, just to decide which features to skip.
        var extents = layer.FeatureExtents;

        var paths = new List<double[]>();

        var count = indexes?.Length ?? features.Count;

        for (var n = 0; n < count; n++)
        {
            var i = indexes is null ? n : indexes[n];

            // Cull before projecting: a national layer is mostly off-screen at city zooms,
            // and projecting what will never be painted is the single easiest waste to avoid.
            if (!Intersects(extents[i], visibleExtent))
                continue;

            var geometry = features[i].TheGeometry;

            if (geometry is null)
                continue;

            AppendPaths(geometry, viewport, paths);
        }

        return paths;
    }

    /// <summary>No more labels than this per layer and repaint: past it a map is unreadable anyway,
    /// and every label is a text-drawing call.</summary>
    private const int MaximumLabelsPerLayer = 400;

    /// <summary>
    /// The layer's labels that are in view and do not sit on top of one another, or null when the
    /// layer writes none at this zoom level.
    /// </summary>
    private static VectorLabelBatch? CollectLabels(MapVectorLayer layer, MapViewport viewport, BoundingBox visibleExtent)
    {
        if (layer.Labels is not { } style
            || !layer.IsLabelVisible
            || string.IsNullOrWhiteSpace(style.Column)
            || !style.IsWithinZoomRange(viewport.ZoomLevel))
        {
            return null;
        }

        var features = layer.FeatureList;
        var extents = layer.FeatureExtents;
        var anchors = layer.LabelAnchors;

        var size = Math.Clamp(style.SizePixels, 6, 48);

        // Labels are kept apart with a coarse grid: a label claims the cells its text covers, and a
        // label that needs a claimed cell is left out. First come, first written.
        var cellSize = size * 1.4;
        var claimed = new HashSet<(int, int)>();

        var items = new List<VectorLabel>();

        for (var i = 0; i < features.Count && items.Count < MaximumLabelsPerLayer; i++)
        {
            var anchor = anchors[i];

            if (anchor is null || !Intersects(extents[i], visibleExtent))
                continue;

            var attributes = features[i].Attributes;

            if (attributes is null || !attributes.TryGetValue(style.Column, out var value))
                continue;

            var text = LabelText(value);

            if (text.Length == 0)
                continue;

            var (x, y) = viewport.WebMercatorToScreen(anchor);

            // Text width is estimated (the real measure lives in the browser); a little generous,
            // so neighbours keep a gap.
            var halfWidth = text.Length * size * 0.3 + 2;

            var firstColumn = (int)Math.Floor((x - halfWidth) / cellSize);
            var lastColumn = (int)Math.Floor((x + halfWidth) / cellSize);
            var row = (int)Math.Floor(y / cellSize);

            var isFree = true;

            for (var column = firstColumn; column <= lastColumn && isFree; column++)
                isFree = !claimed.Contains((column, row));

            if (!isFree)
                continue;

            for (var column = firstColumn; column <= lastColumn; column++)
                claimed.Add((column, row));

            items.Add(new VectorLabel(Math.Round(x, 1), Math.Round(y, 1), text));
        }

        return items.Count == 0
            ? null
            : new VectorLabelBatch(size, HexColor.ToCss(style.Color, "#202020"), items);
    }

    /// <summary>A label's text: numbers in Persian digits, anything else as it is.</summary>
    private static string LabelText(object? value)
    {
        if (value is null)
            return string.Empty;

        var text = (value is IFormattable formattable
            ? formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString() ?? string.Empty).Trim();

        return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)
            ? FeatureTable.FeatureValueFormatter.ToPersianDigits(text)
            : text;
    }

    /// <summary>
    /// Turns a selection into draw commands, to be appended AFTER the layer commands so it paints
    /// on top of everything.
    ///
    /// <para>Each geometry category gets two passes — a wide translucent halo, then a solid core
    /// stroke over it. That is what makes a selected feature findable regardless of what it sits
    /// on: a single stroke in any one colour disappears against a layer that happens to use a
    /// similar one, and against the basemap at low zoom.</para>
    /// </summary>
    public static List<VectorDrawCommand> ProjectHighlight(MapHighlight highlight, MapViewport viewport)
    {
        var pointPaths = new List<double[]>();
        var linePaths = new List<double[]>();
        var polygonPaths = new List<double[]>();

        foreach (var geometry in highlight.Geometries)
        {
            if (geometry is null || geometry.IsNullOrEmpty())
                continue;

            // Not culled against the viewport: a highlight is normally the thing the user just
            // asked to look at, and the set is a handful of features rather than a whole layer.
            var target = geometry.Type.GetCategory() switch
            {
                GeometryCategory.Point => pointPaths,
                GeometryCategory.Polygon => polygonPaths,
                _ => linePaths,
            };

            AppendPaths(geometry, viewport, target);
        }

        var color = HexColor.ToCss(highlight.Color, HexColor.ToCss(MapHighlight.DefaultColor));

        var commands = new List<VectorDrawCommand>(6);

        AddHighlightCommands(commands, "polygon", polygonPaths, color);
        AddHighlightCommands(commands, "polyline", linePaths, color);
        AddHighlightCommands(commands, "point", pointPaths, color);

        return commands;
    }

    private static void AddHighlightCommands(List<VectorDrawCommand> commands, string kind, List<double[]> paths, string color)
    {
        if (paths.Count == 0)
            return;

        commands.Add(new VectorDrawCommand
        {
            Key = $"__highlight_halo_{kind}",
            Kind = kind,
            Stroke = color,
            Fill = "transparent",
            LineWidth = HighlightHaloWidthPixels,
            PointRadius = HighlightPointRadiusPixels + 4,
            Alpha = 0.35,
            Paths = paths,
        });

        commands.Add(new VectorDrawCommand
        {
            Key = $"__highlight_core_{kind}",
            Kind = kind,
            Stroke = color,
            // Polygons keep a wash of fill so a large selected boundary reads as filled rather than
            // as an outline the user has to trace; the halo underneath supplies the emphasis.
            Fill = kind == "polygon" ? color : "transparent",
            LineWidth = HighlightCoreWidthPixels,
            PointRadius = HighlightPointRadiusPixels,
            Alpha = kind == "polygon" ? 0.45 : 1,
            Paths = paths,
        });
    }

    /// <summary>
    /// Walks the geometry tree, emitting one flat path per leaf. Polygon rings (including holes)
    /// each become their own path; the canvas relies on the non-zero fill rule to knock holes out,
    /// exactly as the WKB ring ordering intends.
    /// </summary>
    private static void AppendPaths(Geometry<Point> geometry, MapViewport viewport, List<double[]> paths)
    {
        if (geometry.Geometries is { Count: > 0 })
        {
            foreach (var part in geometry.Geometries)
                AppendPaths(part, viewport, paths);

            return;
        }

        var points = geometry.Points;

        if (points is null || points.Count == 0)
            return;

        // Exact-capacity array rather than a List<double>: the vertex count is known up front, so
        // there is no reason to pay for geometric growth plus a final ToArray copy on what is the
        // hottest allocation in the whole draw path.
        var buffer = new double[points.Count * 2];
        var count = 0;

        double lastX = double.NaN;
        double lastY = double.NaN;

        for (var i = 0; i < points.Count; i++)
        {
            var (x, y) = viewport.WebMercatorToScreen(points[i]);

            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y))
                continue;

            if (!double.IsNaN(lastX)
                && Math.Abs(x - lastX) < MinimumVertexSpacingPixels
                && Math.Abs(y - lastY) < MinimumVertexSpacingPixels)
            {
                continue;
            }

            buffer[count++] = x;
            buffer[count++] = y;

            lastX = x;
            lastY = y;
        }

        // A single surviving vertex still matters for a point layer, but a line or ring needs two.
        if (count < 2)
            return;

        paths.Add(count == buffer.Length ? buffer : buffer[..count]);
    }

    /// <summary>
    /// Bounding-box overlap test. Written here rather than taken from BoundingBox because a NaN
    /// extent (an empty feature set, or a geometry that failed to decode) must read as "no
    /// overlap" instead of throwing or, worse, silently passing.
    /// </summary>
    private static bool Intersects(BoundingBox a, BoundingBox b)
    {
        if (double.IsNaN(a.XMin) || double.IsNaN(b.XMin))
            return false;

        return a.XMin <= b.XMax && a.XMax >= b.XMin && a.YMin <= b.YMax && a.YMax >= b.YMin;
    }
}
