using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// One drawing rule of a layer: which features it applies to, at which scales, and how they look.
/// Colours are CSS colours, ready for the canvas.
///
/// <para>A layer with rules is drawn rule by rule, in order, each over the one before: a feature
/// that passes two rules is drawn twice (a wide casing under a narrow line, for example).</para>
/// </summary>
public sealed class MapStyleRule
{
    /// <summary>Which features the rule draws. Null draws every feature.</summary>
    public Func<Feature<Point>, bool>? Filter { get; init; }

    /// <summary>True for the "everything else" rule: it draws the features no other rule's filter
    /// accepts. <see cref="Filter"/> is ignored.</summary>
    public bool IsElse { get; init; }

    /// <summary>The rule draws from this scale denominator (1:x) on, inclusive. Null: no limit.</summary>
    public double? MinScaleDenominator { get; init; }

    /// <summary>The rule draws below this scale denominator (1:x), exclusive. Null: no limit.</summary>
    public double? MaxScaleDenominator { get; init; }

    public string Fill { get; init; } = "transparent";

    public string Stroke { get; init; } = "transparent";

    public double LineWidth { get; init; } = 1;

    /// <summary>Dash and gap lengths in pixels, or null for a solid line.</summary>
    public double[]? Dash { get; init; }

    /// <summary>Half the size of a point symbol, in pixels.</summary>
    public double PointRadius { get; init; } = 4;

    /// <summary>"circle", "square", "triangle", "star", "cross" or "x".</summary>
    public string PointShape { get; init; } = "circle";

    public bool IsInScaleRange(double scaleDenominator) =>
        (MinScaleDenominator is null || scaleDenominator >= MinScaleDenominator)
        && (MaxScaleDenominator is null || scaleDenominator < MaxScaleDenominator);
}

/// <summary>
/// How a layer's labels are written: which attribute is the text, how large, in which colour, and at
/// which zoom levels.
/// </summary>
/// <param name="Column">Attribute whose value is the label text, or a template of text and fields in braces
/// (<see cref="IRI.Maptor.Core.Spatial.Labeling.LabelTemplate"/>), like <c>{number} / {line}</c>.</param>
/// <param name="SizePixels">Text height in pixels.</param>
/// <param name="Color">Text colour in the stack's stored <c>#AARRGGBB</c> form.</param>
/// <param name="MinZoomLevel">First zoom level labels are written at; null means no limit.</param>
/// <param name="MaxZoomLevel">Last zoom level labels are written at; null means no limit.</param>
public sealed record MapLabelStyle(string Column, double SizePixels, string? Color, int? MinZoomLevel, int? MaxZoomLevel)
{
    /// <summary>Where the labels go and how they give way; null places them automatically.</summary>
    public IRI.Maptor.Core.Spatial.Labeling.LabelPlacementOptions? Placement { get; init; }

    /// <summary>A CSS font-family for the labels; null uses the font of the page the map is on.</summary>
    public string? FontFamily { get; init; }

    public bool IsWithinZoomRange(int zoomLevel) =>
        (MinZoomLevel is null || zoomLevel >= MinZoomLevel)
        && (MaxZoomLevel is null || zoomLevel <= MaxZoomLevel);
}
