using System;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Collections.Generic;

using IRI.Maptor.Extensions; 
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

public abstract class RenderStrategy
{
    protected readonly IEnumerable<ISymbolizer> _symbolizers;

    public RenderStrategy(IEnumerable<ISymbolizer> symbolizer)
    {
        _symbolizers = symbolizer;
    }

    /// <summary>
    /// True when <see cref="Render"/> may be called from a thread pool thread and its result
    /// handed back to the ui thread. Such a strategy must touch no <see cref="System.Windows.Threading.DispatcherObject"/>
    /// and must freeze the brush it returns.
    /// <para>
    /// GDI+ qualifies; strategies that go through <see cref="System.Windows.Media.Imaging.RenderTargetBitmap"/>
    /// do not, because it requires an STA thread and the thread pool is MTA.
    /// </para>
    /// </summary>
    public virtual bool CanRenderOffUiThread => false;

    /// <summary>
    /// Call on the ui thread before handing <see cref="Render"/> to a worker: the symbolizers hold
    /// wpf brushes and fonts, which have thread affinity until frozen (GdiBitmapRenderStrategy
    /// reads them through AsGdiBrush / GetGdiPlusPen). Returns false when they cannot all be
    /// frozen, in which case the caller must render on the ui thread instead.
    /// </summary>
    public bool TryPrepareForOffUiThread()
    {
        if (_symbolizers is null)
            return true;

        foreach (var symbolizer in _symbolizers)
        {
            if (symbolizer is SymbolizerBase { Param: not null } symbolizerBase && !symbolizerBase.Param.TryFreezeVisuals())
                return false;
        }

        return true;
    }

    public abstract ImageBrush? Render(IEnumerable<Feature<Point>> features, double mapScale, double screenWidth, double screenHeight);

    /// <summary>
    /// <see cref="Render(IEnumerable{Feature{Point}}, double, double, double)"/> for a caller that may stop
    /// wanting the picture: null when <paramref name="cancellationToken"/> is cancelled. Here the token is
    /// looked at once, before the drawing; a strategy that draws off the ui thread overrides this to look
    /// at it while drawing as well.
    /// </summary>
    public virtual ImageBrush? Render(IEnumerable<Feature<Point>> features, double mapScale, double screenWidth, double screenHeight, CancellationToken cancellationToken)
        => cancellationToken.IsCancellationRequested ? null : Render(features, mapScale, screenWidth, screenHeight);

    #region Labels (what every strategy decides the same way)

    /// <summary>
    /// True when the labels are written elsewhere: the map places the labels of all its layers
    /// together, in one picture above them (<see cref="GdiBitmapRenderStrategy.RenderLabels"/>),
    /// and a layer's own picture then holds its features only.
    /// </summary>
    public bool LeaveLabelsOut { get; set; }

    /// <summary>True when one of the symbolizers writes labels at this scale.</summary>
    public static bool HasLabels(IEnumerable<ISymbolizer>? symbolizers, double mapScale)
    {
        if (symbolizers is null)
            return false;

        foreach (var symbolizer in symbolizers)
        {
            if (symbolizer is LabelSymbolizer labels && labels.IsInScaleRange(mapScale) && labels.Param?.IsInScaleRangeAndSelected(1.0 / mapScale) == true)
                return true;
        }

        return false;
    }

    // used when a label symbolizer names no placement; never changed, so sharing it is safe
    private static readonly LabelPlacementOptions _automaticPlacement = new LabelPlacementOptions();

    protected static LabelPlacementOptions GetPlacement(LabelSymbolizer symbolizer) => symbolizer.Param?.LabelPlacement ?? _automaticPlacement;

    /// <summary>
    /// The gap between a point and a label beside it: half of the largest point symbol the layer
    /// draws, plus a little air, so the label clears the symbol.
    /// </summary>
    protected double GetPointLabelDistance()
    {
        var largest = 0.0;

        foreach (var symbolizer in _symbolizers)
        {
            if (symbolizer is SimpleSymbolizer { Param.PointSymbol: { } pointSymbol })
                largest = Math.Max(largest, Math.Max(pointSymbol.SymbolWidth, pointSymbol.SymbolHeight));
        }

        return largest / 2.0 + 2;
    }

    /// <summary>
    /// The label point of a feature (screen pixels), and whether the feature is a point: a label
    /// goes beside a point and across anything else. False when the feature has none.
    /// </summary>
    protected static bool TryGetLabelPoint(Feature<Point>? feature, VisualParameters labels, out Point labelPoint, out bool isPoint)
    {
        labelPoint = default!;
        isPoint = false;

        var geometry = feature?.TheGeometry;

        if (geometry is null || labels.PositionFunc is null || geometry.IsNullOrEmpty())
            return false;

        try
        {
            labelPoint = labels.PositionFunc(geometry);
        }
        catch (Exception)
        {
            // a geometry the position function cannot handle loses its label, not the layer's
            return false;
        }

        if (labelPoint is null || double.IsNaN(labelPoint.X) || double.IsNaN(labelPoint.Y))
            return false;

        isPoint = geometry.Type == GeometryType.Point || geometry.Type == GeometryType.MultiPoint;

        return true;
    }

    // the gap between a line and the label above it, on top of half the line's width
    private const double LineLabelGap = 2;

    // the picture's area when its size is not known: everything a screen can hold
    private static readonly BoundingBox _unknownView = new BoundingBox(-1e7, -1e7, 1e7, 1e7);

    /// <summary>
    /// The labels of one label symbolizer: which feature goes first, where each label goes (or
    /// that it is left out), the same for every strategy. A strategy gives the three things that
    /// depend on how it writes text: a cheap smallest width (see <see cref="EstimateMinLabelWidth"/>),
    /// the real size, and the writing itself. <paramref name="draw"/> gets the label's box as if
    /// level, centred where the label goes, and the angle (degrees, clockwise) to turn it by
    /// around that centre: 0 except for a label along a line.
    /// </summary>
    protected void LayOutLabels(
        List<Feature<Point>> features,
        LabelSymbolizer symbolizer,
        LabelPlacer placer,
        double lineHeight,
        Func<string, double> estimateMinWidth,
        Func<string, (double Width, double Height)> measure,
        Action<string, BoundingBox, double> draw)
    {
        var labels = symbolizer.Param;

        if (labels is null || features.Count == 0)
            return;

        var placement = GetPlacement(symbolizer);

        var pointDistance = GetPointLabelDistance();

        var lineGap = GetLineLabelGap();

        var view = placer.View ?? _unknownView;

        var minHeight = lineHeight * 0.9;

        // labels allowed to overlap are all written, so their order changes nothing
        var order = placement.AllowOverlap ? null : LabelOrder.Create(features, placement.PriorityAttribute);

        var repeats = placement.LineRepeatDistance > 0 ? new RepeatedLabelFilter(placement.LineRepeatDistance) : null;

        for (var n = 0; n < features.Count; n++)
        {
            var feature = features[order?[n] ?? n];

            var geometry = feature?.TheGeometry;

            if (geometry is null || geometry.IsNullOrEmpty())
                continue;

            var text = symbolizer.GetText(feature);

            if (text.Length == 0)
                continue;

            var isArea = geometry.Type == GeometryType.Polygon || geometry.Type == GeometryType.MultiPolygon;

            var isLine = geometry.Type == GeometryType.LineString || geometry.Type == GeometryType.MultiLineString;

            if (placement.AutoPosition && isLine && placement.FollowLine)
            {
                // a label turned along a line stays on one line
                if (text.IndexOf('\n') >= 0)
                    text = text.Replace('\n', ' ');
            }
            else if (placement.WrapWidth > 0 && estimateMinWidth(text) * 2 > placement.WrapWidth)
            {
                // the estimate is at least half the real width: a text it puts under half the
                // wrap width certainly fits and is not measured here
                text = LabelTextWrapper.Wrap(text, placement.WrapWidth, line => measure(line).Width);
            }

            double x, y;

            if (placement.AutoPosition && isArea)
            {
                var minWidth = GetMinWidth(text);

                // the search for the inner point is made only when the polygon can hold the label
                if (!PolygonLabelPoint.TryFind(geometry, view, minWidth, GetMinHeight(text), out x, out y))
                    continue;

                LayOutLevelLabel(text, x, y, null, minWidth);
            }
            else if (placement.AutoPosition && isLine)
            {
                var path = LineLabelPath.Create(geometry, view);

                if (path is null)
                    continue;

                if (placement.FollowLine)
                {
                    LayOutLineLabel(text, path);
                }
                else if (path.TryGetPosition(0, 0, out x, out y, out _) && repeats?.IsRepeated(text, x, y) != true)
                {
                    if (LayOutLevelLabel(text, x, y, null))
                        repeats?.Add(text, x, y);
                }
            }
            else
            {
                // a point, or a position the symbolizer fixes: its own label point
                if (!TryGetLabelPoint(feature, labels, out var labelPoint, out var isPoint))
                    continue;

                if (labels.LabelAngle != 0)
                    LayOutTurnedLabel(text, labelPoint.X, labelPoint.Y, labels.LabelAngle);
                else
                    LayOutLevelLabel(text, labelPoint.X, labelPoint.Y, isPoint ? pointDistance : null);
            }
        }

        // the least width and height of a text of one or more lines
        double GetMinWidth(string text)
        {
            if (text.IndexOf('\n') < 0)
                return estimateMinWidth(text);

            var widest = 0.0;

            foreach (var line in text.Split('\n'))
                widest = Math.Max(widest, estimateMinWidth(line));

            return widest;
        }

        double GetMinHeight(string text)
        {
            var lines = 1;

            foreach (var character in text)
            {
                if (character == '\n')
                    lines++;
            }

            return minHeight * lines;
        }

        bool LayOutLevelLabel(string text, double x, double y, double? distance, double? minWidth = null)
        {
            // measuring a text is the expensive step: it is done only for a label that has room
            // even at the least width it can have
            if (!placer.CanPlace(x, y, minWidth ?? GetMinWidth(text), GetMinHeight(text), placement, distance))
                return false;

            var size = measure(text);

            if (!placer.TryPlace(x, y, size.Width, size.Height, placement, distance, out var box))
                return false;

            draw(text, box, 0);

            return true;
        }

        // a label turned by a fixed angle (VisualParameters.LabelAngle), centred on its point
        void LayOutTurnedLabel(string text, double x, double y, double angle)
        {
            var size = measure(text);

            if (!placer.TryPlaceRotated(x, y, size.Width, size.Height, angle, placement))
                return;

            draw(text, new BoundingBox(x - size.Width / 2, y - size.Height / 2, x + size.Width / 2, y + size.Height / 2), angle);
        }

        void LayOutLineLabel(string text, LineLabelPath path)
        {
            var minWidth = estimateMinWidth(text);

            // a label longer than the visible line is left out: it would hang off its ends
            if (!path.TryGetPosition(minWidth, minHeight / 2 + lineGap, out var x, out var y, out var angle))
                return;

            if (repeats?.IsRepeated(text, x, y) == true)
                return;

            // the estimate's position is close to, not the same as, the real one: a heuristic
            // test, unlike the level labels' (it may skip a label that would just have fitted)
            if (!placer.CanPlaceRotated(x, y, minWidth, minHeight, angle, placement))
                return;

            var size = measure(text);

            if (!path.TryGetPosition(size.Width, size.Height / 2 + lineGap, out x, out y, out angle))
                return;

            if (repeats?.IsRepeated(text, x, y) == true)
                return;

            if (!placer.TryPlaceRotated(x, y, size.Width, size.Height, angle, placement))
                return;

            repeats?.Add(text, x, y);

            draw(text, new BoundingBox(x - size.Width / 2, y - size.Height / 2, x + size.Width / 2, y + size.Height / 2), angle);
        }
    }

    // half of the widest line the layer draws, plus a little air: a label above a line clears it
    private double GetLineLabelGap()
    {
        var widest = 0.0;

        foreach (var symbolizer in _symbolizers)
        {
            if (symbolizer is SimpleSymbolizer { Param: { } param } && param.StrokeThickness > widest)
                widest = param.StrokeThickness;
        }

        return widest / 2 + LineLabelGap;
    }

    /// <summary>
    /// A width the label of <paramref name="text"/> is certainly not narrower than, from the widths
    /// of its letters one by one (each letter is measured once and kept in
    /// <paramref name="advances"/>). It is what lets a label with no room be dropped without
    /// laying its text out, which is the expensive part. Joined scripts are counted at half: their
    /// letters are narrower inside a word than alone.
    /// </summary>
    protected static double EstimateMinLabelWidth(string text, double lineHeight, Dictionary<char, double> advances, Func<char, double> measureAdvance)
    {
        var sum = 0.0;

        foreach (var character in text)
        {
            if (!advances.TryGetValue(character, out var advance))
                advances[character] = advance = measureAdvance(character);

            sum += advance;
        }

        return Math.Max(lineHeight * 0.3, sum * (text.HasRtlCharacters() ? 0.5 : 0.9));
    }

    // the automatic halo lets a little of the map through: a solid one reads as a sticker
    private const byte AutomaticHaloAlpha = 216;

    /// <summary>The halo's colour: the one asked for, else the one that contrasts with the text, slightly see-through.</summary>
    protected internal static Color GetHaloColor(VisualParameters labels)
    {
        if (labels.Halo is SolidColorBrush halo)
            return Color.FromArgb((byte)Math.Round(halo.Color.A * halo.Opacity), halo.Color.R, halo.Color.G, halo.Color.B);

        var text = (labels.Foreground as SolidColorBrush)?.Color ?? Colors.Black;

        var contrast = Converters.ColorToContrastBrushConverter.GetContrastColor(text);

        return Color.FromArgb(AutomaticHaloAlpha, contrast.R, contrast.G, contrast.B);
    }

    #endregion
}
