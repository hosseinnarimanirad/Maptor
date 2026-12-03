using IRI.Maptor.Core.Spatial.Helpers.MapGrids;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>
/// How one grid is drawn. Every grid shares the same weights, collar and lettering and differs
/// only in its hue, so two on the map at once read as two of the same thing and can still be told
/// apart at a glance.
/// </summary>
/// <remarks>
/// <para>
/// The weights are a hierarchy, lightest to heaviest: a subdivision, a principal line that carries a
/// number, the edge of a named block (an MGRS 100 km square), and the dashed line where the grid
/// restarts (a UTM zone, an MGRS grid zone cell). All of them are hairlines: a grid sits behind the
/// data, it does not compete with it. They are drawn from one layer by filtered symbolizers rather
/// than from several layers, because the renderer applies each symbolizer's filter to the same
/// feature set.
/// </para>
/// <para>
/// A light casing under the numbered lines keeps a dark grid readable on imagery, where it would
/// otherwise sink into the picture.
/// </para>
/// </remarks>
public sealed record MapGridStyle(
    string Hex,
    double MajorThickness = 1.0,
    double MinorThickness = 0.6,
    double SeamThickness = 1.6,
    double MajorOpacity = 0.6,
    double MinorOpacity = 0.45,
    double SeamOpacity = 0.75,
    int FontSize = 13)
{
    /// <summary>The edge of a named block: heavier than a principal line, lighter than a seam.</summary>
    public double BlockThickness { get; init; } = 1.4;

    public double BlockOpacity { get; init; } = 0.7;

    /// <summary>The piece of a numbered line inside the collar, at full strength so it ties the number to its line.</summary>
    public double TickThickness { get; init; } = 1.4;

    public double TickOpacity { get; init; } = 1.0;

    /// <summary>The line closing the collar on the inside.</summary>
    /// <summary>The size of the zeros a metric value ends in, as a share of <c>FontSize</c>.</summary>
    public double SmallDigitScale { get; init; } = 0.8;

    /// <summary>The light outline around a value, in pixels: values are written on the map, over its lines.</summary>
    public double HaloRadius { get; init; } = 1.3;

    /// <summary>The collar's line. Neutral: the collar belongs to every grid on the map, not to one.</summary>
    public string FrameHex { get; init; } = "#6B7280";

    public double FrameThickness { get; init; } = 0.8;

    public double FrameOpacity { get; init; } = 0.7;

    /// <summary>The light line under the numbered lines.</summary>
    public string CasingHex { get; init; } = "#FFFFFF";

    /// <summary>How much wider than a principal line its casing is, both sides together.</summary>
    public double CasingExtraThickness { get; init; } = 1.2;

    public double CasingOpacity { get; init; } = 0.5;

    /// <summary>The collar the values are written in: light enough to read on, clear enough to see the map through.</summary>
    public string BandHex { get; init; } = "#FFFFFF";

    public double BandOpacity { get; init; } = 0.72;

    /// <summary>
    /// The face of the values. The interface's own, whose figures are all one width, so a column of
    /// values stays aligned without borrowing a programmer's monospaced face.
    /// </summary>
    public string FontFamilyName { get; init; } = "Segoe UI";

    /// <summary>The size of a name written inside the grid — an MGRS grid zone or 100 km square.</summary>
    public int CaptionFontSize { get; init; } = 16;

    /// <summary>How strongly a name inside the grid is written, 0 to 255. Faint: it is context, not a reading.</summary>
    public byte CaptionAlpha { get; init; } = 140;

    /// <summary>A chart blue, the colour a printed sheet gives its graticule.</summary>
    public static MapGridStyle Geodetic { get; } = new MapGridStyle("#2E6FB7");

    /// <summary>Slate: a UTM grid is the one you measure against, so it reads as ink without being black.</summary>
    public static MapGridStyle Utm { get; } = new MapGridStyle("#3D4852");

    /// <summary>Purple, for any named or custom projected grid — clearly neither of the other two.</summary>
    public static MapGridStyle Projected { get; } = new MapGridStyle("#7A4FA3");

    /// <summary>A muted brick red: the colour the MGRS overlay has always had, taken down to sit with the others.</summary>
    public static MapGridStyle Mgrs { get; } = new MapGridStyle("#B4473A");

    public static MapGridStyle For(MapGridDefinition definition) => definition.Kind switch
    {
        MapGridKind.Geodetic => Geodetic,
        MapGridKind.Utm => Utm,
        MapGridKind.Mgrs => Mgrs,
        _ => Projected,
    };
}
