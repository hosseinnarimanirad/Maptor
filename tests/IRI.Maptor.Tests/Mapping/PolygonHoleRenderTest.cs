using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Tests.Common;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// That a filled polygon leaves its holes empty in both render strategies, whichever way its rings run.
/// Made-up squares in screen pixels, read back from the pixels of the picture.
/// </summary>
[Collection(WpfCollection.Name)]
public class PolygonHoleRenderTest
{
    private const int Size = 200;

    public enum Strategy
    {
        Gdi,
        DrawingVisual,
    }

    private static Geometry<Point> Ring(IEnumerable<Point> points, bool reversed = false)
        => Geometry<Point>.Create((reversed ? points.Reverse() : points).ToList(), GeometryType.LineString, 0);

    private static Geometry<Point> Square(double min, double max, bool reversed = false)
        => Ring([new(min, min), new(max, min), new(max, max), new(min, max)], reversed);

    private static Geometry<Point> Polygon(params Geometry<Point>[] rings)
        => Geometry<Point>.Create(rings.ToList(), GeometryType.Polygon, 0);

    private static Geometry<Point> MultiPolygon(params Geometry<Point>[] polygons)
        => Geometry<Point>.Create(polygons.ToList(), GeometryType.MultiPolygon, 0);

    /// <summary>The alpha of every pixel of the picture, row by row.</summary>
    private static byte[] Render(Strategy strategy, Geometry<Point> geometry, string? stroke = null)
    {
        var alphas = new byte[Size * Size];

        WpfTestHost.Run(() =>
        {
            ISymbolizer symbolizer = SimpleSymbolizer.Create("#FF0000", stroke, 2, 1);

            RenderStrategy renderer = strategy == Strategy.Gdi
                ? new GdiBitmapRenderStrategy([symbolizer])
                : new DrawingVisualRenderStrategy([symbolizer]);

            var brush = renderer.Render([new Feature<Point>(geometry)], 1.0 / 1000, Size, Size);

            var image = Assert.IsAssignableFrom<BitmapSource>(brush?.ImageSource);

            var pixels = new byte[Size * Size * 4];

            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, Size * 4, 0);

            for (var i = 0; i < alphas.Length; i++)
                alphas[i] = pixels[4 * i + 3];
        });

        return alphas;
    }

    private static bool IsPainted(byte[] alphas, int x, int y) => alphas[y * Size + x] > 0;

    [Theory]
    [InlineData(Strategy.Gdi, false, false)]
    [InlineData(Strategy.Gdi, false, true)]
    [InlineData(Strategy.Gdi, true, false)]
    [InlineData(Strategy.Gdi, true, true)]
    [InlineData(Strategy.DrawingVisual, false, false)]
    [InlineData(Strategy.DrawingVisual, false, true)]
    [InlineData(Strategy.DrawingVisual, true, false)]
    [InlineData(Strategy.DrawingVisual, true, true)]
    public void Holes_AreLeftEmpty_WhicheverWayTheRingsRun(Strategy strategy, bool shellReversed, bool holeReversed)
    {
        var polygon = Polygon(Square(20, 180, shellReversed), Square(40, 80, holeReversed), Square(120, 160, !holeReversed));

        foreach (var geometry in new[] { polygon, MultiPolygon(polygon) })
        {
            var picture = Render(strategy, geometry, "#0000FF");

            Assert.False(IsPainted(picture, 60, 60));
            Assert.False(IsPainted(picture, 140, 140));

            Assert.True(IsPainted(picture, 30, 30));
            Assert.True(IsPainted(picture, 100, 100));
            Assert.True(IsPainted(picture, 40, 60), "the hole's outline is drawn");
            Assert.False(IsPainted(picture, 5, 5));
        }
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void OverlappingParts_StayFilled(Strategy strategy)
    {
        var picture = Render(strategy, MultiPolygon(Polygon(Square(20, 120)), Polygon(Square(80, 180))));

        Assert.True(IsPainted(picture, 50, 50));
        Assert.True(IsPainted(picture, 100, 100));
        Assert.True(IsPainted(picture, 150, 150));
    }

    /// <summary>A ring should not repeat its first point; one that does is still drawn, and as a hole.</summary>
    [Fact]
    public void Gdi_AHoleThatRepeatsItsFirstPoint_IsLeftEmpty()
    {
        var closed = Ring([new(100, 100), new(140, 100), new(140, 140), new(100, 140), new(100, 100)]);

        var picture = Render(Strategy.Gdi, Polygon(Square(20, 180), closed), "#0000FF");

        Assert.True(IsPainted(picture, 30, 30));
        Assert.False(IsPainted(picture, 120, 120));
    }
}
