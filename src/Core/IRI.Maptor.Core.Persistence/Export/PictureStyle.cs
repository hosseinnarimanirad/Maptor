using IRI.Maptor.Core.Spatial.IO.Dxf;

namespace IRI.Maptor.Core.Persistence.Export;

/// <summary>
/// How a layer is drawn when it is exported as a picture (SVG, EPS): one style for every feature, taken from
/// the layer's own symbology by the caller. Widths and radii are in picture units (SVG pixels, EPS points).
/// </summary>
public sealed class PictureStyle
{
    /// <summary>Polygon and point fill; null for no fill. The alpha is kept (SVG) or blended with white (EPS).</summary>
    public RgbColor? FillColor { get; set; }

    /// <summary>Outline and line colour; null for black.</summary>
    public RgbColor? StrokeColor { get; set; }

    public double StrokeWidth { get; set; } = 1;

    public double PointRadius { get; set; } = 3;

    /// <summary>A plain style: black lines and outlines, no fill.</summary>
    public static PictureStyle Default => new();
}
