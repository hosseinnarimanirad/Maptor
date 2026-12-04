using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A rectangle of the map is drawn where the map shows it, to the pixel, at every zoom level. WPF draws with
/// single precision numbers, so a shape given by its map coordinates lands pixels off from zoom level 18 and
/// tens of pixels off above 22: <see cref="MapPlacement"/> is what keeps the numbers small.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapPlacementTest
{
    private const double CentreX = 450, CentreY = 300;

    private const double MapX = 12958347.3, MapY = 4853211.7;

    /// <summary>The pan of a map (pan, then zoom about the centre, y up) that shows a map point at a screen point.</summary>
    private static void Show(TranslateTransform pan, ScaleTransform zoom, double mapX, double mapY, double screenX, double screenY)
    {
        pan.X = (screenX - CentreX) / zoom.ScaleX + CentreX - mapX;
        pan.Y = (screenY - CentreY) / zoom.ScaleY + CentreY - mapY;
    }

    private static (int Left, int Top, int Width, int Height) Draw(Geometry geometry)
    {
        var canvas = new Canvas { Width = 900, Height = 600, Background = Brushes.White };

        canvas.Children.Add(new Path { Data = geometry, Fill = Brushes.Red });

        canvas.Measure(new Size(900, 600));
        canvas.Arrange(new Rect(0, 0, 900, 600));

        var bitmap = new RenderTargetBitmap(900, 600, 96, 96, PixelFormats.Pbgra32);

        bitmap.Render(canvas);

        var pixels = new byte[900 * 600 * 4];

        bitmap.CopyPixels(pixels, 900 * 4, 0);

        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;

        for (int y = 0; y < 600; y++)
        {
            for (int x = 0; x < 900; x++)
            {
                var i = (y * 900 + x) * 4;

                if (pixels[i + 2] > 200 && pixels[i + 1] < 80)
                {
                    left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y);
                }
            }
        }

        return (left, top, right - left + 1, bottom - top + 1);
    }

    private static (TranslateTransform Pan, ScaleTransform Zoom) CreateView(int level)
    {
        var scale = 256 * Math.Pow(2, level) / 40075016.6855784;

        var zoom = new ScaleTransform(scale, -scale, CentreX, CentreY);

        return (new TranslateTransform(), zoom);
    }

    private static BoundingBox SquareOf100Pixels(double mapX, double mapY, ScaleTransform zoom)
    {
        var size = 100 / zoom.ScaleX;

        return new BoundingBox(mapX, mapY - size, mapX + size, mapY);
    }

    private static void AssertAt(int left, int top, (int Left, int Top, int Width, int Height) drawn, string when)
    {
        Assert.True(
            Math.Abs(drawn.Left - left) <= 1 && Math.Abs(drawn.Top - top) <= 1 && Math.Abs(drawn.Width - 100) <= 1 && Math.Abs(drawn.Height - 100) <= 1,
            $"{when}: drawn at ({drawn.Left}, {drawn.Top}) {drawn.Width} x {drawn.Height}, expected at ({left}, {top}) 100 x 100");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(18)]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(25)]
    public void ARectangleOfTheMap_IsDrawnWhereTheMapShowsIt(int level)
    {
        WpfTestHost.Run(() =>
        {
            foreach (var shift in new[] { 0.0, 0.137, 1.731, 7.3 })
            {
                var (pan, zoom) = CreateView(level);

                var placement = new MapPlacement(pan, zoom);

                var mapX = MapX + shift; var mapY = MapY + shift * 0.7;

                Show(pan, zoom, mapX, mapY, 300, 200);

                var geometry = placement.Place(SquareOf100Pixels(mapX, mapY, zoom));

                AssertAt(300, 200, Draw(geometry), $"level {level}, shift {shift}");

                // a pan of the map takes it along
                pan.X += 37 / zoom.ScaleX;
                pan.Y += 23 / zoom.ScaleY;

                AssertAt(337, 223, Draw(geometry), $"level {level}, shift {shift}, panned");
            }
        });
    }

    /// <summary>
    /// The origin moves when the view has gone far from it. What was placed before stays where the map shows it.
    /// </summary>
    [Fact]
    public void WhatWasPlaced_StaysInPlace_WhenTheOriginMoves()
    {
        WpfTestHost.Run(() =>
        {
            var (pan, zoom) = CreateView(23);

            var placement = new MapPlacement(pan, zoom);

            // the view is 50 km away when the square is placed
            Show(pan, zoom, MapX - 50_000, MapY + 50_000, 300, 200);

            var before = placement.Origin;

            var geometry = placement.Place(SquareOf100Pixels(MapX, MapY, zoom));

            Show(pan, zoom, MapX, MapY, 300, 200);

            Assert.True(Math.Abs(placement.Origin.X - before.X) > 40_000, "the origin did not move");

            AssertAt(300, 200, Draw(geometry), "after the origin moved");
        });
    }

    /// <summary>A zoom keeps what was placed where the map shows it.</summary>
    [Fact]
    public void WhatWasPlaced_FollowsAZoom()
    {
        WpfTestHost.Run(() =>
        {
            var (pan, zoom) = CreateView(22);

            var placement = new MapPlacement(pan, zoom);

            Show(pan, zoom, MapX, MapY, 300, 200);

            // 50 px at level 22 is 100 px at level 23
            var size = 50 / zoom.ScaleX;

            var geometry = placement.Place(new BoundingBox(MapX, MapY - size, MapX + size, MapY));

            zoom.ScaleX *= 2;
            zoom.ScaleY *= 2;

            Show(pan, zoom, MapX, MapY, 420, 260);

            AssertAt(420, 260, Draw(geometry), "after the zoom");
        });
    }

    /// <summary>
    /// A half level is shown as the level above it, so each level is shown for as many wheel steps as any other
    /// (rounding to even gave 22 for 21.5, 22 and 22.5, and 23 for 23 alone).
    /// </summary>
    [Theory]
    [InlineData(21.0, 21)]
    [InlineData(21.5, 22)]
    [InlineData(22.0, 22)]
    [InlineData(22.49, 22)]
    [InlineData(22.5, 23)]
    [InlineData(23.0, 23)]
    [InlineData(23.5, 24)]
    [InlineData(24.0, 24)]
    public void AHalfZoomLevel_IsShownAsTheLevelAbove(double level, int shown)
    {
        Assert.Equal(shown, WebMercatorUtility.GetZoomLevel(WebMercatorUtility.GetMapScaleAtFractionalLevel(level)));
    }
}
