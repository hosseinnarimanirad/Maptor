using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>
/// A map grid as a map layer: <strong>one</strong> layer per grid.
/// </summary>
/// <remarks>
/// <para>
/// Everything a grid draws — its lines in every weight, the collar along the edges of the view, the
/// ticks and the values in it, and for MGRS the names of the squares — comes from one data source
/// and one layer, told apart by the <c>Kind</c> attribute that each symbolizer filters on. The
/// renderer computes its filtered feature list once per symbolizer and uses it for shapes and
/// labels alike, so this costs one pass per symbolizer and gives the legend a single row for the
/// grid.
/// </para>
/// <para>
/// <strong>Why not a group of layers.</strong> Two earlier shapes were tried and both failed. A
/// layer per weight was rejected outright — a grid should be one thing in the legend. A
/// <see cref="GroupLayer"/> holding a lines layer and a values layer looked right but could not be
/// taken off the map again: <c>LayerManager.Remove</c> tests its rule only against non-group layers
/// (a group is recursed into and never matched), so removing a group by identity does nothing. The
/// grid stayed drawn, the menu item unchecked itself, and the next tick added a second copy. One
/// plain <see cref="VectorLayer"/> has none of that.
/// </para>
/// </remarks>
public static class MapGridLayers
{
    /// <summary>
    /// The zoom level an MGRS grid starts writing at. Below it the view holds a continent, where
    /// even the grid zone names run into each other, so nothing is written: the grid zone cells
    /// still draw, they simply go unnamed until level <c>4</c>. The engine leaves the collar out at
    /// the same point (<see cref="MapGridOptions.MgrsMaxLabelPixelSize"/>).
    /// </summary>
    internal const int MgrsMinLabelZoomLevel = 4;

    /// <summary>
    /// The UTM grid is not drawn below this zoom level. Further out a screen holds twenty zones or
    /// more, each a strip a few dozen pixels wide: no metric line could be drawn, and the zone
    /// boundaries alone are the graticule's 6° meridians over again. From here the zones are wide
    /// enough to name, and two levels on the metric lines begin.
    /// </summary>
    internal const int UtmMinZoomLevel = 5;

    /// <summary>
    /// The grid, as one layer: its lines, and the values written in the collar along the edges of
    /// the view.
    /// </summary>
    /// <param name="definition">
    /// The grid. Held by reference by the data source, so later edits to its interval, label sides
    /// or tier take effect on the next render.
    /// </param>
    /// <param name="style">Colours and weights; the default is chosen from the grid's kind.</param>
    /// <param name="options">The engine's knobs; the shared defaults when omitted.</param>
    /// <param name="composer">
    /// The grids of the map this layer goes on, when it shares the map with others: they are then
    /// laid out together and write in one collar.
    /// </param>
    public static VectorLayer Create(
        MapGridDefinition definition, MapGridStyle? style = null, MapGridOptions? options = null, MapGridComposer? composer = null)
    {
        if (definition is null)
            throw new ArgumentNullException(nameof(definition));

        var theStyle = style ?? MapGridStyle.For(definition);

        var isMgrs = definition.Kind == MapGridKind.Mgrs;

        // A fresh interval per symbolizer - the type is mutable, and two symbolizers sharing one
        // instance would let a later edit move both.
        ScaleInterval TextRange() => isMgrs ? ScaleInterval.Create(MgrsMinLabelZoomLevel) : ScaleInterval.All;

        // The first symbolizer is the one the symbology dialog edits:
        // SymbolizableLayer.GetMainOrDefaultSymbology() returns it and nothing else. It also draws
        // first, at the bottom — where the casing has to be. So the first one draws nothing: it only
        // holds the principal weight's colour and thickness for the dialog and the legend, and every
        // stroke that is drawn follows it. One edit recolours the whole grid.
        var leader = CreateStroke(theStyle.Hex, theStyle.MajorThickness, theStyle.MajorOpacity);

        leader.IsFilterPassed = _ => false;

        var casing = CreateStroke(
            theStyle.CasingHex,
            theStyle.MajorThickness + theStyle.CasingExtraThickness,
            theStyle.CasingOpacity,
            MapGridLineKind.Major,
            MapGridLineKind.Block,
            MapGridLineKind.ZoneSeam);

        var minor = CreateStroke(theStyle.Hex, theStyle.MinorThickness, theStyle.MinorOpacity, MapGridLineKind.Minor);

        // Short dashes: a subdivision must not be taken for a numbered line, and thinner and
        // fainter alone did not say so.
        minor.Param.DashStyle = MinorDashes;
        minor.Param.PenDashCap = PenLineCap.Flat;

        var major = CreateStroke(theStyle.Hex, theStyle.MajorThickness, theStyle.MajorOpacity, MapGridLineKind.Major);

        var block = CreateStroke(theStyle.Hex, theStyle.BlockThickness, theStyle.BlockOpacity, MapGridLineKind.Block);

        var seam = CreateStroke(theStyle.Hex, theStyle.SeamThickness, theStyle.SeamOpacity, MapGridLineKind.ZoneSeam);

        // Dashed: where the grid restarts is a boundary, not a line of the grid, and a dash says so
        // without the weight a solid line that heavy would have. There are only a few on screen.
        seam.Param.DashStyle = SeamDashes;
        seam.Param.PenDashCap = PenLineCap.Flat;

        // The collar is shared by every grid on the map, so its line is not in any grid's colour
        // and does not follow a recolouring.
        var frame = CreateStroke(theStyle.FrameHex, theStyle.FrameThickness, theStyle.FrameOpacity);

        frame.IsFilterPassed = ByKind(MapGridDataSource.FrameKind);

        var tick = CreateStroke(theStyle.Hex, theStyle.TickThickness, theStyle.TickOpacity, MapGridLineKind.Tick);

        // Fill only: the band is a plate under the values, and its edge is the frame's to draw.
        var band = SimpleSymbolizer.Create(hexFill: theStyle.BandHex, hexStroke: null, strokeThickness: 0, opacity: theStyle.BandOpacity);

        band.IsFilterPassed = ByKind(MapGridDataSource.BandKind);

        MapGridSymbologyLink.Attach(leader.Param, minor.Param, major.Param, block.Param, seam.Param, tick.Param);

        var values = CreateValues(theStyle, TextRange(), isUpTheSides: false);

        // the values up the left and right edges are turned to read along the edge
        var sideValues = CreateValues(theStyle, TextRange(), isUpTheSides: true);

        // Drawn in this order, bottom to top: the casing under every line it backs, the lines from
        // lightest to heaviest, then the collar over the ends of the lines, and the writing last.
        var symbolizers = new List<ISymbolizer> { leader, casing, minor, major };

        if (isMgrs)
            symbolizers.Add(block);

        symbolizers.AddRange(new ISymbolizer[] { seam, band, frame, tick, values, sideValues });

        if (isMgrs)
            symbolizers.Add(CreateCaptions(theStyle, TextRange()));

        return new VectorLayer(
            definition.Title,
            MapGridDataSource.Create(definition, options, composer),
            symbolizers,
            LayerType.VectorLayer,
            RenderMode.Default,
            RasterizationMethod.DrawingVisual,
            definition.Kind == MapGridKind.Utm ? ScaleInterval.Create(UtmMinZoomLevel) : ScaleInterval.All,
            LegendViewModel.DefaultTocGroup)
        {
            CanUserDelete = true,

            // The values are already laid out, and are written with the layer's own (WPF) text:
            // lighter than the map's shared label picture, and what the grid's look was designed with.
            WritesItsOwnLabels = true,
        };
    }

    // In multiples of the pen's thickness.
    private static readonly DashStyle SeamDashes = CreateDashes(6, 4);

    // About 3 px on, 3 px off at the default weight.
    private static readonly DashStyle MinorDashes = CreateDashes(5, 5);

    private static DashStyle CreateDashes(double dash, double gap)
    {
        var dashes = new DashStyle(new double[] { dash, gap }, 0);

        dashes.Freeze();

        return dashes;
    }

    /// <summary>One line weight: a stroke, matched to the lines that carry that weight.</summary>
    private static SimpleSymbolizer CreateStroke(string hex, double thickness, double opacity, params MapGridLineKind[] kinds)
    {
        // Stroke only, never a fill: these are lines, and a fill on an unclosed polyline would be
        // drawn as though it were closed.
        var symbolizer = SimpleSymbolizer.Create(hexFill: null, hexStroke: hex, strokeThickness: thickness, opacity: opacity);

        if (kinds.Length > 0)
            symbolizer.IsFilterPassed = ByKind(kinds.Select(kind => kind.ToString()).ToArray());

        return symbolizer;
    }

    /// <summary>
    /// The values on the lines. Filtered to the point features that carry them, so the line
    /// symbolizers never see them and this never sees a line.
    /// </summary>
    private static LabelSymbolizer CreateValues(MapGridStyle style, ScaleInterval visibleRange, bool isUpTheSides)
    {
        var labels = LabelSymbolizer.Create(
            fontSize: style.FontSize,
            foreground: BrushHelper.CreateBrush(style.Hex) ?? Brushes.Black,
            fontFamily: new FontFamily(style.FontFamilyName),
            positionFunc: geometry => geometry.GetCentroidPlusPoint(),
            visibleRange: visibleRange,
            isRtl: false);

        var isValue = ByKind(MapGridDataSource.LabelKind);

        labels.IsFilterPassed = feature => isValue(feature) && IsUpASide(feature) == isUpTheSides;

        // reading upwards, as the northings of a printed sheet do
        if (isUpTheSides)
            labels.Param!.LabelAngle = -90;

        // the data source has already laid the values out: each is written exactly on its point
        labels.Param!.LabelPlacement = LabelPlacementOptions.CreateExact();

        // bold: the values are read over the map and over the grid's own lines
        labels.Param.FontWeight = System.Windows.FontWeights.Bold;

        // the zeros a metric value ends in are written smaller, as on a printed sheet
        labels.Param.SmallTextMarker = MapGridDataSource.SmallTextMarker;
        labels.Param.SmallTextScale = style.SmallDigitScale;
        labels.Param.IsSmallTextRaised = true;

        // the values are written on the map itself, over its lines: the halo is what keeps them readable
        labels.Param.HaloRadius = style.HaloRadius;

        return labels;
    }

    /// <summary>
    /// The names inside an MGRS grid — <c>39S</c>, or <c>39S WV</c>. Larger and fainter than the
    /// values: a name is the context they are read against, not a reading itself, and a paper sheet
    /// would carry it in the collar rather than on the map at all.
    /// </summary>
    private static LabelSymbolizer CreateCaptions(MapGridStyle style, ScaleInterval visibleRange)
    {
        var colour = (BrushHelper.CreateBrush(style.Hex) as SolidColorBrush)?.Color ?? Colors.Black;

        var foreground = new SolidColorBrush(Color.FromArgb(style.CaptionAlpha, colour.R, colour.G, colour.B));

        foreground.Freeze();

        var captions = LabelSymbolizer.Create(
            fontSize: style.CaptionFontSize,
            foreground: foreground,
            fontFamily: new FontFamily(style.FontFamilyName),
            positionFunc: geometry => geometry.GetCentroidPlusPoint(),
            visibleRange: visibleRange,
            isRtl: false);

        captions.IsFilterPassed = ByKind(MapGridDataSource.CaptionKind);

        captions.Param!.FontWeight = System.Windows.FontWeights.SemiBold;

        captions.Param.LabelPlacement = LabelPlacementOptions.CreateExact();

        return captions;
    }

    /// <summary>Matches the features of the given kinds, by the attribute the data source writes.</summary>
    private static bool IsUpASide(Feature<Point> feature)
        => feature.Attributes.TryGetValue(MapGridDataSource.SideFieldName, out var value)
            && value is string side
            && (side == nameof(MapGridSide.Left) || side == nameof(MapGridSide.Right));

    private static Func<Feature<Point>, bool> ByKind(params string[] expected)
        => feature => feature?.Attributes is not null
            && feature.Attributes.TryGetValue(MapGridDataSource.KindFieldName, out var value)
            && value is string kind
            && Array.IndexOf(expected, kind) >= 0;
}
