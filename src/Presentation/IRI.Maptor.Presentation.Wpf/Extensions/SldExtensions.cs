using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Helpers;
using System.Windows.Media;
using IRI.Maptor.Core.Ogc;
using MahApps.Metro.IconPacks;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Common.Primitives;
using System.Globalization;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Presentation.Wpf.Converters;

namespace IRI.Maptor.Extensions;

public static class SldExtensions
{
    /// <summary>
    /// The runtime symbolizers of the SLD. Each SLD layer is drawn with ONE of its styles: the one named
    /// <paramref name="styleName"/>, else the one marked IsDefault, else the first (see
    /// <see cref="SldStyleExtensions.FindStyleIndex"/>); the other styles are alternatives, not overlays.
    /// </summary>
    public static List<ISymbolizer> ParseToSymbolizers(this StyledLayerDescriptor sld, string? styleName = null)
    {
        var result = new List<ISymbolizer>();

        var featureTypeStyles = sld.UserLayers.Select(u => SldStyleExtensions.SelectStyle(u.UserStyles, styleName))
            .Where(us => us is not null).SelectMany(us => us!.FeatureTypeStyles).ToList();

        if (!featureTypeStyles.IsNullOrEmpty())
        {
            foreach (var item in featureTypeStyles)
            {
                result.AddRange(item.Parse());
            }
        }

        featureTypeStyles = sld.NamedLayers.Select(n => SldStyleExtensions.SelectStyle(n.UserStyles, styleName))
            .Where(us => us is not null).SelectMany(us => us!.FeatureTypeStyles).ToList();

        if (!featureTypeStyles.IsNullOrEmpty())
        {
            foreach (var item in featureTypeStyles)
            {
                result.AddRange(item.Parse());
            }
        }

        return result;
    }


    public static List<ISymbolizer> Parse(this FeatureTypeStyle featureTypeStyle)
    {
        var result = new List<ISymbolizer>();

        if (featureTypeStyle is null || featureTypeStyle.Rules.IsNullOrEmpty())
            return result;

        // each rule's condition, built once; a rule without a filter applies to every feature
        var conditions = featureTypeStyle.Rules.ToDictionary(r => r, r => r.Filter is null ? (Func<Feature<Point>, bool>)(_ => true) : r.Filter.ParseFilter());

        // SLD 1.0: an ElseFilter rule applies to the features no other rule of the style applies to.
        // Scale ranges are not taken into account (a feature matched by a rule hidden at this scale is
        // still "matched").
        var otherConditions = featureTypeStyle.Rules.Where(r => r.ElseFilter is null).Select(r => conditions[r]).ToList();

        Func<Feature<Point>, bool> elseCondition = feature => !otherConditions.Any(condition => condition(feature));

        foreach (var rule in featureTypeStyle.Rules)
        {
            foreach (var sldSymbolizer in rule.Symbolizers)
            {
                ISymbolizer symbolizer;

                try
                {
                    symbolizer = ParseSymbolizer(sldSymbolizer);
                }
                catch (NotImplementedException)
                {
                    // e.g. RasterSymbolizer — no runtime renderer yet; skip instead of
                    // failing the whole layer (an SLD authored elsewhere may carry one)
                    continue;
                }

                symbolizer.MaxScaleDenominator = rule.MaxScaleDenominator;
                symbolizer.MinScaleDenominator = rule.MinScaleDenominator;

                symbolizer.IsFilterPassed = rule.ElseFilter is not null ? elseCondition : conditions[rule];


                result.Add(symbolizer);
            }
        }

        return result;
    }

    /// <summary>
    /// Parses every symbolizer of a single <see cref="Rule"/> and pairs each runtime
    /// <see cref="ISymbolizer"/> with the source SLD <see cref="Symbolizer"/> it came from
    /// (so callers can determine the geometry kind). Unlike <see cref="Parse(FeatureTypeStyle)"/>
    /// this does NOT copy the rule filter or scale range onto the symbolizer — the legend
    /// swatch renderer neutralizes those and displays them as text instead. Symbolizers that
    /// are not yet supported (e.g. RasterSymbolizer) are skipped.
    /// </summary>
    public static List<(ISymbolizer symbolizer, Symbolizer sldSymbolizer)> ParseWithSource(this Rule rule)
    {
        var result = new List<(ISymbolizer, Symbolizer)>();

        if (rule?.Symbolizers is null)
            return result;

        foreach (var sldSymbolizer in rule.Symbolizers)
        {
            ISymbolizer symbolizer;

            try
            {
                symbolizer = ParseSymbolizer(sldSymbolizer);
            }
            catch (NotImplementedException)
            {
                // e.g. RasterSymbolizer — not renderable to a swatch yet
                continue;
            }

            result.Add((symbolizer, sldSymbolizer));
        }

        return result;
    }

    internal static ISymbolizer ParseSymbolizer(Symbolizer symbolizer)
    {
        switch (symbolizer)
        {
            case PointSymbolizer pointSymbolizer:
                return Parse(pointSymbolizer);

            case LineSymbolizer lineSymbolizer:
                return Parse(lineSymbolizer);

            case PolygonSymbolizer polygonSymbolizer:
                return Parse(polygonSymbolizer);

            case TextSymbolizer textSymbolizer:
                return Parse(textSymbolizer);

            default:
                throw new NotImplementedException("SldExtensions > ");
        }
    }

    /// <summary>
    /// Baseline <see cref="VisualParameters"/> for SLD parsing. SLD treats an omitted
    /// Fill/Stroke as "not painted", so start from transparent/none instead of
    /// <see cref="VisualParameters.CreateNew()"/> — its random brushes leak into map
    /// rendering and mislead the <c>ParseToSld</c> round-trip (a leftover opaque random
    /// fill makes a line symbolizer look like a polygon).
    /// </summary>
    private static VisualParameters CreateNeutralParameters(Brush? fill = null, Brush? stroke = null, double strokeThickness = 1)
        => new VisualParameters(fill ?? Brushes.Transparent, stroke, strokeThickness, opacity: 1);

    private static ISymbolizer Parse(LineSymbolizer lineSymbolizer)
    {
        // SLD default stroke: black, width 1 (kept when the symbolizer carries no Stroke element).
        var visualParameters = CreateNeutralParameters(stroke: new SolidColorBrush(Colors.Black));

        visualParameters.Build(lineSymbolizer.Stroke);

        //var stroke = lineSymbolizer.Stroke.StrokeValue;
        //var strokeThickness = lineSymbolizer.Stroke.StrokeThicknessValue;
        //var strokeOpacity = lineSymbolizer.Stroke.StrokeOpacityValue;
        //var strokeLineJoin = lineSymbolizer.Stroke.StrokeLineJoinValue;
        //var strokeLineCap = lineSymbolizer.Stroke.StrokeLineCapValue;
        //var strokeDashArray = lineSymbolizer.Stroke.StrokeDashArrayValue;
        //var strokeDashOffset = lineSymbolizer.Stroke.StrokeDashOffsetValue;

        //var visualParameters = VisualParameters.GetStroke(stroke, strokeThickness, strokeOpacity);

        //visualParameters.PenLineJoin = strokeLineJoin.Parse();
        //visualParameters.PenLineCap = strokeLineCap.Parse();

        //if (strokeDashArray is not null)
        //    visualParameters.DashStyle = new System.Windows.Media.DashStyle(strokeDashArray.ToList(), strokeDashOffset);

        return new SimpleSymbolizer(visualParameters);
    }

    private static ISymbolizer Parse(PolygonSymbolizer polygonSymbolizer)
    {
        var visualParameters = CreateNeutralParameters();

        visualParameters.Build(polygonSymbolizer.Stroke);

        //var stroke = polygonSymbolizer.Stroke.StrokeValue;
        //var strokeThickness = polygonSymbolizer.Stroke.StrokeThicknessValue;
        //var strokeOpacity = polygonSymbolizer.Stroke.StrokeOpacityValue;
        //var strokeLineJoin = polygonSymbolizer.Stroke.StrokeLineJoinValue;
        //var strokeLineCap = polygonSymbolizer.Stroke.StrokeLineCapValue;
        //var strokeDashArray = polygonSymbolizer.Stroke.StrokeDashArrayValue;
        //var strokeDashOffset = polygonSymbolizer.Stroke.StrokeDashOffsetValue;

        //var fill = polygonSymbolizer.Fill.FillValue;
        //var fillOpacity = polygonSymbolizer.Fill.FillOpacityValue;

        visualParameters.Build(polygonSymbolizer.Fill);

        // todo:  
        //var visualParameters = VisualParameters.Get(fill, stroke, strokeThickness, fillOpacity, strokeOpacity);

        //visualParameters.PenLineJoin = strokeLineJoin.Parse();
        //visualParameters.PenLineCap = strokeLineCap.Parse();

        //if (strokeDashArray is not null)
        //    visualParameters.DashStyle = new System.Windows.Media.DashStyle(strokeDashArray.ToList(), strokeDashOffset);

        return new SimpleSymbolizer(visualParameters);
    }

    public static ISymbolizer Parse(PointSymbolizer pointSymbolizer)
    {
        // SLD default mark: gray fill with a black outline.
        var visualParameters = CreateNeutralParameters(
            fill: new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)),
            stroke: new SolidColorBrush(Colors.Black));

        if (pointSymbolizer.Graphic is null)
            return CreateDefaultPointSimpleSymbolizer(visualParameters);

        if (pointSymbolizer.Graphic.Marks.IsNullOrEmpty())
            return CreateDefaultPointSimpleSymbolizer(visualParameters);

        // todo
        var opacity = pointSymbolizer.Graphic.Opacity ?? SldConstants.DefaultGraphicOpacity;
        var size = pointSymbolizer.Graphic.Size ?? 16;

        // todo
        var rotation = pointSymbolizer.Graphic.Rotation ?? SldConstants.DefaultGraphicRotation;

        var mark = pointSymbolizer.Graphic.Marks.FirstOrDefault();

        if (mark is null)
            return CreateDefaultPointSimpleSymbolizer(visualParameters);

        visualParameters.Build(mark.Stroke);
        visualParameters.Build(mark.Fill);

        System.Windows.Media.Geometry? geometry = mark.ParseToGeometry(size, size);

        visualParameters.PointSymbol = new SimplePointSymbolizer(size) { GeometrySymbol = geometry };

        return new SimpleSymbolizer(visualParameters);
    }

    /// <summary>
    /// Fallback for a PointSymbolizer without a usable Graphic/Mark: a default-size circle
    /// symbol. A non-null <see cref="VisualParameters.PointSymbol"/> is required by the GDI
    /// point renderer (it dereferences SymbolWidth/SymbolHeight).
    /// </summary>
    private static ISymbolizer CreateDefaultPointSimpleSymbolizer(VisualParameters visualParameters)
    {
        visualParameters.PointSymbol = new SimplePointSymbolizer(8);

        return new SimpleSymbolizer(visualParameters);
    }

    /// <summary>GeoServer's option: "false" lets the label overlap others (and be overlapped).</summary>
    public const string VendorConflictResolution = "conflictResolution";

    /// <summary>GeoServer's option: the free space, in pixels, a label keeps around itself.</summary>
    public const string VendorSpaceAround = "spaceAround";

    /// <summary>"true": when the label's position is taken, the positions around the point are tried.</summary>
    public const string VendorOtherPositions = "maptor:otherPositions";

    /// <summary>"false": a line's label is level and centred on the line instead of following it.</summary>
    public const string VendorFollowLine = "maptor:followLine";

    /// <summary>The attribute whose higher values are labelled first.</summary>
    public const string VendorPriority = "maptor:priority";

    /// <summary>How far apart, in pixels, line labels with the same text must be; 0 lets them repeat.</summary>
    public const string VendorLineRepeatDistance = "maptor:repeatDistance";

    public static ISymbolizer Parse(TextSymbolizer textSymbolizer)
    {
        var font = textSymbolizer.Font ?? new Font();
        var fill = textSymbolizer.Fill ?? new Fill();

        var fillColor = ColorHelper.ToWpfColor(fill.FillValue, fill.FillOpacityValue);

        // the label point of any geometry: AsPoint() threw for a line or a polygon, which took
        // the whole layer's picture with it
        var labelParameters = VisualParameters.CreateLabel(ScaleInterval.All, (int)font.FontSizeValue, new SolidColorBrush(fillColor), new FontFamily(font.FontFamilyValue), geometry => geometry.GetCentroidPlusPoint(), isRtl: false);

        // a font that does not say its weight keeps the render strategy's own (see VisualParameters.FontWeight)
        if (font.GetParameter(SldHelper.CssParameter_FontWeight) is not null)
            labelParameters.FontWeight = font.FontWeightValue.Parse();

        labelParameters.FontStyle = font.FontStyleValue.Parse();

        // SLD: a label has a halo only when it asks for one. Radius 1 and white are SLD's defaults.
        labelParameters.HaloRadius = 0;

        if (textSymbolizer.Halo is { } halo)
        {
            labelParameters.HaloRadius = ReadNumber(halo.Radius?.Value) ?? 1;

            labelParameters.Halo = BrushHelper.CreateBrush(
                halo.Fill?.GetParameter(SldHelper.CssParameter_Fill)?.Value ?? "#FFFFFF",
                halo.Fill?.FillOpacityValue ?? 1);
        }

        labelParameters.LabelPlacement = ParseLabelPlacement(textSymbolizer);

        var labelAttribute = textSymbolizer.Label?.PropertyName ?? string.Empty;

        return new LabelSymbolizer(labelParameters, labelAttribute);
    }

    /// <summary>
    /// The placement a TextSymbolizer asks for: PointPlacement's AnchorPoint and Displacement
    /// (a fixed position), LinePlacement (along the line, which is also what an automatic
    /// placement does), and the vendor options above. Null when it says nothing, which leaves
    /// the placement automatic. LinePlacement's PerpendicularOffset and Rotation are not drawn yet.
    /// </summary>
    internal static LabelPlacementOptions? ParseLabelPlacement(TextSymbolizer textSymbolizer)
    {
        var point = textSymbolizer.LabelPlacement?.PointPlacement;
        var line = textSymbolizer.LabelPlacement?.LinePlacement;

        var conflictResolution = GetVendorOption(textSymbolizer, VendorConflictResolution);
        var spaceAround = ReadNumber(GetVendorOption(textSymbolizer, VendorSpaceAround));
        var otherPositions = GetVendorOption(textSymbolizer, VendorOtherPositions);
        var followLine = GetVendorOption(textSymbolizer, VendorFollowLine);
        var priority = GetVendorOption(textSymbolizer, VendorPriority);
        var repeatDistance = ReadNumber(GetVendorOption(textSymbolizer, VendorLineRepeatDistance));

        if (point is null && line is null && conflictResolution is null && spaceAround is null && otherPositions is null &&
            followLine is null && priority is null && repeatDistance is null)
        {
            return null;
        }

        var result = new LabelPlacementOptions();

        if (point is not null)
        {
            result.AutoPosition = false;

            // SLD's default anchor: the middle of the label's left edge
            result.AnchorX = ReadNumber(point.AnchorPoint?.AnchorPointX?.Value) ?? 0;
            result.AnchorY = ReadNumber(point.AnchorPoint?.AnchorPointY?.Value) ?? 0.5;

            result.DisplacementX = ReadNumber(point.Displacement?.DisplacementX?.Value) ?? 0;
            result.DisplacementY = ReadNumber(point.Displacement?.DisplacementY?.Value) ?? 0;
        }

        result.AllowOverlap = string.Equals(conflictResolution, "false", StringComparison.OrdinalIgnoreCase);

        result.TryOtherPositions = string.Equals(otherPositions, "true", StringComparison.OrdinalIgnoreCase);

        if (spaceAround is { } margin)
            result.Margin = margin;

        // a LinePlacement asks for labels along the line whatever the vendor option says
        result.FollowLine = line is not null || !string.Equals(followLine, "false", StringComparison.OrdinalIgnoreCase);

        result.PriorityAttribute = string.IsNullOrWhiteSpace(priority) ? null : priority;

        if (repeatDistance is { } distance)
            result.LineRepeatDistance = Math.Max(0, distance);

        return result;
    }

    private static string? GetVendorOption(TextSymbolizer textSymbolizer, string name)
        => textSymbolizer.VendorOptions?.LastOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))?.Value?.Trim();

    private static double? ReadNumber(string? value)
        => double.TryParse(value?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;

    #region Helper methods

    public static System.Windows.Media.PenLineJoin Parse(this Sld_StrokeLineJoin sld_StrokeLineJoin)
    {
        return sld_StrokeLineJoin switch
        {
            Sld_StrokeLineJoin.Bevel => System.Windows.Media.PenLineJoin.Bevel,
            Sld_StrokeLineJoin.Mitre => System.Windows.Media.PenLineJoin.Miter,
            Sld_StrokeLineJoin.Round => System.Windows.Media.PenLineJoin.Round,
            _ => throw new NotImplementedException()
        };
    }

    public static System.Windows.Media.PenLineCap Parse(this Sld_StrokeLineCap sld_StrokeLineCap)
    {
        return sld_StrokeLineCap switch
        {
            Sld_StrokeLineCap.Butt => System.Windows.Media.PenLineCap.Flat,
            Sld_StrokeLineCap.Square => System.Windows.Media.PenLineCap.Square,
            Sld_StrokeLineCap.Round => System.Windows.Media.PenLineCap.Round,
            _ => throw new NotImplementedException()
        };
    }

    public static System.Windows.FontStyle Parse(this Sld_FontStyle sld_FontStyle)
    {
        return sld_FontStyle switch
        {
            Sld_FontStyle.Normal => System.Windows.FontStyles.Normal,
            Sld_FontStyle.Italic => System.Windows.FontStyles.Italic,
            Sld_FontStyle.Oblique => System.Windows.FontStyles.Oblique,
            _ => throw new NotImplementedException()
        };
    }

    public static System.Windows.FontWeight Parse(this Sld_FontWeight sld_FontWeight)
    {
        return sld_FontWeight switch
        {
            Sld_FontWeight.Normal => System.Windows.FontWeights.Normal,
            Sld_FontWeight.Bold => System.Windows.FontWeights.Bold,
            _ => throw new NotImplementedException()
        };
    }

    public static System.Windows.Media.Geometry? ParseToGeometry(this Mark mark, int width, int height)
    {
        System.Windows.Media.Geometry? geometry = mark.WellKnownNameValue switch
        {
            WellKnownMark.x => System.Windows.Media.Geometry.Parse("M90 390l120-120 130 120 30-30-130-120 130-120-30-30-130 120-120-120-30 30 120 120-120 120 30 30z"),
            WellKnownMark.circle => null,
            WellKnownMark.star => System.Windows.Media.Geometry.Parse(new PackIconMaterial() { Kind = PackIconMaterialKind.Star, Height = height, Width = width }.Data),
            WellKnownMark.triangle => System.Windows.Media.Geometry.Parse("M192 704h640l-320-448z"),
            WellKnownMark.square => System.Windows.Media.Geometry.Parse("M10,14V10H14V14H10Z"),
            _ => null
        };

        if (geometry != null)
        {
            // Clone so we can modify it
            geometry = geometry.Clone();

            // Get original bounds
            var bounds = geometry.Bounds;

            double scaleX = width / bounds.Width;
            double scaleY = height / bounds.Height;

            // To preserve aspect ratio, pick min(scaleX, scaleY)
            double scale = Math.Min(scaleX, scaleY);

            var transformGroup = new TransformGroup();
            transformGroup.Children.Add(new ScaleTransform(scale, scale));
            transformGroup.Children.Add(new TranslateTransform(-bounds.X * scale - bounds.Width / 2.0 * scale,
                                                                -bounds.Y * scale - bounds.Height / 2.0 * scale));

            geometry.Transform = transformGroup;
        }

        return geometry;
    }

    #endregion

    /// <summary>
    /// Rebuilds a (synthetic) SLD from runtime symbolizers. <paramref name="spatialModelMode"/>
    /// is the owning layer's geometry kind; when provided it decides line/polygon/point directly
    /// instead of guessing from the fill's alpha (a guess that misfires whenever a line symbolizer
    /// carries a leftover opaque fill).
    /// </summary>
    public static StyledLayerDescriptor ParseToSld(this IEnumerable<ISymbolizer> symbolizers, IRI.Maptor.Presentation.Core.SpatialModelMode? spatialModelMode = null)
    {
        var sld = new StyledLayerDescriptor
        {
            Name = "GeneratedSLD",
            Title = "Generated SLD"
        };

        var namedLayer = new NamedLayer
        {
            Name = "GeneratedLayer"
        };

        var userStyle = new UserStyle
        {
            Name = "GeneratedStyle"
        };

        var featureTypeStyle = new FeatureTypeStyle
        {
            Name = "GeneratedFeatureTypeStyle"
        };

        if (!symbolizers.IsNullOrEmpty())
        {
            foreach (var symbolizer in symbolizers)
            {
                var sldSymbolizer = ToSldSymbolizer(symbolizer, spatialModelMode);

                if (sldSymbolizer is null)
                    continue;

                featureTypeStyle.Rules.Add(new Rule
                {
                    MinScaleDenominator = symbolizer.MinScaleDenominator,
                    MaxScaleDenominator = symbolizer.MaxScaleDenominator,
                    Symbolizers = new List<Symbolizer> { sldSymbolizer }
                });
            }
        }

        userStyle.FeatureTypeStyles.Add(featureTypeStyle);
        namedLayer.UserStyles.Add(userStyle);
        sld.NamedLayers.Add(namedLayer);

        return sld;
    }

    private static Symbolizer? ToSldSymbolizer(ISymbolizer symbolizer, IRI.Maptor.Presentation.Core.SpatialModelMode? spatialModelMode = null)
    {
        if (symbolizer is null)
            return null;

        if (symbolizer is LabelSymbolizer labelSymbolizer)
            return ToTextSymbolizer(labelSymbolizer);

        if (symbolizer is SimplePointSymbolizer pointSymbolizer)
            return ToPointSymbolizer(pointSymbolizer);

        if (symbolizer is SimpleSymbolizer simpleSymbolizer)
            return ToSimpleSymbolizer(simpleSymbolizer, spatialModelMode);

        return null;
    }

    private static Symbolizer ToSimpleSymbolizer(SimpleSymbolizer symbolizer, IRI.Maptor.Presentation.Core.SpatialModelMode? spatialModelMode = null)
    {
        var param = symbolizer.Param ?? CreateNeutralParameters();

        var hasPointSymbol = param.PointSymbol?.GeometrySymbol != null || param.PointSymbol?.ImageSymbol != null || param.PointSymbol?.ImageSymbolGdiPlus != null;
        if (hasPointSymbol)
            return ToPointSymbolizer(param);

        // The layer's geometry kind is authoritative when known.
        switch (spatialModelMode)
        {
            case IRI.Maptor.Presentation.Core.SpatialModelMode.Point:
                return ToPointSymbolizer(param);

            case IRI.Maptor.Presentation.Core.SpatialModelMode.Polygon:
                return new PolygonSymbolizer
                {
                    Fill = CreateFill(param.Fill),
                    Stroke = CreateStroke(param)
                };

            case IRI.Maptor.Presentation.Core.SpatialModelMode.Polyline:
                return new LineSymbolizer
                {
                    Stroke = CreateStroke(param)
                };
        }

        var hasFill = (param.Fill as SolidColorBrush)?.Color.A > 0;
        if (hasFill)
        {
            return new PolygonSymbolizer
            {
                Fill = CreateFill(param.Fill),
                Stroke = CreateStroke(param)
            };
        }

        return new LineSymbolizer
        {
            Stroke = CreateStroke(param)
        };
    }

    private static PointSymbolizer ToPointSymbolizer(SimplePointSymbolizer pointSymbolizer)
    {
        var pointSize = (int)Math.Max(1, Math.Round(Math.Max(pointSymbolizer.SymbolWidth, pointSymbolizer.SymbolHeight)));
        var defaultParam = CreateNeutralParameters(
            fill: new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)),
            stroke: new SolidColorBrush(Colors.Black));
        return ToPointSymbolizer(defaultParam, pointSize);
    }

    private static PointSymbolizer ToPointSymbolizer(VisualParameters param, int? sizeOverride = null)
    {
        var size = sizeOverride ?? (int)Math.Max(1, Math.Round(Math.Max(param.PointSymbol?.SymbolWidth ?? 8, param.PointSymbol?.SymbolHeight ?? 8)));
        return new PointSymbolizer
        {
            Graphic = new Graphic
            {
                Size = size,
                Marks = new List<Mark>
                {
                    new Mark
                    {
                        WellKnownName = WellKnownMark.circle.ToString(),
                        Fill = CreateFill(param.Fill),
                        Stroke = CreateStroke(param)
                    }
                }
            }
        };
    }

    private static TextSymbolizer ToTextSymbolizer(LabelSymbolizer symbolizer)
    {
        var param = symbolizer.Param ?? VisualParameters.CreateLabel(ScaleInterval.All, 10, Brushes.Black, new FontFamily("Arial"), p => p.AsPoint(), isRtl: false);
        var fontColor = (param.Foreground as SolidColorBrush)?.Color ?? Colors.Black;

        var result = new TextSymbolizer
        {
            Label = new Label { PropertyName = symbolizer.LabelAttribute ?? string.Empty },
            Font = CreateFont(param),
            Fill = new Fill
            {
                CssParameters = new List<CssParameter>
                {
                    new CssParameter { Name = SldHelper.CssParameter_Fill, Value = ToRgbHex(fontColor) }
                }
            }
        };

        // the automatic halo colour is written out, so another tool draws the same halo
        if (param.HaloRadius > 0)
        {
            result.Halo = new Halo
            {
                Radius = new ParameterValueType { Value = FormatNumber(param.HaloRadius) },
                Fill = CreateFill(param.Halo ?? new SolidColorBrush(ColorToContrastBrushConverter.GetContrastColor(fontColor))),
            };
        }

        if (param.LabelPlacement is { } placement)
            WriteLabelPlacement(result, placement);

        return result;
    }

    /// <summary>The vendor options this class reads and writes for a label's placement.</summary>
    internal static readonly string[] PlacementVendorOptions =
    [
        VendorConflictResolution, VendorSpaceAround, VendorOtherPositions, VendorFollowLine, VendorPriority, VendorLineRepeatDistance,
    ];

    /// <summary>
    /// Writes a placement into a TextSymbolizer: PointPlacement for a fixed position, and the
    /// vendor options. The one place a placement becomes SLD, for the map's styles and the editor alike.
    /// </summary>
    internal static void WriteLabelPlacement(TextSymbolizer result, LabelPlacementOptions placement)
    {
        result.VendorOptions ??= new List<VendorOption>();

        if (!placement.AutoPosition)
        {
            result.LabelPlacement = new LabelPlacement
            {
                PointPlacement = new PointPlacement
                {
                    AnchorPoint = new AnchorPoint
                    {
                        AnchorPointX = new ParameterValueType { Value = FormatNumber(placement.AnchorX) },
                        AnchorPointY = new ParameterValueType { Value = FormatNumber(placement.AnchorY) },
                    },
                    Displacement = new Displacement
                    {
                        DisplacementX = new ParameterValueType { Value = FormatNumber(placement.DisplacementX) },
                        DisplacementY = new ParameterValueType { Value = FormatNumber(placement.DisplacementY) },
                    },
                }
            };
        }

        if (placement.AllowOverlap)
            result.VendorOptions.Add(new VendorOption { Name = VendorConflictResolution, Value = "false" });

        if (placement.TryOtherPositions)
            result.VendorOptions.Add(new VendorOption { Name = VendorOtherPositions, Value = "true" });

        result.VendorOptions.Add(new VendorOption { Name = VendorSpaceAround, Value = FormatNumber(placement.Margin) });

        if (!placement.FollowLine)
            result.VendorOptions.Add(new VendorOption { Name = VendorFollowLine, Value = "false" });

        if (!string.IsNullOrWhiteSpace(placement.PriorityAttribute))
            result.VendorOptions.Add(new VendorOption { Name = VendorPriority, Value = placement.PriorityAttribute });

        if (placement.LineRepeatDistance != LabelPlacementOptions.DefaultLineRepeatDistance)
            result.VendorOptions.Add(new VendorOption { Name = VendorLineRepeatDistance, Value = FormatNumber(placement.LineRepeatDistance) });
    }

    private static string FormatNumber(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    internal static Fill CreateFill(Brush? brush)
    {
        var color = (brush as SolidColorBrush)?.Color ?? Colors.Transparent;
        return new Fill
        {
            CssParameters = new List<CssParameter>
            {
                new CssParameter { Name = SldHelper.CssParameter_Fill, Value = ToRgbHex(color) },
                new CssParameter { Name = SldHelper.CssParameter_FillOpacity, Value = ToOpacity(color.A) }
            }
        };
    }

    private static Stroke CreateStroke(VisualParameters param)
    {
        var color = (param.Stroke as SolidColorBrush)?.Color ?? Colors.Black;
        var dashStyle = param.DashStyle;
        var cssParameters = new List<CssParameter>
        {
            new CssParameter { Name = SldHelper.CssParameter_Stroke, Value = ToRgbHex(color) },
            new CssParameter { Name = SldHelper.CssParameter_StrokeWidth, Value = Math.Max(0, param.StrokeThickness).ToString("0.##", CultureInfo.InvariantCulture) },
            new CssParameter { Name = SldHelper.CssParameter_StrokeOpacity, Value = ToOpacity(color.A) },
            new CssParameter { Name = SldHelper.CssParameter_StrokeLineCap, Value = Parse(param.PenDashCap).ToString().ToLowerInvariant() },
            new CssParameter { Name = SldHelper.CssParameter_StrokeLineJoin, Value = Parse(param.PenLineJoin).ToString().ToLowerInvariant() }
        };

        if (dashStyle?.Dashes?.Any() == true)
        {
            cssParameters.Add(new CssParameter
            {
                Name = SldHelper.CssParameter_StrokeDashArray,
                Value = string.Join(" ", dashStyle.Dashes.Select(d => d.ToString("0.##", CultureInfo.InvariantCulture)))
            });
        }

        if (dashStyle is not null && dashStyle.Offset != 0)
        {
            cssParameters.Add(new CssParameter
            {
                Name = SldHelper.CssParameter_StrokeDashOffset,
                Value = dashStyle.Offset.ToString("0.##", CultureInfo.InvariantCulture)
            });
        }

        return new Stroke { CssParameters = cssParameters };
    }

    private static Font CreateFont(VisualParameters param)
    {
        var style = param.FontStyle == System.Windows.FontStyles.Italic ? Sld_FontStyle.Italic
            : param.FontStyle == System.Windows.FontStyles.Oblique ? Sld_FontStyle.Oblique
            : Sld_FontStyle.Normal;

        var result = new Font
        {
            CssParameters = new List<CssParameter>
            {
                new CssParameter { Name = SldHelper.CssParameter_FontFamily, Value = param.FontFamily?.Source ?? "Arial" },
                new CssParameter { Name = SldHelper.CssParameter_FontSize, Value = Math.Max(1, param.FontSize).ToString("0.##", CultureInfo.InvariantCulture) },
                new CssParameter { Name = SldHelper.CssParameter_FontStyle, Value = style.ToString().ToLowerInvariant() },
            }
        };

        // a weight that was never said is left out, so reading the SLD back leaves it unsaid too
        if (param.FontWeight is { } weight)
        {
            var isBold = weight.ToOpenTypeWeight() >= System.Windows.FontWeights.SemiBold.ToOpenTypeWeight();

            result.CssParameters.Add(new CssParameter { Name = SldHelper.CssParameter_FontWeight, Value = (isBold ? Sld_FontWeight.Bold : Sld_FontWeight.Normal).ToString().ToLowerInvariant() });
        }

        return result;
    }

    private static string ToRgbHex(Color color)
    {
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    private static string ToOpacity(byte alpha)
    {
        return (alpha / 255.0).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static Sld_StrokeLineJoin Parse(this System.Windows.Media.PenLineJoin penLineJoin)
    {
        return penLineJoin switch
        {
            System.Windows.Media.PenLineJoin.Bevel => Sld_StrokeLineJoin.Bevel,
            System.Windows.Media.PenLineJoin.Miter => Sld_StrokeLineJoin.Mitre,
            System.Windows.Media.PenLineJoin.Round => Sld_StrokeLineJoin.Round,
            _ => Sld_StrokeLineJoin.Mitre
        };
    }

    private static Sld_StrokeLineCap Parse(this System.Windows.Media.PenLineCap penLineCap)
    {
        return penLineCap switch
        {
            System.Windows.Media.PenLineCap.Round => Sld_StrokeLineCap.Round,
            System.Windows.Media.PenLineCap.Square => Sld_StrokeLineCap.Square,
            _ => Sld_StrokeLineCap.Butt
        };
    }
}
