using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A grid layer drawn the way the map draws it: through the real render strategy, at a scale, into
/// a picture. The engine tests say what a grid is made of; this says that it reaches the screen.
/// </summary>
/// <remarks>
/// When <c>MAPTOR_UI_TEST_SHOTS</c> names a folder the pictures are saved there too, on a light and
/// on a dark ground, for the eye. They show a grid over nothing: no data.
/// </remarks>
[Collection(WpfCollection.Name)]
public class MapGridPictureTest
{
    private const int Width = 1100;

    private const int Height = 700;

    /// <summary>A view of the given width in degrees whose shape is the picture's.</summary>
    private static BoundingBox ViewAround(double longitude, double latitude, double degreesWide)
    {
        var centre = MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude, latitude));

        var west = MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude - degreesWide / 2, latitude));

        var halfWidth = centre.X - west.X;

        var halfHeight = halfWidth * Height / Width;

        return new BoundingBox(centre.X - halfWidth, centre.Y - halfHeight, centre.X + halfWidth, centre.Y + halfHeight);
    }

    private static RenderTargetBitmap? Draw(VectorLayer layer, BoundingBox view)
    {
        var mapScale = ConversionHelper.PixelToMeterFactor / (view.Width / Width);

        return layer.AsRenderTargetBitmap(view, Width, Height, mapScale).GetAwaiter().GetResult();
    }

    private static byte AlphaAt(BitmapSource bitmap, int x, int y)
    {
        var pixel = new byte[4];

        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);

        return pixel[3];
    }

    [Theory]
    [InlineData("geodetic", 8.5, 47.4, 1.2)]
    [InlineData("geodetic-west", -104.6, 39.6, 1.6)]
    [InlineData("utm", 8.5, 47.4, 0.6)]
    [InlineData("utm-seam", 12.0, 47.4, 1.2)]
    [InlineData("utm-zones", 10.0, 48.0, 40.0)]
    [InlineData("mgrs-1km", 8.5, 47.4, 0.12)]
    [InlineData("mgrs-100km", 8.5, 47.4, 5.0)]
    [InlineData("mgrs-zones", 10.0, 48.0, 40.0)]
    [InlineData("mgrs-norway", 5.0, 60.0, 8.0)]
    public void AGridIsDrawnOverTheWholeMap(string name, double longitude, double latitude, double degreesWide)
    {
        WpfTestHost.Run(() =>
        {
            var definition = name.StartsWith("geodetic") ? MapGridDefinition.Geodetic()
                : name.StartsWith("utm") ? MapGridDefinition.Utm()
                : MapGridDefinition.Mgrs();

            var view = ViewAround(longitude, latitude, degreesWide);

            var picture = Draw(MapGridLayers.Create(definition), view);

            Assert.NotNull(picture);

            AssertNothingCoversTheEdges(picture!);

            Assert.True(HasInk(picture!), "nothing was drawn");

            Save(picture, name);
        });
    }

    /// <summary>Several grids at once, their values in the same strips along the edges and nothing laid over the map.</summary>
    [Theory]
    [InlineData("two-grids", 0.6, false)]
    [InlineData("three-grids", 0.6, true)]
    [InlineData("three-grids-1km", 0.12, true)]
    public void SeveralGridsAreDrawnTogether(string name, double degreesWide, bool withUtm)
    {
        WpfTestHost.Run(() =>
        {
            var view = ViewAround(8.5, 47.4, degreesWide);

            var definitions = new List<MapGridDefinition> { MapGridDefinition.Geodetic() };

            if (withUtm)
                definitions.Add(MapGridDefinition.Utm());

            definitions.Add(MapGridDefinition.Mgrs());

            var composer = new MapGridComposer();

            composer.SetGrids(definitions);

            var pictures = definitions.Select(definition => Draw(MapGridLayers.Create(definition, composer: composer), view)).ToList();

            Assert.All(pictures, Assert.NotNull);

            Assert.All(pictures, picture =>
            {
                AssertNothingCoversTheEdges(picture!);

                Assert.True(HasInk(picture!), "nothing was drawn");
            });

            var all = new DrawingVisual();

            using (var context = all.RenderOpen())
            {
                foreach (var picture in pictures)
                {
                    context.DrawImage(picture, new Rect(0, 0, Width, Height));
                }
            }

            var merged = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);

            merged.Render(all);

            Save(merged, name);
        });
    }

    /// <summary>
    /// The map writes its labels with GDI+, all layers in one pass, not with the WPF text the layer
    /// pictures above use. The small zeros of a metric value have to be small there too: they were
    /// not, and on the map every value came out in one size.
    /// </summary>
    [Fact]
    public void OnTheMapsOwnTextPathTheZerosAreSmallToo()
    {
        WpfTestHost.Run(() =>
        {
            var view = ViewAround(8.5, 47.4, 0.6);

            var mapScale = ConversionHelper.PixelToMeterFactor / (view.Width / Width);

            int InkOf(double smallTextScale)
            {
                var layer = MapGridLayers.Create(MapGridDefinition.Utm(), MapGridStyle.Utm with { SmallDigitScale = smallTextScale });

                using var bitmap = layer.AsGdiBitmapAsync(view, Width, Height, mapScale).GetAwaiter().GetResult();

                Assert.NotNull(bitmap);

                if (smallTextScale < 1 && Environment.GetEnvironmentVariable("MAPTOR_UI_TEST_SHOTS") is { Length: > 0 } folder)
                {
                    Directory.CreateDirectory(folder);

                    using var ground = new System.Drawing.Bitmap(Width, Height);

                    using (var graphics = System.Drawing.Graphics.FromImage(ground))
                    {
                        graphics.Clear(System.Drawing.Color.FromArgb(0xE9, 0xEE, 0xE4));
                        graphics.DrawImage(bitmap!, 0, 0);
                    }

                    ground.Save(Path.Combine(folder, "map-grid-utm-gdi-light.png"), System.Drawing.Imaging.ImageFormat.Png);
                }

                // The strip along the bottom, away from the corners: the eastings and nothing else
                // but the ends of their lines.
                var ink = 0;

                for (var x = 80; x < Width - 80; x++)
                {
                    for (var y = Height - 20; y < Height; y++)
                    {
                        if (bitmap!.GetPixel(x, y).A > 60)
                            ink++;
                    }
                }

                return ink;
            }

            var oneSize = InkOf(1.0);
            var twoSizes = InkOf(0.6);

            Assert.True(oneSize > 0);

            Assert.True(twoSizes < oneSize * 0.92, $"{twoSizes} px of ink with small zeros, {oneSize} px without");
        });
    }

    /// <summary>
    /// No band lies over the map along its edges. The corners are where to look: no value is ever
    /// written there and no line of these views passes through them, so a band is all that could be.
    /// </summary>
    private static void AssertNothingCoversTheEdges(BitmapSource picture)
    {
        foreach (var (x, y) in new[] { (2, 2), (Width - 3, 2), (2, Height - 3), (Width - 3, Height - 3) })
        {
            Assert.True(AlphaAt(picture, x, y) < 10, $"something covers the map at {x},{y}");
        }
    }

    private static bool HasInk(BitmapSource picture)
    {
        var pixels = new byte[Width * Height * 4];

        picture.CopyPixels(pixels, Width * 4, 0);

        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] > 100)
                return true;
        }

        return false;
    }

    // a picture for the eye, only when MAPTOR_UI_TEST_SHOTS names a folder
    private static void Save(BitmapSource picture, string name)
    {
        if (Environment.GetEnvironmentVariable("MAPTOR_UI_TEST_SHOTS") is not { Length: > 0 } folder)
            return;

        Directory.CreateDirectory(folder);

        foreach (var (ground, colour) in new[] { ("light", Color.FromRgb(0xE9, 0xEE, 0xE4)), ("dark", Color.FromRgb(0x24, 0x30, 0x2A)) })
        {
            var visual = new DrawingVisual();

            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(colour), null, new Rect(0, 0, Width, Height));
                context.DrawImage(picture, new Rect(0, 0, Width, Height));
            }

            var target = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);

            target.Render(visual);

            var encoder = new PngBitmapEncoder();

            encoder.Frames.Add(BitmapFrame.Create(target));

            using var stream = File.Create(Path.Combine(folder, $"map-grid-{name}-{ground}.png"));

            encoder.Save(stream);
        }
    }
}
