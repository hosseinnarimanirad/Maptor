using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Ogc.SLD;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The styles the symbology guide shows, one figure each, and the small pictures of the SLD editor's tips (the
/// samples listed in <see cref="SymbologyGuideSamples.TipOnly"/> are shown only there).
/// </summary>
public enum SymbologyGuideSample
{
    LineSimple,
    LineWide,
    LineOpacity,
    LineDashed,
    LineDotted,
    LineDashDot,
    LineLongShort,
    LineDashFlat,
    LineDashRound,
    LineJoinMitre,
    LineJoinRound,
    LineJoinBevel,
    LineCasing,

    MarkCircle,
    MarkSquare,
    MarkTriangle,
    MarkStar,
    MarkX,
    MarkLarge,
    MarkOutline,

    FillSolid,
    FillOpacity,
    FillOutlineOnly,
    FillWideOutline,

    LabelPlain,
    LabelHalo,
    LabelBold,
    LabelBesidePoint,
}

/// <summary>
/// The label a figure of the symbology guide shows over its picture, as the SLD editor's preview shows a rule's
/// label: the settings of a Label symbol, and where the text sits on the figure (fractions of its width and height,
/// the text centred there).
/// </summary>
public sealed record SymbologyGuideLabel(double FontSize, bool IsBold, string Color, double HaloRadius, string HaloColor, double X, double Y);

/// <summary>
/// The SLD of every figure of the symbology guide (Guides/Symbology*.xaml): the symbolizers of one rule, as the SLD
/// editor would write them. A figure is this SLD drawn by the map's own renderer (<see cref="SymbologyGuideFigure"/>),
/// so it shows what the map shows; nothing is drawn by hand. To add a figure, add a case here and its SLD below.
/// The colours are style data, chosen to read on a light and on a dark page.
/// </summary>
public static class SymbologyGuideSamples
{
    private const string Blue = "#2F6FDE";
    private const string Orange = "#E8793A";
    private const string Dark = "#4A5568";
    private const string Road = "#F6C445";
    private const string Green = "#5BAA6A";
    private const string Slate = "#6B8299";
    private const string Ink = "#1F2937";
    private const string White = "#FFFFFF";

    private static readonly Dictionary<SymbologyGuideSample, string> Symbolizers = new()
    {
        [SymbologyGuideSample.LineSimple] = Line(Blue, 3),
        [SymbologyGuideSample.LineWide] = Line(Blue, 9),
        [SymbologyGuideSample.LineOpacity] = Line(Dark, 3) + Line(Orange, 16, "<CssParameter name=\"stroke-opacity\">0.45</CssParameter>"),
        [SymbologyGuideSample.LineDashed] = Line(Blue, 3, Dash("8 4")),
        [SymbologyGuideSample.LineDotted] = Line(Blue, 3, Dash("2 4")),
        [SymbologyGuideSample.LineDashDot] = Line(Blue, 3, Dash("10 4 2 4")),
        [SymbologyGuideSample.LineLongShort] = Line(Blue, 3, Dash("8 4 2 1")),
        [SymbologyGuideSample.LineDashFlat] = Line(Blue, 6, Dash("3 3") + Cap("butt")),
        [SymbologyGuideSample.LineDashRound] = Line(Blue, 6, Dash("3 3") + Cap("round")),
        [SymbologyGuideSample.LineJoinMitre] = Line(Blue, 14, Join("mitre")),
        [SymbologyGuideSample.LineJoinRound] = Line(Blue, 14, Join("round")),
        [SymbologyGuideSample.LineJoinBevel] = Line(Blue, 14, Join("bevel")),
        [SymbologyGuideSample.LineCasing] = Line(Dark, 11, Join("round")) + Line(Road, 7, Join("round")),

        [SymbologyGuideSample.MarkCircle] = Mark("circle", 16, Blue),
        [SymbologyGuideSample.MarkSquare] = Mark("square", 16, Blue),
        [SymbologyGuideSample.MarkTriangle] = Mark("triangle", 16, Blue),
        [SymbologyGuideSample.MarkStar] = Mark("star", 16, Blue),
        [SymbologyGuideSample.MarkX] = Mark("x", 16, Blue),
        [SymbologyGuideSample.MarkLarge] = Mark("circle", 32, Blue),
        [SymbologyGuideSample.MarkOutline] = Mark("circle", 22, Road, Stroke(Dark, 3)),

        [SymbologyGuideSample.FillSolid] = Polygon(Fill(Green), Stroke(Dark, 1.5)),
        [SymbologyGuideSample.FillOpacity] = Polygon(Fill(Green, 0.35), Stroke(Dark, 1.5)),
        [SymbologyGuideSample.FillOutlineOnly] = Polygon(Fill(Green, 0), Stroke(Dark, 2)),
        [SymbologyGuideSample.FillWideOutline] = Polygon(Fill(Road), Stroke(Orange, 8, Join("round"))),

        [SymbologyGuideSample.LabelPlain] = Polygon(Fill(Slate), string.Empty),
        [SymbologyGuideSample.LabelHalo] = Polygon(Fill(Slate), string.Empty),
        [SymbologyGuideSample.LabelBold] = Polygon(Fill(Slate), string.Empty),
        [SymbologyGuideSample.LabelBesidePoint] = Mark("circle", 12, Blue),
    };

    // the middle point of the three a marker figure shows (LegendSwatchFactory.CreatePreviewFeatures)
    private const double PointX = 0.5, PointY = 0.36;

    private static readonly Dictionary<SymbologyGuideSample, SymbologyGuideLabel> Labels = new()
    {
        [SymbologyGuideSample.LabelPlain] = new(15, false, Ink, 0, White, 0.5, 0.5),
        [SymbologyGuideSample.LabelHalo] = new(15, false, Ink, 2, White, 0.5, 0.5),
        [SymbologyGuideSample.LabelBold] = new(20, true, Ink, 2, White, 0.5, 0.5),
        [SymbologyGuideSample.LabelBesidePoint] = new(13, false, Ink, 2, White, PointX + 0.13, PointY - 0.13),
    };

    /// <summary>
    /// The samples drawn only as small pictures in the SLD editor's tips (<see cref="SymbologyPictureExtension"/>), not
    /// as figures of the guide page: a pattern and a line end the guide describes in words.
    /// </summary>
    public static IReadOnlyCollection<SymbologyGuideSample> TipOnly { get; } = new[]
    {
        SymbologyGuideSample.LineLongShort,
        SymbologyGuideSample.LineDashFlat,
    };

    /// <summary>The label drawn over the sample's picture; null for a sample without one.</summary>
    public static SymbologyGuideLabel? LabelOf(SymbologyGuideSample sample)
        => Labels.TryGetValue(sample, out var label) ? label : null;

    private static string Line(string color, double width, string more = "")
        => $"<LineSymbolizer><Stroke><CssParameter name=\"stroke\">{color}</CssParameter>"
         + $"<CssParameter name=\"stroke-width\">{width.ToString(System.Globalization.CultureInfo.InvariantCulture)}</CssParameter>{more}</Stroke></LineSymbolizer>";

    private static string Mark(string shape, int size, string color, string stroke = "")
        => $"<PointSymbolizer><Graphic><Mark><WellKnownName>{shape}</WellKnownName>{Fill(color)}{stroke}</Mark><Size>{size}</Size></Graphic></PointSymbolizer>";

    private static string Polygon(string fill, string stroke) => $"<PolygonSymbolizer>{fill}{stroke}</PolygonSymbolizer>";

    private static string Fill(string color, double opacity = 1)
        => $"<Fill><CssParameter name=\"fill\">{color}</CssParameter>"
         + (opacity == 1 ? string.Empty : $"<CssParameter name=\"fill-opacity\">{opacity.ToString(System.Globalization.CultureInfo.InvariantCulture)}</CssParameter>")
         + "</Fill>";

    private static string Stroke(string color, double width, string more = "")
        => $"<Stroke><CssParameter name=\"stroke\">{color}</CssParameter>"
         + $"<CssParameter name=\"stroke-width\">{width.ToString(System.Globalization.CultureInfo.InvariantCulture)}</CssParameter>{more}</Stroke>";

    private static string Dash(string pattern) => $"<CssParameter name=\"stroke-dasharray\">{pattern}</CssParameter>";

    private static string Cap(string cap) => $"<CssParameter name=\"stroke-linecap\">{cap}</CssParameter>";

    private static string Join(string join) => $"<CssParameter name=\"stroke-linejoin\">{join}</CssParameter>";

    /// <summary>The sample as a whole SLD document with one rule.</summary>
    public static string SldOf(SymbologyGuideSample sample)
        => "<StyledLayerDescriptor version=\"1.0.0\" xmlns=\"http://www.opengis.net/sld\" xmlns:ogc=\"http://www.opengis.net/ogc\">"
         + "<NamedLayer><Name>sample</Name><UserStyle><FeatureTypeStyle><Rule>"
         + Symbolizers[sample]
         + "</Rule></FeatureTypeStyle></UserStyle></NamedLayer></StyledLayerDescriptor>";

    /// <summary>The sample's rule, read the way a layer's style is read; null when its SLD cannot be read.</summary>
    public static Rule? RuleOf(SymbologyGuideSample sample)
        => SldHelper.Parse(SldOf(sample))?.NamedLayers
            .SelectMany(l => l.UserStyles)
            .SelectMany(s => s.FeatureTypeStyles)
            .SelectMany(f => f.Rules)
            .FirstOrDefault();
}
