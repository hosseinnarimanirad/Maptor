using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Tests.Common;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What the two render strategies write for a label symbolizer, read back from the pixels of the
/// picture: which attribute, where, and that labels do not sit on one another. Made-up features
/// in screen pixels, as the map hands them over.
/// </summary>
[Collection(WpfCollection.Name)]
public class LabelRenderTest
{
    private const int Width = 400;

    private const int Height = 200;

    public enum Strategy
    {
        Gdi,
        DrawingVisual,
    }

    private static Feature<Point> At(double x, double y, string attribute, string value)
        => new(Geometry<Point>.Create(x, y), new Dictionary<string, object> { [attribute] = value });

    /// <summary>A label symbolizer on its own, written at its point exactly unless a test says otherwise.</summary>
    private static LabelSymbolizer Labels(string? attribute, bool isRtl = false, double haloRadius = 0, LabelPlacementOptions? placement = null)
    {
        var parameters = VisualParameters.CreateLabel(ScaleInterval.All, 16, Brushes.Black, new FontFamily("Tahoma"), geometry => geometry.GetCentroidPlusPoint(), isRtl);

        parameters.HaloRadius = haloRadius;
        parameters.Halo = Brushes.Red;
        parameters.LabelPlacement = placement ?? LabelPlacementOptions.CreateFixed(0.5, 0.5);

        return new LabelSymbolizer(parameters, attribute);
    }

    /// <summary>The picture as BGRA bytes (premultiplied or not: the tests only compare and look at alpha).</summary>
    private static byte[] Render(Strategy strategy, LabelSymbolizer symbolizer, params Feature<Point>[] features)
    {
        byte[] pixels = [];

        WpfTestHost.Run(() =>
        {
            RenderStrategy renderer = strategy == Strategy.Gdi
                ? new GdiBitmapRenderStrategy([symbolizer])
                : new DrawingVisualRenderStrategy([symbolizer]);

            var brush = renderer.Render(features, mapScale: 1.0 / 1000, Width, Height);

            pixels = new byte[Width * Height * 4];

            if (brush?.ImageSource is not BitmapSource image)
                return;

            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, Width * 4, 0);
        });

        return pixels;
    }

    private static int Painted(byte[] pixels)
    {
        var count = 0;

        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] > 40)
                count++;
        }

        return count;
    }

    /// <summary>The left and right edges of what was painted.</summary>
    private static (int Left, int Right) PaintedColumns(byte[] pixels)
    {
        var left = int.MaxValue;
        var right = int.MinValue;

        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] <= 40)
                continue;

            var x = i / 4 % Width;

            left = Math.Min(left, x);
            right = Math.Max(right, x);
        }

        return (left, right);
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void TheSymbolizersAttributeIsWritten_NotTheFeaturesOwn(Strategy strategy)
    {
        // the feature's own label attribute ("Label") is absent: only the symbolizer names "name"
        var named = Render(strategy, Labels("name"), At(200, 100, "name", "Substation"));

        Assert.True(Painted(named) > 100);

        var other = Render(strategy, Labels("other"), At(200, 100, "name", "Substation"));

        Assert.Equal(0, Painted(other));
    }

    /// <summary>A feature without the label column used to throw KeyNotFoundException and lose the layer's picture.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void AFeatureWithoutTheColumn_HasNoLabel_AndTheOthersAreStillWritten(Strategy strategy)
    {
        var pixels = Render(strategy, Labels("name"), At(100, 50, "code", "x"), At(200, 100, "name", "Line 12"));

        Assert.True(Painted(pixels) > 50);
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void ALabelOnATakenPlace_IsLeftOut(Strategy strategy)
    {
        var first = At(200, 100, "name", "North");
        var second = At(206, 104, "name", "South");

        var alone = Render(strategy, Labels("name"), first);
        var both = Render(strategy, Labels("name"), first, second);

        // the second one is not there at all: the picture is the first one's
        Assert.Equal(alone, both);

        // ... unless the labels are allowed to overlap
        var overlapping = Render(strategy, Labels("name", placement: LabelPlacementOptions.CreateExact()), first, second);

        Assert.NotEqual(alone, overlapping);
    }

    /// <summary>Two labels with room for both are both written.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void LabelsWithRoom_AreAllWritten(Strategy strategy)
    {
        var one = Render(strategy, Labels("name"), At(100, 50, "name", "North"));
        var two = Render(strategy, Labels("name"), At(100, 50, "name", "North"), At(300, 150, "name", "North"));

        Assert.InRange(Painted(two), Painted(one) * 1.8, Painted(one) * 2.2);
    }

    /// <summary>
    /// Right-to-left text used to hang to the left of its point (its right edge half a label
    /// away from it); it is centred like any other text.
    /// </summary>
    [Theory]
    [InlineData(Strategy.Gdi, true)]
    [InlineData(Strategy.Gdi, false)]
    [InlineData(Strategy.DrawingVisual, true)]
    [InlineData(Strategy.DrawingVisual, false)]
    public void PersianText_IsCentredOnItsPoint(Strategy strategy, bool isRtl)
    {
        var pixels = Render(strategy, Labels("name", isRtl), At(200, 100, "name", "پست برق"));

        var (left, right) = PaintedColumns(pixels);

        Assert.True(right > left);
        Assert.InRange((left + right) / 2.0, 194, 206);
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void Halo_IsDrawnAroundTheLetters(Strategy strategy)
    {
        var plain = Render(strategy, Labels("name"), At(200, 100, "name", "Tower"));
        var halo = Render(strategy, Labels("name", haloRadius: 2), At(200, 100, "name", "Tower"));

        static int Red(byte[] pixels)
        {
            var count = 0;

            // B, G, R, A: strongly red and opaque
            for (var i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] > 200 && pixels[i + 2] > 200 && pixels[i] < 60 && pixels[i + 1] < 60)
                    count++;
            }

            return count;
        }

        Assert.Equal(0, Red(plain));
        Assert.True(Red(halo) > 50);
        Assert.True(Painted(halo) > Painted(plain));
    }

    /// <summary>A point is labelled beside it by default, so the label does not cover the symbol.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void APoint_IsLabelledBesideIt_ByDefault(Strategy strategy)
    {
        var automatic = Labels("name");

        automatic.Param!.LabelPlacement = null;

        var pixels = Render(strategy, automatic, At(200, 100, "name", "Tower"));

        var (left, _) = PaintedColumns(pixels);

        // to the right of the point, not across it
        Assert.True(left >= 200);
    }
}
