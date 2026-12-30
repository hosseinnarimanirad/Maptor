using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>
/// Writes layers of the map into one DXF file, one CAD layer each: the whole layer's shapes in the colours of its
/// style and, when the map shows them now, its labels, as large as they are on the map at this scale. No attributes.
/// </summary>
public static class MapDxfExporter
{
    // labels are placed for the whole layer, not for a view
    private static readonly BoundingBox _everywhere = new(-1e12, -1e12, 1e12, 1e12);

    /// <summary>Call on the UI thread: the styles hold brushes.</summary>
    /// <param name="mapScale">The map's Web Mercator scale as a fraction (0.0002 for 1:5,000).</param>
    /// <param name="pixelSize">The size of a screen pixel on the map, in Web Mercator metres.</param>
    public static async Task WriteAsync(IReadOnlyList<VectorLayer> layers, SrsBase targetSrs, double mapScale, double pixelSize, string fileName)
    {
        var result = new List<DxfLayer>();

        foreach (var layer in layers)
        {
            // read here: the rest of the work leaves the UI thread
            var styles = layer.Symbolizers.OfType<SimpleSymbolizer>()
                .Select(s => (Symbolizer: s, Color: s.Param?.ToDxfColorInfo())).ToList();

            var labels = layer.CanRenderLayer(mapScale)
                ? layer.Symbolizers.OfType<LabelSymbolizer>().Where(l => RenderStrategy.HasLabels([l], mapScale))
                    .Select(l => (Symbolizer: l, Color: l.Param!.Foreground.ToRgbColor())).ToList()
                : [];

            var features = await layer.ReadAllAsync(DrawColumns.Of(layer.Symbolizers, layer.GetFields()));

            var opacity = layer.Opacity;

            result.Add(await Task.Run(() =>
            {
                var dxfLayer = new DxfLayer(layer.LayerName, GetLineColor(styles.FirstOrDefault().Color, isPoint: false));

                AddShapes(dxfLayer, features, styles, targetSrs, mapScale, opacity);

                foreach (var (symbolizer, color) in labels)
                    AddLabels(dxfLayer, features, symbolizer, color, targetSrs, pixelSize);

                return dxfLayer;
            }));
        }

        await Task.Run(() => DxfWriter.WriteToFileAsync(result, fileName));
    }

    private static void AddShapes(DxfLayer dxfLayer, IReadOnlyList<Feature<Point>> features, List<(SimpleSymbolizer Symbolizer, DxfColorInfo? Color)> styles, SrsBase targetSrs, double mapScale, double opacity)
    {
        foreach (var feature in features)
        {
            var geometry = feature.TheGeometry;

            if (geometry.IsNullOrEmpty())
                continue;

            var matching = styles.Where(s => s.Symbolizer.IsFilterPassed(feature)).ToList();

            // the style draws no such feature at any scale
            if (styles.Count > 0 && matching.Count == 0)
                continue;

            // the last one is drawn on top; a style of another scale only when none is drawn at this one
            var drawn = matching.Where(s => s.Symbolizer.IsInScaleRange(mapScale)).DefaultIfEmpty(matching.LastOrDefault()).ToList();

            var fill = drawn.LastOrDefault(s => IsVisible(s.Color?.FillColor)).Color?.FillColor;

            var top = drawn.Last().Color;

            var isArea = geometry.Type is GeometryType.Polygon or GeometryType.MultiPolygon;

            var isPoint = geometry.Type is GeometryType.Point or GeometryType.MultiPoint;

            // no thickness: the style's is in pixels, a drawing's in metres
            var color = new DxfColorInfo(GetLineColor(top, isPoint), isArea ? fill : null, 0, opacity * (top?.Opacity ?? 1));

            dxfLayer.Shapes.Add(new DxfShape(geometry.Transform(p => ToTarget(p, targetSrs), targetSrs.Srid), color));
        }
    }

    // a point symbol is known by its fill, anything else by its line
    private static RgbColor? GetLineColor(DxfColorInfo? color, bool isPoint)
    {
        var (first, second) = isPoint ? (color?.FillColor, color?.StrokeColor) : (color?.StrokeColor, color?.FillColor);

        return IsVisible(first) ? first : IsVisible(second) ? second : null;
    }

    private static bool IsVisible(RgbColor? color) => color is { A: > 0 };

    private static void AddLabels(DxfLayer dxfLayer, IReadOnlyList<Feature<Point>> features, LabelSymbolizer symbolizer, RgbColor? color, SrsBase targetSrs, double pixelSize)
    {
        // the map writes a font size in points, which makes a capital letter as high as the size in pixels
        double height = Math.Max(1, symbolizer.Param!.FontSize);

        var repeats = new RepeatedLabelFilter(symbolizer.Param.LabelPlacement?.LineRepeatDistance ?? LabelPlacementOptions.DefaultLineRepeatDistance);

        foreach (var feature in features)
        {
            if (feature.TheGeometry.IsNullOrEmpty() || !symbolizer.IsFilterPassed(feature))
                continue;

            var text = symbolizer.GetText(feature);

            if (string.IsNullOrWhiteSpace(text))
                continue;

            // the label classes work in screen pixels, Y downwards
            var onScreen = feature.TheGeometry.Transform(p => new Point(p.X / pixelSize, -p.Y / pixelSize));

            if (!TryGetPosition(onScreen, symbolizer.Param, height, out var x, out var y, out var angle))
                continue;

            if (onScreen.Type is GeometryType.LineString or GeometryType.MultiLineString)
            {
                if (repeats.IsRepeated(text, x, y))
                    continue;

                repeats.Add(text, x, y);
            }

            // the size and the direction are taken over by projecting the letter's base, top and right side
            var radians = angle * Math.PI / 180;
            var (dx, dy) = (height * Math.Cos(radians), height * Math.Sin(radians));

            var center = FromScreen(x, y);
            var right = FromScreen(x + dx, y + dy);
            var top = FromScreen(x + dy, y - dx);

            var size = Math.Sqrt(Math.Pow(top.X - center.X, 2) + Math.Pow(top.Y - center.Y, 2));

            if (size > 0 && !double.IsInfinity(size))
                dxfLayer.Texts.Add(new DxfText(center, text, size, Math.Atan2(right.Y - center.Y, right.X - center.X) * 180 / Math.PI, color));
        }

        Point FromScreen(double x, double y) => ToTarget(new Point(x * pixelSize, -y * pixelSize), targetSrs);
    }

    /// <summary>Where the map would centre the label if nothing were in its way, and its angle (degrees, clockwise).</summary>
    private static bool TryGetPosition(Geometry<Point> geometry, VisualParameters labels, double height, out double x, out double y, out double angle)
    {
        x = y = angle = 0;

        if (geometry.Type is GeometryType.Polygon or GeometryType.MultiPolygon)
            return PolygonLabelPoint.TryFind(geometry, _everywhere, height, height, out x, out y);

        if (geometry.Type is GeometryType.LineString or GeometryType.MultiLineString)
        {
            var follows = labels.LabelPlacement?.FollowLine != false;

            if (LineLabelPath.Create(geometry, _everywhere)?.TryGetPosition(0, follows ? height : 0, out x, out y, out angle) != true)
                return false;

            if (!follows)
                angle = 0;

            return true;
        }

        if (labels.PositionFunc?.Invoke(geometry) is not { } point)
            return false;

        // above the symbol
        (x, y, angle) = (point.X, point.Y - height, labels.LabelAngle);

        return true;
    }

    // the features of the map's layers are in Web Mercator
    private static Point ToTarget(Point point, SrsBase targetSrs)
        => targetSrs.Srid == SrsBases.WebMercator.Srid ? point : point.Project(SrsBases.WebMercator, targetSrs);
}
