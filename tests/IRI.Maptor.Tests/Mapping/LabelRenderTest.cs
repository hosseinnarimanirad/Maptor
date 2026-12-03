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

    /// <summary>
    /// GDI+ finds fonts by name among the installed ones, so a font packaged with the application
    /// was silently replaced by the system's default: the labels must be written in the font asked for.
    /// </summary>
    [Fact]
    public void GdiLabels_AreWrittenInThePackagedFont_NotTheSystemFallback()
    {
        static LabelSymbolizer In(FontFamily font)
        {
            var parameters = VisualParameters.CreateLabel(ScaleInterval.All, 16, Brushes.Black, font, geometry => geometry.GetCentroidPlusPoint(), isRtl: true);

            parameters.HaloRadius = 0;
            parameters.LabelPlacement = LabelPlacementOptions.CreateFixed(0.5, 0.5);

            return new LabelSymbolizer(parameters, "name");
        }

        var feature = At(200, 100, "name", "پست برق ۱۵۲");

        var packaged = Render(Strategy.Gdi, In(IRI.Maptor.Presentation.Wpf.Assets.Fonts.IriFonts.IranSans), feature);

        // what GDI+ gives for a name it does not know
        var fallback = Render(Strategy.Gdi, In(new FontFamily(System.Drawing.SystemFonts.DefaultFont.Name)), feature);

        Assert.True(Painted(packaged) > 100);
        Assert.NotEqual(fallback, packaged);
    }

    #region The labels of several layers in one picture (step 5)

    private static byte[] RenderTogether(params LayerLabelSet[] sets)
    {
        byte[] pixels = [];

        WpfTestHost.Run(() =>
        {
            var brush = GdiBitmapRenderStrategy.RenderLabels(sets, mapScale: 1.0 / 1000, Width, Height);

            pixels = new byte[Width * Height * 4];

            if (brush?.ImageSource is BitmapSource image)
                new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, Width * 4, 0);
        });

        return pixels;
    }

    private static LayerLabelSet Layer(params Feature<Point>[] features) => new LayerLabelSet([Labels("name")], features);

    /// <summary>Two layers with a label in the same place: the first set is written, the second gives way.</summary>
    [Fact]
    public void LabelsOfTwoLayers_DoNotSitOnOneAnother_AndTheFirstLayerWins()
    {
        var first = Layer(At(200, 100, "name", "Substation"));
        var second = Layer(At(204, 102, "name", "Tower 152"));

        var together = RenderTogether(first, second);

        Assert.True(Painted(together) > 100);
        Assert.Equal(RenderTogether(first), together);
        Assert.NotEqual(RenderTogether(second), together);
    }

    /// <summary>Labels of two layers that are apart are both written.</summary>
    [Fact]
    public void LabelsOfTwoLayers_ThatAreApart_AreBothWritten()
    {
        var first = Layer(At(100, 50, "name", "Substation"));
        var second = Layer(At(300, 150, "name", "Tower 152"));

        Assert.Equal(Painted(RenderTogether(first)) + Painted(RenderTogether(second)), Painted(RenderTogether(first, second)));
    }

    /// <summary>A layer whose labels the map writes elsewhere writes none into its own picture.</summary>
    [Fact]
    public void LeaveLabelsOut_WritesNoLabelIntoTheLayersOwnPicture()
    {
        byte[] pixels = [1];

        WpfTestHost.Run(() =>
        {
            var renderer = new GdiBitmapRenderStrategy([Labels("name")]) { LeaveLabelsOut = true };

            using var bitmap = renderer.AsGdiBitmap([At(200, 100, "name", "Substation")], 1.0 / 1000, Width, Height);

            Assert.NotNull(bitmap);

            var painted = 0;

            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    if (bitmap!.GetPixel(x, y).A > 40)
                        painted++;
                }
            }

            pixels = [(byte)Math.Min(painted, 255)];
        });

        Assert.Equal(0, pixels[0]);
    }

    #endregion

    #region Templates and wrapping (step 6)

    /// <summary>A label of two fields is written, and is wider than the label of one of them.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void ATemplate_WritesItsFieldsAndItsText(Strategy strategy)
    {
        var feature = new Feature<Point>(Geometry<Point>.Create(200, 100), new Dictionary<string, object> { ["number"] = "152", ["line"] = "North" });

        var one = PaintedColumns(Render(strategy, Labels("number"), feature));
        var both = PaintedColumns(Render(strategy, Labels("{number} / {line}"), feature));

        Assert.True(both.Right - both.Left > one.Right - one.Left + 20);
    }

    /// <summary>A long label with a wrap width is narrower and taller than without one.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void AWrapWidth_BreaksALongLabelIntoLines(Strategy strategy)
    {
        var feature = At(200, 100, "name", "North four hundred kilovolt substation");

        var placement = LabelPlacementOptions.CreateFixed(0.5, 0.5);

        var wrapped = LabelPlacementOptions.CreateFixed(0.5, 0.5);

        wrapped.WrapWidth = 120;

        var oneLine = Render(strategy, Labels("name", placement: placement), feature);
        var lines = Render(strategy, Labels("name", placement: wrapped), feature);

        var (left, right) = PaintedColumns(lines);
        var (top, bottom) = PaintedRows(lines);
        var (oneTop, oneBottom) = PaintedRows(oneLine);

        Assert.True(right - left <= 130);
        Assert.True(bottom - top > (oneBottom - oneTop) * 1.8);
    }

    #endregion

    #region Lines and polygons (step 4)

    private static Feature<Point> Named(Geometry<Point> geometry, string value)
        => new(geometry, new Dictionary<string, object> { ["name"] = value });

    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.CreatePointOrLineString(points.Select(p => new Point(p.X, p.Y)).ToList(), 0);

    private static Geometry<Point> Square(double x, double y, double half)
        => Geometry<Point>.CreatePolygon([new Point(x - half, y - half), new Point(x + half, y - half), new Point(x + half, y + half), new Point(x - half, y + half)], 0);

    private static LabelSymbolizer Automatic(Action<LabelPlacementOptions>? change = null)
    {
        var placement = new LabelPlacementOptions();

        change?.Invoke(placement);

        return Labels("name", placement: placement);
    }

    /// <summary>The top and bottom rows of what was painted.</summary>
    private static (int Top, int Bottom) PaintedRows(byte[] pixels)
    {
        var top = int.MaxValue;
        var bottom = int.MinValue;

        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] <= 40)
                continue;

            var y = i / 4 / Width;

            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }

        return (top, bottom);
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void LineLabel_IsTurnedToTheLine(Strategy strategy)
    {
        var line = Named(Line((40, 170), (360, 30)), "Northern line");

        var along = Render(strategy, Automatic(), line);
        var level = Render(strategy, Automatic(p => p.FollowLine = false), line);

        Assert.True(Painted(along) > 100);
        Assert.True(Painted(level) > 100);

        var (alongTop, alongBottom) = PaintedRows(along);
        var (levelTop, levelBottom) = PaintedRows(level);

        // the turned text reaches over many more rows than the level one
        Assert.True(alongBottom - alongTop > 1.8 * (levelBottom - levelTop));
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void LineLabel_SitsAboveTheLine_InItsMiddle(Strategy strategy)
    {
        var pixels = Render(strategy, Automatic(), Named(Line((20, 100), (380, 100)), "Main road"));

        var (_, bottom) = PaintedRows(pixels);
        var (left, right) = PaintedColumns(pixels);

        Assert.True(bottom < 100);
        Assert.InRange((left + right) / 2.0, 194, 206);
    }

    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void LineLabelLongerThanTheLine_IsLeftOut(Strategy strategy)
    {
        Assert.Equal(0, Painted(Render(strategy, Automatic(), Named(Line((180, 100), (210, 100)), "Northern line"))));
    }

    /// <summary>A line stored in two pieces is labelled once, unless repeating is allowed.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void SameTextOnTheNextPiece_IsNotWrittenAgain(Strategy strategy)
    {
        var first = Named(Line((20, 100), (190, 100)), "Main");
        var second = Named(Line((210, 100), (380, 100)), "Main");

        var alone = Render(strategy, Automatic(), first);

        Assert.Equal(alone, Render(strategy, Automatic(), first, second));

        Assert.NotEqual(alone, Render(strategy, Automatic(p => p.LineRepeatDistance = 0), first, second));
    }

    /// <summary>
    /// The vertices' mean of a polygon reaching far out of the picture is out of the picture too,
    /// so it had no label; the label point is now found in its visible part.
    /// </summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void PolygonLargerThanThePicture_IsLabelled(Strategy strategy)
    {
        var polygon = Named(Geometry<Point>.CreatePolygon([new Point(-2000, -50), new Point(300, -50), new Point(300, 250), new Point(-2000, 250)], 0), "Forest");

        Assert.Equal(0, Painted(Render(strategy, Labels("name"), polygon)));

        Assert.True(Painted(Render(strategy, Automatic(), polygon)) > 50);
    }

    /// <summary>Of two polygon labels on one place, the larger polygon's is written, whatever the data order.</summary>
    [Theory]
    [InlineData(Strategy.Gdi)]
    [InlineData(Strategy.DrawingVisual)]
    public void LargerPolygon_WinsTheContestedPlace(Strategy strategy)
    {
        var small = Named(Square(200, 100, 20), "Small");
        var large = Named(Square(200, 100, 90), "Large");

        Assert.Equal(Render(strategy, Automatic(), large), Render(strategy, Automatic(), small, large));

        // a priority attribute decides instead
        small.Attributes["rank"] = 2;
        large.Attributes["rank"] = 1;

        Assert.Equal(Render(strategy, Automatic(), small), Render(strategy, Automatic(p => p.PriorityAttribute = "rank"), small, large));
    }

    #endregion
}
