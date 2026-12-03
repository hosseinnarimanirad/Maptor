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

    /// <summary>The halo's colour: the one asked for, else the one that contrasts with the text.</summary>
    protected static Color GetHaloColor(VisualParameters labels)
    {
        if (labels.Halo is SolidColorBrush halo)
            return Color.FromArgb((byte)Math.Round(halo.Color.A * halo.Opacity), halo.Color.R, halo.Color.G, halo.Color.B);

        var text = (labels.Foreground as SolidColorBrush)?.Color ?? Colors.Black;

        return Converters.ColorToContrastBrushConverter.GetContrastColor(text);
    }

    #endregion
}
