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

                    if (!LeaveLabelsOut && labelSymbolizer.Param?.IsInScaleRangeAndSelected(1.0 / mapScale) == true)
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

            var lineHeight = labels.FontFamily.LineSpacing * fontSize;

            // the width of each letter alone, for the estimate that comes before the text is laid out
            var advances = new Dictionary<char, double>();

            typeface.TryGetGlyphTypeface(out var glyphTypeface);

            Func<char, double> measureAdvance = character =>
                glyphTypeface is not null && glyphTypeface.CharacterToGlyphMap.TryGetValue(character, out var glyph)
                    ? glyphTypeface.AdvanceWidths[glyph] * fontSize
                    : 0;

            // the text measured last is the one drawn next: laid out once
            string? laidOutText = null;

            FormattedText? laidOut = null;

            // for a text in two sizes: its pieces, each with where it stands in the label's box
            List<(FormattedText Text, double X, double Y)>? laidOutPieces = null;

            (double Width, double Height) laidOutSize = default;

            var smallSize = Math.Max(1, fontSize * labels.SmallTextScale);

            LayOutLabels(
                features,
                symbolizer,
                placer,
                lineHeight,
                text => EstimateMinLabelWidth(text, lineHeight, advances, measureAdvance),
                text =>
                {
                    LayOut(text);

                    return laidOutSize;
                },
                (text, box, angle) =>
                {
                    var formattedText = LayOut(text);

                    // DrawText takes the top-LEFT corner for left-to-right text and the top-RIGHT for
                    // right-to-left
                    var textOrigin = formattedText.FlowDirection == FlowDirection.LeftToRight
                        ? new WpfPoint(box.XMin, box.YMin)
                        : new WpfPoint(box.XMax, box.YMin);

                    // a label along a line: drawn level, turned around its centre
                    if (angle != 0)
                        drawingContext.PushTransform(new RotateTransform(angle, box.XMin + box.Width / 2, box.YMin + box.Height / 2));

                    if (labels.Background is not null)
                        drawingContext.DrawRectangle(labels.Background, null, new Rect(box.XMin, box.YMin, box.Width, box.Height));

                    if (laidOutPieces is null)
                    {
                        if (haloPen is not null)
                            drawingContext.DrawGeometry(null, haloPen, formattedText.BuildGeometry(textOrigin));

                        drawingContext.DrawText(formattedText, textOrigin);
                    }
                    else
                    {
                        // every halo first, so that none lies over a neighbouring piece
                        if (haloPen is not null)
                        {
                            foreach (var piece in laidOutPieces)
                                drawingContext.DrawGeometry(null, haloPen, piece.Text.BuildGeometry(new WpfPoint(box.XMin + piece.X, box.YMin + piece.Y)));
                        }

                        foreach (var piece in laidOutPieces)
                            drawingContext.DrawText(piece.Text, new WpfPoint(box.XMin + piece.X, box.YMin + piece.Y));
                    }

                    if (angle != 0)
                        drawingContext.Pop();
                });

            FormattedText LayOut(string text)
            {
                if (laidOut is not null && laidOutText == text)
                    return laidOut;

                var flowDirection = labels.IsRtl || text.HasRtlCharacters() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

                laidOutText = text;

                laidOutPieces = null;

                // a label in two sizes: the size changes at each marker, and the markers are not written
                var runs = SizedTextRun.Split(text, labels.SmallTextMarker);

                if (runs.Count > 1 || runs[0].IsSmall)
                {
                    // each piece its own text: the small ones stand on the baseline of the large,
                    // or are raised until their tops are level with its tops
                    laidOutPieces = new List<(FormattedText, double, double)>();

                    var full = new FormattedText("0", culture, FlowDirection.LeftToRight, typeface, fontSize, foreground, pixelsPerDip: 96);

                    var small = new FormattedText("0", culture, FlowDirection.LeftToRight, typeface, smallSize, foreground, pixelsPerDip: 96);

                    var drop = labels.IsSmallTextRaised
                        ? (full.Baseline - typeface.CapsHeight * fontSize) - (small.Baseline - typeface.CapsHeight * smallSize)
                        : full.Baseline - small.Baseline;

                    var x = 0.0;

                    foreach (var run in runs)
                    {
                        var piece = new FormattedText(run.Text, culture, FlowDirection.LeftToRight, typeface, run.IsSmall ? smallSize : fontSize, foreground, pixelsPerDip: 96);

                        laidOutPieces.Add((piece, x, run.IsSmall ? drop : 0));

                        x += piece.WidthIncludingTrailingWhitespace;
                    }

                    laidOut = full;

                    laidOutSize = (x, full.Height);

                    return laidOut;
                }

                laidOut = new FormattedText(runs[0].Text, culture, flowDirection, typeface, fontSize, foreground, pixelsPerDip: 96);

                // the lines of a wrapped label are centred in its box; the box keeps the width of the longest line
                if (text.IndexOf('\n') >= 0)
                {
                    laidOut.MaxTextWidth = Math.Ceiling(laidOut.WidthIncludingTrailingWhitespace) + 1;

                    laidOut.TextAlignment = TextAlignment.Center;
                }

                laidOutSize = (laidOut.WidthIncludingTrailingWhitespace, laidOut.Height);

                return laidOut;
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
