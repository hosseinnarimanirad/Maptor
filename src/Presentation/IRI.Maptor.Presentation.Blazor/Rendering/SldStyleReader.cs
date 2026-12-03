using System.Globalization;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Extensions;
using SldStroke = IRI.Maptor.Core.Ogc.SLD.Stroke;
using SldFill = IRI.Maptor.Core.Ogc.SLD.Fill;

namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// Turns an SLD document into the drawing rules the canvas understands.
///
/// <para>Reads what a canvas can draw: polygon fill and outline, line colour, width and dashes, and
/// point marks by their well-known name. Text symbolizers, picture symbols and graphic fills are
/// skipped; a rule made only of those draws nothing.</para>
/// </summary>
public static class SldStyleReader
{
    /// <summary>
    /// The rules of the style to draw, or null when the text is empty, is not a readable SLD, or
    /// holds nothing a canvas can draw — the caller then falls back to the layer's plain colours.
    /// </summary>
    /// <param name="styleName">The style to draw when the document holds several; otherwise the one
    /// marked as default, otherwise the first.</param>
    public static IReadOnlyList<MapStyleRule>? Read(string? sldXml, string? styleName = null)
    {
        if (string.IsNullOrWhiteSpace(sldXml))
            return null;

        StyledLayerDescriptor? sld;

        try
        {
            if (!SldHelper.TryParse(sldXml, out sld, out _) || sld is null)
                return null;
        }
        catch (Exception)
        {
            // A style that cannot be read must cost the layer its style, not the page its map.
            return null;
        }

        var rules = new List<MapStyleRule>();

        foreach (var styles in StyleLists(sld))
        {
            var style = SelectStyle(styles, styleName);

            if (style is null)
                continue;

            foreach (var featureTypeStyle in style.FeatureTypeStyles ?? [])
            {
                foreach (var rule in featureTypeStyle.Rules ?? [])
                    AddRules(rule, rules);
            }
        }

        return rules.Count == 0 ? null : rules;
    }

    /// <summary>
    /// A label style with what the SLD's first TextSymbolizer says about the label's text (a field
    /// or a template) and its placement; the size, colour and zoom levels stay as they are. The
    /// style unchanged when the SLD has no TextSymbolizer or cannot be read.
    /// </summary>
    public static MapLabelStyle? ApplyLabelOptions(MapLabelStyle? style, string? sldXml, string? styleName = null)
    {
        if (style is null || string.IsNullOrWhiteSpace(sldXml))
            return style;

        try
        {
            if (!SldHelper.TryParse(sldXml, out var sld, out _) || sld is null)
                return style;

            foreach (var styles in StyleLists(sld))
            {
                var text = SelectStyle(styles, styleName)?.FeatureTypeStyles?
                    .SelectMany(featureTypeStyle => featureTypeStyle.Rules ?? [])
                    .SelectMany(rule => rule.Symbolizers ?? [])
                    .OfType<TextSymbolizer>()
                    .FirstOrDefault();

                if (text is null)
                    continue;

                var labelText = SldLabelTemplate.Read(text);

                return style with
                {
                    Column = string.IsNullOrWhiteSpace(labelText) ? style.Column : labelText,
                    Placement = SldLabelPlacement.Read(text) ?? style.Placement,
                };
            }
        }
        catch (Exception)
        {
            // A style that cannot be read must cost the layer its style, not the page its map.
        }

        return style;
    }

    private static IEnumerable<List<UserStyle>?> StyleLists(StyledLayerDescriptor sld)
    {
        foreach (var layer in sld.NamedLayers ?? [])
            yield return layer.UserStyles;

        foreach (var layer in sld.UserLayers ?? [])
            yield return layer.UserStyles;
    }

    /// <summary>The style named <paramref name="styleName"/>, else the one marked default, else the first.</summary>
    private static UserStyle? SelectStyle(List<UserStyle>? styles, string? styleName)
    {
        if (styles is null || styles.Count == 0)
            return null;

        return (string.IsNullOrWhiteSpace(styleName) ? null : styles.FirstOrDefault(style => string.Equals(style.Name, styleName, StringComparison.Ordinal)))
               ?? styles.FirstOrDefault(style => style.IsDefault == true)
               ?? styles[0];
    }

    /// <summary>One drawing rule per drawable symbolizer of the SLD rule, in the SLD's order.</summary>
    private static void AddRules(Rule rule, List<MapStyleRule> rules)
    {
        var isElse = rule.ElseFilter is not null;

        Func<IRI.Maptor.Core.Spatial.Primitives.Feature<IRI.Maptor.Core.Common.Primitives.Point>, bool>? filter = null;

        if (!isElse && rule.Filter is not null)
        {
            try
            {
                filter = rule.Filter.ParseFilter();
            }
            catch (Exception)
            {
                // A filter this reader cannot evaluate: drawing the rule for every feature would
                // show wrong colours, so the rule is left out.
                return;
            }
        }

        foreach (var symbolizer in rule.Symbolizers ?? [])
        {
            var drawing = symbolizer switch
            {
                PolygonSymbolizer polygon => Create(polygon.Fill, polygon.Stroke),
                LineSymbolizer line => Create(null, line.Stroke),
                PointSymbolizer point => Create(point),
                _ => null,
            };

            if (drawing is null)
                continue;

            rules.Add(new MapStyleRule
            {
                Filter = filter,
                IsElse = isElse,
                MinScaleDenominator = rule.MinScaleDenominator,
                MaxScaleDenominator = rule.MaxScaleDenominator,
                Fill = drawing.Fill,
                Stroke = drawing.Stroke,
                LineWidth = drawing.LineWidth,
                Dash = drawing.Dash,
                PointRadius = drawing.PointRadius,
                PointShape = drawing.PointShape,
            });
        }
    }

    private static MapStyleRule? Create(SldFill? fill, SldStroke? stroke, double pointRadius = 4, string pointShape = "circle")
    {
        // An absent Fill or Stroke element means "do not fill" / "do not outline".
        var fillCss = fill is null ? "transparent" : ToCss(fill.FillValue, fill.FillOpacityValue);
        var strokeCss = stroke is null ? "transparent" : ToCss(stroke.StrokeValue, stroke.StrokeOpacityValue);

        if (fillCss == "transparent" && strokeCss == "transparent")
            return null;

        return new MapStyleRule
        {
            Fill = fillCss,
            Stroke = strokeCss,
            LineWidth = stroke is null ? 0 : Math.Clamp(stroke.StrokeThicknessValue, 0, 24),
            Dash = stroke is null ? null : ReadDash(stroke),
            PointRadius = pointRadius,
            PointShape = pointShape,
        };
    }

    private static MapStyleRule? Create(PointSymbolizer point)
    {
        var graphic = point.Graphic;
        var mark = graphic?.Marks?.FirstOrDefault();

        // A picture symbol (ExternalGraphic) cannot be drawn here; without a mark there is nothing to draw.
        if (graphic is null || mark is null)
            return null;

        var radius = Math.Clamp((graphic.Size ?? 8) / 2.0, 1, 32);

        var shape = (mark.WellKnownNameValue ?? WellKnownMark.square).ToString().ToLowerInvariant();

        return Create(mark.Fill, mark.Stroke, radius, shape);
    }

    /// <summary>
    /// Dash lengths in pixels. Read from the raw text with the invariant culture and with either
    /// spaces or commas between the numbers, both of which appear in hand-written documents.
    /// </summary>
    private static double[]? ReadDash(SldStroke stroke)
    {
        var text = stroke.GetParameter(SldHelper.CssParameter_StrokeDashArray)?.Value;

        if (string.IsNullOrWhiteSpace(text))
            return null;

        var lengths = new List<double>();

        foreach (var part in text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var length) || length < 0)
                return null;

            lengths.Add(length);
        }

        return lengths.Count == 0 || lengths.All(length => length == 0) ? null : [.. lengths];
    }

    /// <summary>An SLD colour ("#rrggbb", "#rgb", "rgb()", "rgba()") and its opacity as one CSS
    /// colour; "transparent" when the colour is unreadable or fully clear.</summary>
    private static string ToCss(string? color, double opacity)
    {
        var parsed = SldCategoryRules.ParseColor(color);

        if (parsed is null)
            return "transparent";

        var alpha = Math.Clamp(opacity, 0, 1) * Math.Clamp(parsed.Value.Opacity ?? 1, 0, 1);

        if (alpha <= 0)
            return "transparent";

        var hex = parsed.Value.Rgb.TrimStart('#');

        var r = int.Parse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = int.Parse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = int.Parse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        return alpha >= 1
            ? $"#{hex}"
            : string.Create(CultureInfo.InvariantCulture, $"rgba({r},{g},{b},{alpha:0.###})");
    }
}
