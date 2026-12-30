using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Dxf;

/// <summary>
/// One named layer of a DXF file to be written: its color, its shapes and its texts.
/// </summary>
public class DxfLayer
{
    /// <summary>
    /// The layer name. The writer replaces the characters a CAD layer name cannot hold and numbers repeated names.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The color of everything on the layer that has no color of its own; white/black when null.
    /// </summary>
    public RgbColor? Color { get; set; }

    public List<DxfShape> Shapes { get; } = new();

    public List<DxfText> Texts { get; } = new();

    public DxfLayer(string name, RgbColor? color = null)
    {
        Name = name;
        Color = color;
    }
}

/// <summary>
/// A geometry to be written on a <see cref="DxfLayer"/>.
/// </summary>
public class DxfShape
{
    public Geometry<Point> Geometry { get; }

    /// <summary>
    /// The shape's own colors; null (or a null stroke color) for the layer's color. The stroke thickness is
    /// in drawing units (metres, for a map in metres), so it is 0 unless a line really has a width.
    /// </summary>
    public DxfColorInfo? Style { get; }

    public DxfShape(Geometry<Point> geometry, DxfColorInfo? style = null)
    {
        Geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        Style = style;
    }
}

/// <summary>
/// A text to be written on a <see cref="DxfLayer"/>, centred on its position.
/// </summary>
public class DxfText
{
    public Point Position { get; }

    /// <summary>
    /// The text, in any language; a line break starts a new line.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// The height of a capital letter, in drawing units.
    /// </summary>
    public double Height { get; }

    /// <summary>
    /// Counterclockwise from the X axis, in degrees.
    /// </summary>
    public double RotationDegrees { get; }

    /// <summary>
    /// Null for the layer's color.
    /// </summary>
    public RgbColor? Color { get; }

    public DxfText(Point position, string text, double height, double rotationDegrees = 0, RgbColor? color = null)
    {
        if (!(height > 0) || double.IsInfinity(height))
            throw new ArgumentOutOfRangeException(nameof(height));

        Position = position;
        Text = text ?? string.Empty;
        Height = height;
        RotationDegrees = rotationDegrees;
        Color = color;
    }
}
