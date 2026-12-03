using System;
using System.IO;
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
    public void AGridIsDrawnWithItsCollar(string name, double longitude, double latitude, double degreesWide)
    {
        WpfTestHost.Run(() =>
        {
            var definition = name.StartsWith("geodetic") ? MapGridDefinition.Geodetic()
                : name.StartsWith("utm") ? MapGridDefinition.Utm()
                : MapGridDefinition.Mgrs();

            var view = ViewAround(longitude, latitude, degreesWide);

            var picture = Draw(MapGridLayers.Create(definition), view);

            Assert.NotNull(picture);

            // The band along the bottom and up the left is there, and the middle of the map is not
            // covered by it.
            Assert.True(AlphaAt(picture!, Width / 2, Height - 4) > 100, "no band along the bottom");
            Assert.True(AlphaAt(picture, 4, Height / 2) > 100, "no band up the left");

            Save(picture, name);
        });
    }

    /// <summary>Two grids at once: two rings, one inside the other.</summary>
    [Fact]
    public void TwoGridsAreDrawnInTwoRings()
    {
        WpfTestHost.Run(() =>
        {
            var view = ViewAround(8.5, 47.4, 0.6);

            var outer = MapGridDefinition.Geodetic();
            var inner = MapGridDefinition.Mgrs();

            outer.LabelTierCount = inner.LabelTierCount = 2;
            inner.LabelTier = 1;

            var first = Draw(MapGridLayers.Create(outer), view);
            var second = Draw(MapGridLayers.Create(inner), view);

            Assert.NotNull(first);
            Assert.NotNull(second);

            var options = MapGridOptions.Default;

            // Each grid's band is in its own ring along the bottom and nowhere in the other's.
            var outerRow = Height - (int)(options.BandDepth / 2);
            var innerRow = Height - (int)(options.BandDepth * 1.5);

            Assert.True(AlphaAt(first!, Width / 2, outerRow) > 100);
            Assert.True(AlphaAt(second!, Width / 2, innerRow) > 100);

            var both = new DrawingVisual();

            using (var context = both.RenderOpen())
            {
                context.DrawImage(first, new Rect(0, 0, Width, Height));
                context.DrawImage(second, new Rect(0, 0, Width, Height));
            }

            var merged = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);

            merged.Render(both);

            Save(merged, "two-grids");
        });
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
