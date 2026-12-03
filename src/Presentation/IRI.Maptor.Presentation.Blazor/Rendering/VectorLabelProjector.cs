using System.Globalization;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Blazor.Toc;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// Places the labels of all the layers of the map together, with the placement engine the desktop
/// map uses: beside a point, inside a polygon, turned along a line, and never on one another,
/// across layers. It decides where; the canvas script only writes.
/// </summary>
/// <remarks>
/// The size of a text is estimated here (see <see cref="EstimateWidth"/>): the real measure lives
/// in the browser, and asking it would cost a round trip on every repaint.
/// </remarks>
public static class VectorLabelProjector
{
    /// <summary>No more labels than this per layer and repaint: past it a map is unreadable anyway,
    /// and every label is a text-drawing call.</summary>
    private const int MaximumLabelsPerLayer = 400;

    // the height of a line of text against the text size
    private const double LineHeightFactor = 1.3;

    // the gap between a line and the label above it, and between a point symbol and the label beside it
    private const double Gap = 2;

    // used when a label style names no placement; never changed, so sharing it is safe
    private static readonly LabelPlacementOptions _automatic = new LabelPlacementOptions();

    /// <summary>
    /// The label commands of the layers, given top layer first: it is labelled first and so takes
    /// the room it needs.
    /// </summary>
    public static List<VectorDrawCommand> Project(IEnumerable<MapVectorLayer> layersTopFirst, MapViewport viewport, BoundingBox visibleExtent)
    {
        var commands = new List<VectorDrawCommand>();

        // one for all the layers: this is what makes them keep clear of each other
        LabelPlacer? placer = null;

        foreach (var layer in layersTopFirst)
        {
            if (layer.Labels is not { } style
                || !layer.IsLabelVisible
                || string.IsNullOrWhiteSpace(style.Column)
                || !style.IsWithinZoomRange(viewport.ZoomLevel))
            {
                continue;
            }

            placer ??= new LabelPlacer(viewport.ScreenWidth, viewport.ScreenHeight);

            var labels = Collect(layer, style, viewport, visibleExtent, placer);

            if (labels is null)
                continue;

            commands.Add(new VectorDrawCommand
            {
                Key = $"{layer.Id}/labels",
                Kind = "labels",
                Alpha = Math.Clamp(layer.Opacity, 0, 1),
                Paths = [],
                Labels = labels,
            });
        }

        return commands;
    }

    private static VectorLabelBatch? Collect(MapVectorLayer layer, MapLabelStyle style, MapViewport viewport, BoundingBox visibleExtent, LabelPlacer placer)
    {
        var features = layer.FeatureList;
        var extents = layer.FeatureExtents;
        var anchors = layer.LabelAnchors;

        var placement = style.Placement ?? _automatic;

        var template = LabelTemplate.IsTemplate(style.Column) ? LabelTemplate.Parse(style.Column) : null;

        var size = Math.Clamp(style.SizePixels, 6, 48);

        var lineHeight = size * LineHeightFactor;

        var view = new BoundingBox(0, 0, viewport.ScreenWidth, viewport.ScreenHeight);

        var pointDistance = layer.LargestPointRadius + Gap;

        var lineGap = Math.Max(1, layer.StrokeThickness) / 2 + Gap;

        // labels allowed to overlap are all written, so their order changes nothing
        var order = placement.AllowOverlap ? null : layer.GetLabelOrder(placement.PriorityAttribute);

        var repeats = placement.LineRepeatDistance > 0 ? new RepeatedLabelFilter(placement.LineRepeatDistance) : null;

        var items = new List<VectorLabel>();

        Point ToScreen(Point point)
        {
            var (screenX, screenY) = viewport.WebMercatorToScreen(point);

            return new Point(screenX, screenY);
        }

        for (var n = 0; n < features.Count && items.Count < MaximumLabelsPerLayer; n++)
        {
            var i = order?[n] ?? n;

            var anchor = anchors[i];

            if (anchor is null || !VectorProjector.Intersects(extents[i], visibleExtent))
                continue;

            var feature = features[i];

            string text;

            if (template is not null)
                text = template.Format(feature.Attributes, ToPersianDigitsWhenNumber);
            else
                text = feature.Attributes is not null && feature.Attributes.TryGetValue(style.Column, out var value) ? VectorProjector.LabelText(value) : string.Empty;

            if (text.Length == 0)
                continue;

            var geometry = feature.TheGeometry!;

            var isArea = geometry.Type == GeometryType.Polygon || geometry.Type == GeometryType.MultiPolygon;

            var isLine = geometry.Type == GeometryType.LineString || geometry.Type == GeometryType.MultiLineString;

            var isPoint = geometry.Type == GeometryType.Point || geometry.Type == GeometryType.MultiPoint;

            var followsLine = placement.AutoPosition && isLine && placement.FollowLine;

            if (followsLine)
            {
                // a label turned along a line stays on one line
                if (text.Contains('\n'))
                    text = text.Replace('\n', ' ');
            }
            else if (placement.WrapWidth > 0)
            {
                text = LabelTextWrapper.Wrap(text, placement.WrapWidth, line => EstimateWidth(line, size));
            }

            var (width, height) = Measure(text, size, lineHeight);

            double x, y;

            try
            {
                if (placement.AutoPosition && isArea)
                {
                    if (!PolygonLabelPoint.TryFind(geometry.Transform(ToScreen), view, width, height, out x, out y))
                        continue;

                    if (!placer.TryPlace(x, y, width, height, placement, null, out var box))
                        continue;

                    items.Add(Create(box, text, 0));
                }
                else if (followsLine)
                {
                    var path = LineLabelPath.Create(geometry.Transform(ToScreen), view);

                    // a label longer than the visible line is left out: it would hang off its ends
                    if (path is null || !path.TryGetPosition(width, height / 2 + lineGap, out x, out y, out var angle))
                        continue;

                    if (repeats?.IsRepeated(text, x, y) == true || !placer.TryPlaceRotated(x, y, width, height, angle, placement))
                        continue;

                    repeats?.Add(text, x, y);

                    items.Add(new VectorLabel(Math.Round(x, 1), Math.Round(y, 1), text, Math.Round(angle, 1)));
                }
                else
                {
                    (x, y) = viewport.WebMercatorToScreen(anchor);

                    if (isLine && repeats?.IsRepeated(text, x, y) == true)
                        continue;

                    if (!placer.TryPlace(x, y, width, height, placement, isPoint ? pointDistance : null, out var box))
                        continue;

                    if (isLine)
                        repeats?.Add(text, x, y);

                    items.Add(Create(box, text, 0));
                }
            }
            catch (Exception)
            {
                // A damaged geometry loses its label, not the layer's.
            }
        }

        return items.Count == 0
            ? null
            : new VectorLabelBatch(size, HexColor.ToCss(style.Color, "#202020"), items, style.FontFamily);
    }

    // the script writes a label centred on its point
    private static VectorLabel Create(BoundingBox box, string text, double angle)
        => new VectorLabel(Math.Round((box.XMin + box.XMax) / 2, 1), Math.Round((box.YMin + box.YMax) / 2, 1), text, angle);

    private static string ToPersianDigitsWhenNumber(string text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? FeatureTable.FeatureValueFormatter.ToPersianDigits(text) : text;

    private static (double Width, double Height) Measure(string text, double size, double lineHeight)
    {
        if (!text.Contains('\n'))
            return (EstimateWidth(text, size), lineHeight);

        var lines = text.Split('\n');

        var widest = 0.0;

        foreach (var line in lines)
            widest = Math.Max(widest, EstimateWidth(line, size));

        return (widest, lineHeight * lines.Length);
    }

    /// <summary>
    /// About how wide the browser writes <paramref name="text"/> at this size, from the kind of
    /// each character: joined scripts are narrow, capitals and digits wider, CJK a full square.
    /// A little generous, so neighbours keep a gap.
    /// </summary>
    public static double EstimateWidth(string text, double size)
    {
        var sum = 0.0;

        foreach (var character in text)
        {
            if (character == ' ')
                sum += 0.30;
            else if (character == '‌' || character == '‍' || char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                sum += 0;
            else if ((character >= '؀' && character <= 'ۿ') || (character >= 'ﭐ' && character <= '﷿') || (character >= 'ﹰ' && character <= '﻿'))
                sum += char.IsDigit(character) ? 0.56 : 0.48;
            else if (character >= '⺀' && character <= '鿿' || (character >= '＀' && character <= '￯'))
                sum += 1.0;
            else if (char.IsDigit(character))
                sum += 0.56;
            else if (char.IsUpper(character))
                sum += 0.66;
            else if (char.IsPunctuation(character) || char.IsSymbol(character))
                sum += 0.36;
            else
                sum += 0.52;
        }

        return sum * size + 2;
    }
}
