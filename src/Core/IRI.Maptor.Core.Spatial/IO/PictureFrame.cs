using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO;

/// <summary>
/// Places map coordinates on a picture of a fixed width (SVG pixels, EPS points): the extent is scaled to fit
/// inside the margin with its proportions kept, so a layer in metres or degrees gives a picture of a usable
/// size. SVG counts y downwards, PostScript upwards, hence <c>yDown</c>.
/// </summary>
public sealed class PictureFrame
{
    private readonly double _xMin, _yMin, _yMax, _scale, _margin;

    private readonly bool _yDown;

    /// <summary>The whole picture, margin included.</summary>
    public double Width { get; }

    /// <inheritdoc cref="Width"/>
    public double Height { get; }

    /// <summary>Picture units per map unit.</summary>
    public double Scale => _scale;

    private PictureFrame(BoundingBox extent, double scale, double width, double height, double margin, bool yDown)
    {
        _xMin = extent.XMin;
        _yMin = extent.YMin;
        _yMax = extent.YMax;
        _scale = scale;
        _margin = margin;
        _yDown = yDown;
        Width = width;
        Height = height;
    }

    /// <summary>
    /// A frame <paramref name="width"/> wide (margin included) for <paramref name="extent"/>. The height follows
    /// from the extent's proportions; an extent with no width or height (one point, a straight line) is drawn
    /// in a square.
    /// </summary>
    public static PictureFrame Fit(BoundingBox extent, double width, double margin, bool yDown)
    {
        if (width <= 2 * margin)
            throw new ArgumentOutOfRangeException(nameof(width), "The picture must be wider than its margins.");

        var inner = width - 2 * margin;

        var extentWidth = extent.Width;
        var extentHeight = extent.Height;

        double scale;
        double innerHeight;

        if (extentWidth > 0)
        {
            scale = inner / extentWidth;
            innerHeight = extentHeight * scale;

            // a tall, narrow extent: fit the height into a square instead, so the picture is not miles high
            if (innerHeight > inner)
            {
                scale = inner / extentHeight;
                innerHeight = inner;
            }
        }
        else if (extentHeight > 0)
        {
            scale = inner / extentHeight;
            innerHeight = inner;
        }
        else
        {
            // a single point: in the middle of a square
            scale = 1;
            innerHeight = inner;
            extent = new BoundingBox(extent.XMin - inner / 2, extent.YMin - inner / 2, extent.XMin + inner / 2, extent.YMin + inner / 2);
        }

        if (innerHeight <= 0)
            innerHeight = inner;

        return new PictureFrame(extent, scale, width, innerHeight + 2 * margin, margin, yDown);
    }

    public Point ToPicture(Point point)
    {
        var x = _margin + (point.X - _xMin) * _scale;

        var y = _yDown
            ? _margin + (_yMax - point.Y) * _scale
            : _margin + (point.Y - _yMin) * _scale;

        return new Point(x, y);
    }

    public Geometry<Point> ToPicture(Geometry<Point> geometry) => geometry.Transform(ToPicture, 0);
}
