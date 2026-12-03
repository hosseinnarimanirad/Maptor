using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using IRI.Maptor.Core.Common.Enums;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

public class DrawingVisualRenderStrategy : RenderStrategy
{
    double pointSymbolWidth = 4, pointSymbolHeight = 4;

    double pointSymbolMinX, pointSymbolMinY;

    private readonly Pen _defaultPen = new Pen(Brushes.Black, 1);
    private readonly Brush _defaultBrush = Brushes.Gray;

    public DrawingVisualRenderStrategy(IEnumerable<ISymbolizer> symbolizer) : base(symbolizer)
    {
    }

    public override ImageBrush? Render(IEnumerable<Feature<Point>> features, double mapScale, double screenWidth, double screenHeight)
    {
        //if (features.IsNullOrEmpty())
        //    return null;

        var drawingVisuals = AsDrawingVisual(features, mapScale, screenWidth, screenHeight);

        if (drawingVisuals.IsNullOrEmpty())
            return null;

        var image = ImageUtility.Merge(drawingVisuals, (int)screenWidth, (int)screenHeight);

        return new ImageBrush(image);
    }

    /// <summary>The layer as visuals. With the picture's size given, a label wholly outside it is left out.</summary>
    public List<DrawingVisual> AsDrawingVisual(IEnumerable<Feature<Point>> features, double mapScale, double screenWidth = 0, double screenHeight = 0)
    {
        var result = new List<DrawingVisual>();

        if (features.IsNullOrEmpty())
            return result;

        // one for the whole picture: the labels of every label symbolizer keep clear of each other
        LabelPlacer? labelPlacer = null;

        foreach (var symbolizer in _symbolizers)
        {
            // check scale
            if (!symbolizer.IsInScaleRange(mapScale))
                continue;

            // filter features
            var filteredFeatures = features.Where(symbolizer.IsFilterPassed).ToList();

            //var visualParameters = symbolizer.Get();

            // check symbology type
            switch (symbolizer)
            {
                case SimplePointSymbolizer simplePointSymbolizer:
                    break;

                case SimpleSymbolizer simpleSymbolizer:

                    var pen = simpleSymbolizer.Param.GetWpfPen();

                    if (pen is not null)
                    {
                        pen.LineJoin = PenLineJoin.Round;
                        pen.EndLineCap = PenLineCap.Round;
                        pen.StartLineCap = PenLineCap.Round;
                    }

                    Brush brush = simpleSymbolizer.Param.Fill;

                    DrawingVisual drawingVisual = ParseGeometry(
                                                    filteredFeatures,
                                                    pen,
                                                    brush,
                                                    simpleSymbolizer.Param.PointSymbol);

                    drawingVisual.Opacity = simpleSymbolizer.Param.Opacity;

                    result.Add(drawingVisual);

                    break;

                case LabelSymbolizer labelSymbolizer:

                    if (labelSymbolizer.Param?.IsInScaleRangeAndSelected(1.0 / mapScale) == true)
                    {
                        labelPlacer ??= new LabelPlacer(screenWidth, screenHeight);

                        var renderedLabels = DrawLabels(filteredFeatures, labelSymbolizer, labelPlacer);

                        if (renderedLabels is not null)
                        {
                            result.Add(renderedLabels);
                        }
                    }

                    break;

                default:
                    throw new NotImplementedException();
            }
        }

        return result;
    }


    #region Private Methods

    private DrawingVisual ParseGeometry(IEnumerable<Feature<Point>> features, Pen? pen, Brush? brush, SimplePointSymbolizer? pointSymbol)
    {
        DrawingVisual result = new DrawingVisual();

        if (features.IsNullOrEmpty())
            return result;

        if (pen != null)
            pen.Freeze();

        if (brush != null)
            brush.Freeze();

        if (pointSymbol?.GeometrySymbol != null)
        {
            var rect = pointSymbol.GeometrySymbol.GetRenderBounds(new Pen(new SolidColorBrush(Colors.Black), 0));

            pointSymbolWidth = rect.Width;

            pointSymbolHeight = rect.Height;

            pointSymbolMinX = rect.BottomLeft.X;

            pointSymbolMinY = rect.BottomLeft.Y;
        }

        using (DrawingContext context = result.RenderOpen())
        {
            foreach (var item in features)
            {
                AddGeometry(context, item.TheGeometry, brush, pen, pointSymbol);
            }
        }

        return result;
    }

    private void AddGeometry(DrawingContext context, Geometry<Point> geometry, Brush? brush, Pen? pen, SimplePointSymbolizer? pointSymbol)
    {
        if (geometry.IsNotValidOrEmpty())
            return;

        switch (geometry.Type)
        {
            case GeometryType.Point:
                AddPoint(context, geometry, brush, pen, pointSymbol);
                break;

            case GeometryType.LineString:
                AddLineString(context, geometry, pen ?? _defaultPen);
                break;

            case GeometryType.Polygon:
                AddPolygon(context, geometry, brush, pen);
                break;

            case GeometryType.MultiPoint:
                AddMultiPoint(context, geometry, brush, pen, pointSymbol);
                break;

            case GeometryType.MultiLineString:
                AddMultiLineString(context, geometry, pen ?? _defaultPen);
                break;

            case GeometryType.MultiPolygon:
                AddMultiPolygon(context, geometry, brush, pen);
                break;

            case GeometryType.GeometryCollection:
                AddGeometryCollection(context, geometry, brush, pen, pointSymbol);
                break;

            case GeometryType.CircularString:
            case GeometryType.CompoundCurve:
            case GeometryType.CurvePolygon:
            default:
                break;
        }

        return;
    }

    private void AddLineString(DrawingContext context, Geometry<Point> lineString, Pen pen)
    {
        int numberOfPoints = lineString.NumberOfPoints;

        for (int i = 0; i < numberOfPoints - 1; i++)
        {
            var start = lineString.Points[i].AsWpfPoint();

            var end = lineString.Points[i + 1].AsWpfPoint();

            context.DrawLine(pen, start, end);
        }
    }

    private void AddMultiLineString(DrawingContext context, Geometry<Point> multiLineString, Pen pen)
    {
        int numberOfLineStrings = multiLineString.NumberOfGeometries;

        for (int i = 0; i < numberOfLineStrings; i++)
        {
            var lineString = multiLineString.Geometries[i];

            AddLineString(context, lineString, pen);
        }
    }

    //todo: performance can be enhanced, using DrawLine method for polygon drawing
    private void AddPolygon(DrawingContext context, Geometry<Point> polygon, Brush? brush, Pen? pen)
    {
        //There is no DrawPolygon method for DrawingContext so we should get the Geometry and use the DrawGeometry method
        var geometry = StreamGeometryRenderer.ParseSqlGeometry(new List<Feature<Point>>() { polygon.AsFeature() });

        context.DrawGeometry(brush, pen, geometry);
    }

    private void AddMultiPolygon(DrawingContext context, Geometry<Point> multiPolygon, Brush? brush, Pen? pen)
    {
        //There is no DrawPolygon method for DrawingContext so we should get the Geometry and use the DrawGeometry method
        var geometry = StreamGeometryRenderer.ParseSqlGeometry(new List<Feature<Point>>() { multiPolygon.AsFeature() });

        context.DrawGeometry(brush, pen, geometry);
    }

    private void AddGeometryCollection(DrawingContext context, Geometry<Point> multiLineString, Brush? brush, Pen? pen, SimplePointSymbolizer? pointSymbol)
    {
        int numberOfLineStrings = multiLineString.NumberOfGeometries;

        for (int i = 0; i < numberOfLineStrings; i++)
        {
            var lineString = multiLineString.Geometries[i];

            AddGeometry(context, lineString, brush, pen, pointSymbol);
        }
    }

    private void AddPoint(DrawingContext context, Geometry<Point> point, Brush? brush, Pen? pen, SimplePointSymbolizer? pointSymbol)
    {
        //pointSymbol?.EnsureIconLoaded();

        var symbolWidth = pointSymbol?.SymbolWidth ?? pointSymbolWidth;
        var symbolHeight = pointSymbol?.SymbolHeight ?? pointSymbolHeight;

        var location = point.AsWpfPoint();

        if (pointSymbol?.GeometrySymbol != null)
        {
            var geometry = StreamGeometryRenderer.Transform(
                                pointSymbol.GeometrySymbol,
                                new WpfPoint(location.X - pointSymbolMinX - symbolWidth / 2.0, location.Y - pointSymbolMinY + symbolHeight / 2.0));

            context.DrawGeometry(brush, pen, geometry);
        }
        else if (pointSymbol?.ImageSymbol != null)
        {
            context.DrawImage(pointSymbol.ImageSymbol, new Rect(location.X, location.Y, symbolWidth, symbolHeight));
        }
        else
        {
            context.DrawEllipse(brush, pen, location, symbolWidth, symbolHeight);
        }
    }

    private void AddMultiPoint(DrawingContext context, Geometry<Point> multiPoint, Brush? brush, Pen? pen, SimplePointSymbolizer? pointSymbol)
    {
        int numberOfPoints = multiPoint.NumberOfGeometries;

        for (int i = 0; i < numberOfPoints; i++)
        {
            var point = multiPoint.Geometries[i];

            AddPoint(context, point, brush, pen, pointSymbol);
        }
    }

    /// <summary>
    /// Writes the labels of one label symbolizer, each where <paramref name="placer"/> finds room
    /// for it (see GdiBitmapRenderStrategy.DrawLabels: the same steps with wpf text).
    /// </summary>
    private DrawingVisual? DrawLabels(List<Feature<Point>> features, LabelSymbolizer symbolizer, LabelPlacer placer)
    {
        var labels = symbolizer.Param;

        if (features.Count == 0 || labels?.FontFamily is null)
            return null;

        DrawingVisual drawingVisual = new DrawingVisual();

        using (DrawingContext drawingContext = drawingVisual.RenderOpen())
        {
            var typeface = new Typeface(labels.FontFamily, labels.FontStyle, labels.FontWeight ?? FontWeights.Normal, FontStretches.Normal);

            var culture = System.Globalization.CultureInfo.CurrentCulture;

            var foreground = labels.Foreground ?? Brushes.Black;

            var fontSize = Math.Max(1, labels.FontSize);

            var haloPen = CreateHaloPen(labels);

            var placement = GetPlacement(symbolizer);

            var pointDistance = GetPointLabelDistance();

            var lineHeight = labels.FontFamily.LineSpacing * fontSize;

            // the width of each letter alone, for the estimate that comes before the text is laid out
            var advances = new Dictionary<char, double>();

            typeface.TryGetGlyphTypeface(out var glyphTypeface);

            Func<char, double> measureAdvance = character =>
                glyphTypeface is not null && glyphTypeface.CharacterToGlyphMap.TryGetValue(character, out var glyph)
                    ? glyphTypeface.AdvanceWidths[glyph] * fontSize
                    : 0;

            for (int i = 0; i < features.Count; i++)
            {
                if (!TryGetLabelPoint(features[i], labels, out var labelPoint, out var isPoint))
                    continue;

                double? distance = isPoint ? pointDistance : null;

                var text = symbolizer.GetText(features[i]);

                if (text.Length == 0)
                    continue;

                // laying a text out is the expensive step: it is done only for a label that has
                // room even at the least width it can have
                if (!placer.CanPlace(labelPoint.X, labelPoint.Y, EstimateMinLabelWidth(text, lineHeight, advances, measureAdvance), lineHeight * 0.9, placement, distance))
                    continue;

                var flowDirection = labels.IsRtl || text.HasRtlCharacters() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

                FormattedText formattedText =
                    new FormattedText(text,
                                        culture,
                                        flowDirection,
                                        typeface,
                                        fontSize,
                                        foreground,
                                        pixelsPerDip: 96);

                if (!placer.TryPlace(labelPoint.X, labelPoint.Y, formattedText.WidthIncludingTrailingWhitespace, formattedText.Height, placement, distance, out var box))
                    continue;

                // DrawText takes the top-LEFT corner for left-to-right text and the top-RIGHT for
                // right-to-left
                var textOrigin = flowDirection == FlowDirection.LeftToRight
                    ? new WpfPoint(box.XMin, box.YMin)
                    : new WpfPoint(box.XMax, box.YMin);

                if (labels.Background is not null)
                    drawingContext.DrawRectangle(labels.Background, null, new Rect(box.XMin, box.YMin, box.Width, box.Height));

                if (haloPen is not null)
                    drawingContext.DrawGeometry(null, haloPen, formattedText.BuildGeometry(textOrigin));

                drawingContext.DrawText(formattedText, textOrigin);
            }
        }

        return drawingVisual;
    }

    private static Pen? CreateHaloPen(VisualParameters labels)
    {
        if (!(labels.HaloRadius > 0))
            return null;

        var brush = new SolidColorBrush(GetHaloColor(labels));

        brush.Freeze();

        // round joins: a mitred outline grows spikes at the sharp corners of letters
        var pen = new Pen(brush, labels.HaloRadius * 2) { LineJoin = PenLineJoin.Round };

        pen.Freeze();

        return pen;
    }

    #endregion
}
