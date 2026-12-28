using System;
using System.Threading;
using System.Linq;
using System.IO;
using System.Windows.Media;
using System.Collections.Generic;
using System.Windows.Media.Imaging;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Models;

using Drawing = System.Drawing;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using BoundingBox = IRI.Maptor.Core.Common.Primitives.BoundingBox;
using IRI.Maptor.Core.Common.Enums;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

public class GdiBitmapRenderStrategy : RenderStrategy
{
    // Serializes cloning of a symbolizer's shared point-symbol image. See CloneSymbolImage.
    static readonly object _symbolImageCloneLock = new object();

    public GdiBitmapRenderStrategy(IEnumerable<ISymbolizer> symbolizer) : base(symbolizer)
    {
    }

    /// <summary>
    /// Returns a private copy of a symbolizer's point-symbol image for the duration of one render.
    /// <para>
    /// <see cref="SimplePointSymbolizer.ImageSymbolGdiPlus"/> is a single GDI+ image shared by every
    /// feature of the layer. GDI+ objects are not thread safe and rendering runs on thread pool
    /// threads (<see cref="CanRenderOffUiThread"/>), so two concurrent renders of the same layer -
    /// which fast zooming produces constantly - calling DrawImage on it throw
    /// "Object is currently in use elsewhere". Each render draws with its own clone instead.
    /// </para>
    /// <para>
    /// Cloning touches the shared source, so it is the one operation that has to be locked. That
    /// costs one short lock per render rather than one per point, and it is the only place the
    /// shared image is read.
    /// </para>
    /// </summary>
    private static Drawing.Image? CloneSymbolImage(Drawing.Image? sharedSymbolImage)
    {
        if (sharedSymbolImage is null)
            return null;

        lock (_symbolImageCloneLock)
        {
            return (Drawing.Image)sharedSymbolImage.Clone();
        }
    }

    // System.Drawing has no thread affinity, so the whole of Render can run on a
    // thread pool thread as long as the brush it hands back is frozen.
    public override bool CanRenderOffUiThread => true;

    public override ImageBrush? Render(IEnumerable<Feature<Point>> features, double mapScale, double screenWidth, double screenHeight)
        => Render(features, mapScale, screenWidth, screenHeight, CancellationToken.None);

    // the token is looked at between the symbolizers and before the png encode: the two expensive parts
    public override ImageBrush? Render(IEnumerable<Feature<Point>> features, double mapScale, double screenWidth, double screenHeight, CancellationToken cancellationToken)
    {
        var bitmap = AsGdiBitmap(features, mapScale, screenWidth, screenHeight, cancellationToken);

        if (bitmap is null)
            return null;

        if (cancellationToken.IsCancellationRequested)
        {
            bitmap.Dispose();

            return null;
        }

        return ToFrozenBrush(bitmap);
    }

    // disposes the bitmap
    private static ImageBrush ToFrozenBrush(Drawing.Bitmap bitmap)
    {
        BitmapImage image = ImageUtility.CreateBitmapImage(bitmap, Drawing.Imaging.ImageFormat.Png);

        bitmap.Dispose();

        image.Freeze();

        var brush = new ImageBrush(image);

        // without this the brush keeps the affinity of whichever thread created it and
        // cannot be used by the ui thread. Layer opacity and visibility are bound to the
        // Path (BaseLayer.BindWithFrameworkElement), never to the brush, so freezing it
        // costs nothing.
        brush.Freeze();

        return brush;
    }

    #region The labels of several layers in one picture

    /// <summary>
    /// The labels of several layers in one picture, so that they keep clear of each other across
    /// the layers. The first set is labelled first and so takes the room it needs; the sets
    /// after it get what is left. The symbolizers must be ready for the calling thread
    /// (<see cref="RenderStrategy.TryPrepareForOffUiThread"/>). Null when there is nothing to
    /// write or the token was cancelled.
    /// </summary>
    public static ImageBrush? RenderLabels(IReadOnlyList<LayerLabelSet> sets, double mapScale, double imageWidth, double imageHeight, CancellationToken cancellationToken = default)
    {
        var bitmap = RenderLabelsAsGdiBitmap(sets, mapScale, imageWidth, imageHeight, cancellationToken);

        return bitmap is null ? null : ToFrozenBrush(bitmap);
    }

    /// <summary><see cref="RenderLabels"/> as a GDI+ bitmap; the caller disposes it.</summary>
    public static Drawing.Bitmap? RenderLabelsAsGdiBitmap(IReadOnlyList<LayerLabelSet> sets, double mapScale, double imageWidth, double imageHeight, CancellationToken cancellationToken = default)
    {
        if (sets is null || sets.Count == 0 || imageWidth < 1 || imageHeight < 1 || cancellationToken.IsCancellationRequested)
            return null;

        var image = new Drawing.Bitmap((int)imageWidth, (int)imageHeight);

        // one for all the layers: this is what makes them keep clear of each other
        var placer = new LabelPlacer(imageWidth, imageHeight);

        using (var graphics = Drawing.Graphics.FromImage(image))
        {
            foreach (var set in sets)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    image.Dispose();

                    return null;
                }

                // a strategy of the layer's own symbolizers: the gap beside a point comes from the layer's point symbol
                new GdiBitmapRenderStrategy(set.Symbolizers).DrawLayerLabels(graphics, set.Features, mapScale, placer);
            }
        }

        return image;
    }

    private void DrawLayerLabels(Drawing.Graphics graphics, IReadOnlyList<Feature<Point>> features, double mapScale, LabelPlacer placer)
    {
        foreach (var symbolizer in _symbolizers)
        {
            if (symbolizer is not LabelSymbolizer labelSymbolizer || !symbolizer.IsInScaleRange(mapScale))
                continue;

            if (labelSymbolizer.Param?.IsInScaleRangeAndSelected(1.0 / mapScale) != true)
                continue;

            var filteredFeatures = features.Where(symbolizer.IsFilterPassed).ToList();

            if (filteredFeatures.Count > 0)
                DrawLabels(filteredFeatures, graphics, labelSymbolizer, placer);
        }
    }

    #endregion

    public Drawing.Bitmap? AsGdiBitmap(IEnumerable<Feature<Point>> features, double mapScale, double imageWidth, double imageHeight)
        => AsGdiBitmap(features, mapScale, imageWidth, imageHeight, CancellationToken.None);

    /// <summary>Null when <paramref name="cancellationToken"/> is cancelled before the picture is finished.</summary>
    public Drawing.Bitmap? AsGdiBitmap(IEnumerable<Feature<Point>> features, double mapScale, double imageWidth, double imageHeight, CancellationToken cancellationToken)
    {
        if (features.IsNullOrEmpty() || cancellationToken.IsCancellationRequested)
            return null;

        var cancelled = false;

        Drawing.Bitmap image = new Drawing.Bitmap((int)imageWidth, (int)imageHeight);

        using (Drawing.Graphics graphics = Drawing.Graphics.FromImage(image))
        {
            graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;

            // one for the whole picture: the labels of every label symbolizer keep clear of each other
            LabelPlacer? labelPlacer = null;

            foreach (var symbolizer in _symbolizers)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;

                    break;
                }

                // check scale
                if (!symbolizer.IsInScaleRange(mapScale))
                    continue;

                // filter features
                var filteredFeatures = features.Where(symbolizer.IsFilterPassed).ToList();

                if (filteredFeatures.IsNullOrEmpty())
                    continue;

                switch (symbolizer)
                {
                    case SimplePointSymbolizer simplePointSymbolizer:
                        break;

                    case SimpleSymbolizer simpleSymbolizer:
                        {
                            // all three are created per render and disposed here: the pen and the
                            // brush each leaked a gdi handle on every render, and the symbol image
                            // has to be a private clone (see CloneSymbolImage)
                            using var pen = simpleSymbolizer.Param.GetGdiPlusPen();

                            using var fill = simpleSymbolizer.Param.Fill.AsGdiBrush();

                            using var symbolImage = CloneSymbolImage(simpleSymbolizer.Param.PointSymbol?.ImageSymbolGdiPlus);

                            Render(
                                graphics,
                                filteredFeatures,
                                pen,
                                fill,
                                simpleSymbolizer.Param.PointSymbol,
                                symbolImage);
                        }

                        break;

                    case LabelSymbolizer labelSymbolizer:
                        if (!LeaveLabelsOut && labelSymbolizer.Param?.IsInScaleRangeAndSelected(1.0 / mapScale) == true)
                        {
                            labelPlacer ??= new LabelPlacer(imageWidth, imageHeight);

                            DrawLabels(filteredFeatures, graphics, labelSymbolizer, labelPlacer);
                        }
                        break;

                    default:
                        break;
                }
            }
        }

        if (cancelled)
        {
            image.Dispose();

            return null;
        }

        return image;
    }


    #region Private Methods

    private void Render(Drawing.Graphics graphics, IEnumerable<Feature<Point>> features, Drawing.Pen pen, Drawing.Brush brush, SimplePointSymbolizer pointSymbol, Drawing.Image? symbolImage)
    {
        if (features.IsNullOrEmpty())
            return;

        foreach (var item in features)
        {
            AddGeometry(graphics, item.TheGeometry, pen, brush, pointSymbol, symbolImage);
        }
    }

    private int AddGeometry(Drawing.Graphics graphics, Geometry<Point> geometry, Drawing.Pen pen, Drawing.Brush brush, SimplePointSymbolizer pointSymbol, Drawing.Image? symbolImage)
    {
        if (geometry.IsNotValidOrEmpty())
            return 1;

        switch (geometry.Type)
        {
            case GeometryType.Point:
                AddPoint(graphics, geometry, pen, brush, pointSymbol, symbolImage);
                break;

            case GeometryType.LineString:
                AddLineString(graphics, geometry, pen, brush);
                break;

            case GeometryType.Polygon:
                AddPolygon(graphics, geometry, pen, brush);
                break;

            case GeometryType.MultiPoint:
                AddMultiPoint(graphics, geometry, pen, brush, pointSymbol, symbolImage);
                break;

            case GeometryType.MultiLineString:
                AddMultiLineString(graphics, geometry, pen, brush);
                break;

            case GeometryType.MultiPolygon:
                AddMultiPolygon(graphics, geometry, pen, brush);
                break;

            case GeometryType.GeometryCollection:
                AddGeometryCollection(graphics, geometry, pen, brush, pointSymbol, symbolImage);
                break;

            case GeometryType.CircularString:
            case GeometryType.CompoundCurve:
            case GeometryType.CurvePolygon:
            default:
                throw new NotImplementedException();
        }
        return 0;
    }

    private void AddPoint(Drawing.Graphics graphics, Geometry<Point> point, Drawing.Pen pen, Drawing.Brush brush, SimplePointSymbolizer pointSymbol, Drawing.Image? symbolImage)
    {
        //pointSymbol?.EnsureIconLoaded();

        var parsedPoint = point.AsWpfPoint().AsPoint();

        if (pointSymbol?.GeometrySymbol != null)
        {
            GeometryHelper.Transform(graphics, pointSymbol.GeometrySymbol, parsedPoint, pen, brush);
        }
        else if (symbolImage != null)
        {
            // the render-local clone, never pointSymbol.ImageSymbolGdiPlus: that one is shared
            // across threads and DrawImage on it is not thread safe
            graphics.DrawImage(symbolImage, new Drawing.RectangleF((float)(parsedPoint.X - pointSymbol.SymbolWidth / 2.0), (float)(parsedPoint.Y - pointSymbol.SymbolHeight), (float)pointSymbol.SymbolWidth, (float)pointSymbol.SymbolHeight));
        }
        else
        {
            if (pen != null)
            {
                graphics.DrawEllipse(pen, (float)(parsedPoint.X - pointSymbol.SymbolWidth / 2.0), (float)(parsedPoint.Y - pointSymbol.SymbolHeight / 2.0), (float)pointSymbol.SymbolWidth, (float)pointSymbol.SymbolHeight);
            }
            if (brush != null)
            {
                graphics.FillEllipse(brush, (float)(parsedPoint.X - pointSymbol.SymbolWidth / 2.0), (float)(parsedPoint.Y - pointSymbol.SymbolHeight / 2.0), (float)pointSymbol.SymbolWidth, (float)pointSymbol.SymbolHeight);
            }
        }
    }

    private void AddMultiPoint(Drawing.Graphics graphics, Geometry<Point> multiPoint, Drawing.Pen pen, Drawing.Brush brush, SimplePointSymbolizer pointSymbol, Drawing.Image? symbolImage)//, ImageSource pointSymbol, Geometry symbol)
    {
        int numberOfPoints = multiPoint.NumberOfGeometries;

        for (int i = 0; i < numberOfPoints; i++)
        {
            var point = multiPoint.Geometries[i];

            if (point.IsNotValidOrEmpty())
                continue;

            AddPoint(graphics, point, pen, brush, pointSymbol, symbolImage);
        }
    }

    private void AddLineString(Drawing.Graphics graphics, Geometry<Point> lineString, Drawing.Pen pen, Drawing.Brush brush)
    {
        int numberOfPoints = lineString.NumberOfPoints;

        Drawing.PointF[] points = new Drawing.PointF[numberOfPoints];

        for (int i = 0; i < numberOfPoints; i++)
        {
            var parsedPoint = lineString.Points[i].AsWpfPoint();

            points[i] = new Drawing.PointF((float)parsedPoint.X, (float)parsedPoint.Y);
        }

        graphics.DrawLines(pen, points);
    }

    private void AddMultiLineString(Drawing.Graphics graphics, Geometry<Point> multiLineString, Drawing.Pen pen, Drawing.Brush brush)
    {
        int numberOfLineStrings = multiLineString.NumberOfGeometries;

        for (int i = 0; i < numberOfLineStrings; i++)
        {
            var lineString = multiLineString.Geometries[i];

            if (lineString.IsNotValidOrEmpty())
                continue;

            AddLineString(graphics, lineString, pen, brush);
        }
    }

    private static Drawing.PointF[] GetRingPoints(Geometry<Point> ring)
    {
        int numberOfPoints = ring.NumberOfPoints;

        Drawing.PointF[] points = new Drawing.PointF[numberOfPoints];

        for (int i = 0; i < numberOfPoints; i++)
        {
            var parsedPoint = ring.Points[i].AsWpfPoint();

            points[i] = new Drawing.PointF((float)parsedPoint.X, (float)parsedPoint.Y);
        }

        return points;
    }

    private void AddPolygon(Drawing.Graphics graphics, Geometry<Point> polygon, Drawing.Pen pen, Drawing.Brush brush)
    {
        int numberOfRings = polygon.NumberOfGeometries;

        var rings = new Drawing.PointF[numberOfRings][];

        for (int i = 0; i < numberOfRings; i++)
        {
            rings[i] = GetRingPoints(polygon.Geometries[i]);
        }

        // Fill first, then outline — the other way round the fill paints over
        // the inner half of the stroke.
        if (brush != null)
        {
            // All rings in one even-odd path: filled one by one, the holes are painted too.
            using var path = new Drawing.Drawing2D.GraphicsPath(Drawing.Drawing2D.FillMode.Alternate);

            // the callers have checked the polygon: every ring has at least three points
            foreach (var ring in rings)
            {
                path.AddPolygon(ring);
            }

            graphics.FillPath(brush, path);
        }

        if (pen != null)
        {
            foreach (var ring in rings)
            {
                graphics.DrawPolygon(pen, ring);
            }
        }
    }

    private void AddMultiPolygon(Drawing.Graphics graphics, Geometry<Point> multiPolygon, Drawing.Pen pen, Drawing.Brush brush)
    {
        int numberOfPolygons = multiPolygon.NumberOfGeometries;

        for (int i = 0; i < numberOfPolygons; i++)
        {
            var polygon = multiPolygon.Geometries[i];

            if (polygon.IsNotValidOrEmpty())
                continue;

            AddPolygon(graphics, polygon, pen, brush);
        }
    }

    private void AddGeometryCollection(Drawing.Graphics graphics, Geometry<Point> multiPolygon, Drawing.Pen pen, Drawing.Brush brush, SimplePointSymbolizer pointSymbol, Drawing.Image? symbolImage)
    {
        int numberOfPolygons = multiPolygon.NumberOfGeometries;

        for (int i = 0; i < numberOfPolygons; i++)
        {
            var polygon = multiPolygon.Geometries[i];

            if (polygon.IsNotValidOrEmpty())
                continue;

            AddGeometry(graphics, polygon, pen, brush, pointSymbol, symbolImage);
        }
    }

    /// <summary>
    /// Writes the labels of one label symbolizer. A label is written only where
    /// <paramref name="placer"/> finds room for it, so labels never sit on one another; the text is
    /// read and measured only for a feature that still has a chance, which is what keeps a layer
    /// with far more features than the picture has room for cheap.
    /// </summary>
    private void DrawLabels(List<Feature<Point>> features, Drawing.Graphics graphic, LabelSymbolizer symbolizer, LabelPlacer placer)
    {
        var labels = symbolizer.Param;

        if (features.Count == 0 || labels?.FontFamily is null)
            return;

        graphic.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;

        graphic.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;

        graphic.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;

        // anti-aliased, not ClearType: the picture is transparent, and ClearType needs to know
        // the colour behind the letters
        graphic.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        // GDI+ objects have no thread safety, and rendering runs on thread pool threads
        // (CanRenderOffUiThread). Every drawing object here must therefore be created per call
        // and disposed: a shared static brush threw "Object is currently in use elsewhere" as soon
        // as two layers drew labels at the same time - which zooming does constantly.
        using var font = CreateLabelFont(labels);

        using var brush = labels.Foreground?.AsGdiBrush() ?? new Drawing.SolidBrush(Drawing.Color.Black);

        using var plate = labels.Background?.AsGdiBrush();

        using var haloPen = CreateHaloPen(labels);

        // with a halo the letters are written over their own outline, and only text laid out
        // without grid fitting sits exactly on it
        if (haloPen is not null)
            graphic.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAlias;

        // the text is centred in the box the placer gives, whatever its direction: with a point
        // as the origin, right-to-left text hangs to the left of it instead
        const Drawing.StringFormatFlags flags = Drawing.StringFormatFlags.NoWrap | Drawing.StringFormatFlags.NoClip;

        using var format = new Drawing.StringFormat
        {
            Alignment = Drawing.StringAlignment.Center,
            LineAlignment = Drawing.StringAlignment.Center,
            FormatFlags = flags,
        };

        var lineHeight = font.GetHeight(graphic);

        // a path takes the size in the picture's units (pixels), the font holds it in points
        var emSize = font.SizeInPoints * graphic.DpiY / 72f;

        // the same value is often written many times (a voltage, a type): measured once
        var sizes = new Dictionary<string, Drawing.SizeF>();

        // the width of each letter alone, for the estimate that comes before the real measure
        var advances = new Dictionary<char, double>();

        using var typographic = (Drawing.StringFormat)Drawing.StringFormat.GenericTypographic.Clone();

        Func<char, double> measureAdvance = character => graphic.MeasureString(character.ToString(), font, Drawing.PointF.Empty, typographic).Width;

        // a label in two sizes (VisualParameters.SmallTextMarker): what follows the marker is
        // written in this font, on the same baseline, and the marker itself is not written
        using var smallFont = labels.SmallTextMarker.HasValue
            ? new Drawing.Font(font.FontFamily, (float)Math.Max(1, font.Size * labels.SmallTextScale), font.Style, font.Unit)
            : null;

        // the runs of a text in two sizes, or null for a text of one size
        List<SizedTextRun>? RunsOf(string text)
            => smallFont is null || text.IndexOf(labels.SmallTextMarker!.Value) < 0 ? null : SizedTextRun.Split(text, labels.SmallTextMarker);

        float WidthOf(string part, Drawing.Font partFont)
            => part.Length == 0 ? 0 : graphic.MeasureString(part, partFont, Drawing.PointF.Empty, typographic).Width;

        // how far below the top of its line a font's baseline is, in pixels
        float AscentOf(Drawing.Font partFont)
            => partFont.SizeInPoints * graphic.DpiY / 72f
                * partFont.FontFamily.GetCellAscent(partFont.Style) / partFont.FontFamily.GetEmHeight(partFont.Style);

        LayOutLabels(
            features,
            symbolizer,
            placer,
            lineHeight,
            text => EstimateMinLabelWidth(text, lineHeight, advances, measureAdvance),
            Measure,
            Draw);

        (double Width, double Height) Measure(string text)
        {
            if (!sizes.TryGetValue(text, out var size))
            {
                if (sizes.Count > 4096)
                    sizes.Clear();

                var sized = RunsOf(text);

                sizes[text] = size = sized is null
                    ? graphic.MeasureString(text, font)
                    : new Drawing.SizeF(sized.Sum(run => WidthOf(run.Text, run.IsSmall ? smallFont! : font)), lineHeight);
            }

            return (size.Width, size.Height);
        }

        void Draw(string text, BoundingBox box, double angle)
        {
            var rectangle = new Drawing.RectangleF((float)box.XMin, (float)box.YMin, (float)box.Width, (float)box.Height);

            Drawing.Drawing2D.GraphicsState? state = null;

            // a label along a line: drawn level around the origin, the picture turned under it
            if (angle != 0)
            {
                state = graphic.Save();

                graphic.TranslateTransform((float)(box.XMin + box.Width / 2), (float)(box.YMin + box.Height / 2));

                graphic.RotateTransform((float)angle);

                rectangle = new Drawing.RectangleF(-rectangle.Width / 2, -rectangle.Height / 2, rectangle.Width, rectangle.Height);
            }

            format.FormatFlags = labels.IsRtl || text.HasRtlCharacters() ? flags | Drawing.StringFormatFlags.DirectionRightToLeft : flags;

            if (plate is not null)
                graphic.FillRectangle(plate, rectangle);

            var sized = RunsOf(text);

            if (sized is not null)
            {
                // the runs side by side, centred together in the box, the small ones lowered so
                // that all stand on one baseline
                var left = rectangle.X + (rectangle.Width - sized.Sum(run => WidthOf(run.Text, run.IsSmall ? smallFont! : font))) / 2;
                var top = rectangle.Y + (rectangle.Height - lineHeight) / 2;

                // on one baseline, or raised until the tops of the small digits are level with the
                // tops of the large (GDI+ has no cap height: 0.72 of the em is close for digits)
                var smallDrop = labels.IsSmallTextRaised
                    ? (AscentOf(font) - 0.72f * font.SizeInPoints * graphic.DpiY / 72f) - (AscentOf(smallFont!) - 0.72f * smallFont!.SizeInPoints * graphic.DpiY / 72f)
                    : AscentOf(font) - AscentOf(smallFont!);

                var runs = new List<(string Text, Drawing.Font Font, Drawing.PointF Origin)>();

                foreach (var run in sized)
                {
                    var runFont = run.IsSmall ? smallFont! : font;

                    runs.Add((run.Text, runFont, new Drawing.PointF(left, run.IsSmall ? top + smallDrop : top)));

                    left += WidthOf(run.Text, runFont);
                }

                if (haloPen is not null)
                {
                    using var path = new Drawing.Drawing2D.GraphicsPath();

                    foreach (var run in runs)
                    {
                        if (run.Text.Length > 0)
                            path.AddString(run.Text, run.Font.FontFamily, (int)run.Font.Style, run.Font.SizeInPoints * graphic.DpiY / 72f, run.Origin, typographic);
                    }

                    graphic.DrawPath(haloPen, path);
                }

                foreach (var run in runs)
                {
                    if (run.Text.Length > 0)
                        graphic.DrawString(run.Text, run.Font, brush, run.Origin, typographic);
                }
            }
            else if (haloPen is null)
            {
                graphic.DrawString(text, font, brush, rectangle, format);
            }
            else
            {
                // the halo is the outline of the letters drawn wide. The letters themselves are then
                // written as text, not filled from the outline: a filled outline has no hinting and
                // comes out heavier and softer, which at label sizes reads as a smudge
                using var path = new Drawing.Drawing2D.GraphicsPath();

                // font.FontFamily is the font's own family, not a copy: disposing it breaks the font
                path.AddString(text, font.FontFamily, (int)font.Style, emSize, rectangle, format);

                graphic.DrawPath(haloPen, path);

                graphic.DrawString(text, font, brush, rectangle, format);
            }

            if (state is not null)
                graphic.Restore(state);
        }

        graphic.Flush();

        // deliberately not disposed here: AsGdiBitmap owns this Graphics through a using block and
        // keeps drawing the remaining symbolizers on it. Disposing it meant every symbolizer that
        // happened to come after a label one drew on a disposed Graphics.
    }

    /// <summary>
    /// The GDI+ font of a label: its family, size, weight and style. A label that never said its
    /// weight is bold, as every label of this strategy was before the weight could be chosen.
    /// </summary>
    internal static Drawing.Font CreateLabelFont(VisualParameters labels, string? fallbackFamily = null)
    {
        // through the factory: a font packaged with the application is not found by its name
        return GdiFontFactory.Create(labels.FontFamily, Math.Max(1, labels.FontSize), GetLabelFontStyle(labels), fallbackFamily);
    }

    internal static Drawing.FontStyle GetLabelFontStyle(VisualParameters? labels)
    {
        var style = Drawing.FontStyle.Regular;

        if (labels?.FontWeight is not { } weight || weight.ToOpenTypeWeight() >= System.Windows.FontWeights.SemiBold.ToOpenTypeWeight())
            style |= Drawing.FontStyle.Bold;

        if (labels is not null && labels.FontStyle != System.Windows.FontStyles.Normal)
            style |= Drawing.FontStyle.Italic;

        return style;
    }

    private static Drawing.Pen? CreateHaloPen(VisualParameters labels)
    {
        if (!(labels.HaloRadius > 0))
            return null;

        var color = GetHaloColor(labels);

        // round joins: a mitred outline grows spikes at the sharp corners of letters
        return new Drawing.Pen(Drawing.Color.FromArgb(color.A, color.R, color.G, color.B), (float)(labels.HaloRadius * 2))
        {
            LineJoin = Drawing.Drawing2D.LineJoin.Round,
        };
    }

    //internal Drawing.Bitmap ParseSqlGeometry(
    //  List<Feature<Point>> features,
    //  double width,
    //  double height,
    //  Func<Feature<Point>, VisualParameters> symbologyRule)
    //{
    //    var result = new Drawing.Bitmap((int)width, (int)height);
    //    Drawing.Graphics graphics = Drawing.Graphics.FromImage(result);
    //    if (features != null)
    //    {
    //        foreach (var item in features)
    //        {
    //            if (item.TheGeometry is null)
    //                continue;
    //            var symbology = symbologyRule(item);
    //            var pen = symbology.GetGdiPlusPen(symbology.Opacity);
    //            var brush = symbology.GetGdiPlusFillBrush(symbology.Opacity);
    //            AddGeometry(graphics, item.TheGeometry, pen, brush, symbology.PointSymbol);
    //        }
    //    }
    //    return result;
    //}

    #endregion
}
