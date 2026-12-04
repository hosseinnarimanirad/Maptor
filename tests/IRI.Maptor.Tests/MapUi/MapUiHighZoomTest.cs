using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Shapes;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;
using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// Deep zoom levels (22 to 24): what the map draws from layers and what it places as markers must agree to the
/// pixel, through wheel zooms and pans. They did not: the layer pictures were drawn tens of pixels off.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiHighZoomTest
{
    private static readonly System.Windows.Media.Color LineColor = System.Windows.Media.Colors.Red;

    /// <summary>The pixels of the map as it is drawn now, and the pixels per unit of the screen.</summary>
    private static (byte[] Pixels, int Width, int Height, double Dpi) Capture(MapUiHost host)
    {
        host.Pump(250);

        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(host.Map).DpiScaleX;

        var width = (int)Math.Ceiling(host.Map.ActualWidth * dpi);
        var height = (int)Math.Ceiling(host.Map.ActualHeight * dpi);

        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96 * dpi, 96 * dpi, System.Windows.Media.PixelFormats.Pbgra32);

        bitmap.Render(host.Map);

        var pixels = new byte[width * height * 4];

        bitmap.CopyPixels(pixels, width * 4, 0);

        return (pixels, width, height, dpi);
    }

    /// <summary>
    /// How far, in pixels, the red line is drawn from where it should cross the column of <paramref name="at"/>:
    /// the nearest red pixel of that column. Null when the column is not in the picture.
    /// </summary>
    private static double? LineError((byte[] Pixels, int Width, int Height, double Dpi) picture, WpfPoint at)
    {
        var x = (int)Math.Round(at.X * picture.Dpi);
        var expected = at.Y * picture.Dpi;

        if (x < 2 || x >= picture.Width - 2 || expected < 2 || expected >= picture.Height - 2)
            return null;

        double? best = null;

        for (int y = 0; y < picture.Height; y++)
        {
            var i = (y * picture.Width + x) * 4;

            // red on nothing: alpha, a strong red, little green and blue
            if (picture.Pixels[i + 3] > 120 && picture.Pixels[i + 2] > 150 && picture.Pixels[i + 1] < 90 && picture.Pixels[i] < 90)
            {
                var distance = Math.Abs(y - expected);

                if (best is null || distance < best)
                    best = distance;
            }
        }

        return (best ?? double.MaxValue) / picture.Dpi;
    }

    private static WpfPoint Between(WpfPoint a, WpfPoint b, double fraction) => new(a.X + (b.X - a.X) * fraction, a.Y + (b.Y - a.Y) * fraction);

    /// <summary>
    /// The scenario it was found with: a line of three points drawn at level 21, its middle point taken as the
    /// first point of a new line at level 22, then wheel zooms to 24 with pans. The first line must be drawn
    /// where its points are, and the placed point must stay on the corner.
    /// </summary>
    [Fact]
    public void AtDeepZoomLevels_TheLayerPicture_AndThePlacedPoint_Agree()
    {
        if (!MapUiHost.IsEnabled)
            return;

        MapUiHost.Run(host =>
        {
            host.Map.ZoomAndCenterToGoogleZoomLevel(21, new Point(12958347.3, 4853211.7), null, false);

            host.Pump(800);

            var a = new WpfPoint(250, 420);
            var b = new WpfPoint(450, 300);
            var c = new WpfPoint(609, 480);

            var drawing = host.ViewModel.GetDrawingAsync(DrawMode.Polyline);

            host.Pump(300);

            host.Click(a); host.Click(b); host.Click(c); host.Click(c);

            var line = host.Await(drawing, "the line was not finished").Result;

            host.ViewModel.AddDrawingItem(line, "first", VisualParameters.GetStroke(LineColor, 2));

            var mapA = Copy(line.Points[0]); var corner = Copy(line.Points[1]); var mapC = Copy(line.Points[2]);

            host.Pump(500);

            var checkedTimes = 0;

            void Check(string when)
            {
                var picture = Capture(host);

                var onA = host.OnMap(mapA); var onCorner = host.OnMap(corner); var onC = host.OnMap(mapC);

                // each side of the line, near the corner and further along it
                foreach (var at in new[] { Between(onCorner, onA, 0.05), Between(onCorner, onA, 0.4), Between(onCorner, onC, 0.05), Between(onCorner, onC, 0.4) })
                {
                    if (LineError(picture, at) is not { } error)
                        continue;

                    checkedTimes++;

                    Assert.True(error <= 2, $"{when}: the line is drawn {error:0.0} px from where it is, at ({at.X:0}, {at.Y:0})");
                }
            }

            host.MoveTo(b);

            Check("level 21");

            host.TurnWheel(true);

            Assert.Equal(22, host.Map.NearestGoogleZoomLevel);

            Check("level 22");

            // the corner as the first point of a new line
            var second = host.ViewModel.GetDrawingAsync(DrawMode.Polyline);

            host.Pump(300);

            host.Click(host.OnMap(corner));

            host.MoveTo(new WpfPoint(host.OnMap(corner).X + 90, host.OnMap(corner).Y - 140));

            Check("level 22, a point placed");

            for (int i = 0; i < 2; i++)
            {
                host.TurnWheel(true);

                Assert.Equal(23 + i, host.Map.NearestGoogleZoomLevel);

                Check($"level {23 + i}");

                host.Drag(new WpfPoint(300, 520), new WpfPoint(300 + 23 - 9 * i, 520 - 31 + 7 * i), steps: 6);

                host.Pump(600);

                Check($"level {23 + i}, panned");

                // with the wheel held down too
                host.MoveTo(new WpfPoint(700, 500));
                host.WheelDown();
                host.MoveTo(new WpfPoint(690, 520));
                host.MoveTo(new WpfPoint(672, 541));
                host.WheelUp();

                host.Pump(600);

                Check($"level {23 + i}, panned with the wheel");
            }

            for (int i = 0; i < 3; i++)
            {
                host.TurnWheel(false);

                Check($"zoomed out {i + 1} times");
            }

            Assert.True(checkedTimes >= 20, $"the line was looked at {checkedTimes} times only");

            // the placed point is still the corner
            var at = host.OnMap(corner);

            host.Click(new WpfPoint(at.X + 120, at.Y - 60));

            var end = host.ToMap(new WpfPoint(at.X + 120, at.Y - 60));

            host.Click(new WpfPoint(at.X + 120, at.Y - 60));

            var drawn = host.Await(second, "the second line was not finished").Result;

            Assert.Equal(2, drawn.Points.Count);

            var tolerance = host.MapLength(1.5);

            Assert.True(Math.Abs(drawn.Points[0].X - corner.X) <= tolerance && Math.Abs(drawn.Points[0].Y - corner.Y) <= tolerance, "the first point is not the corner");
            Assert.True(Math.Abs(drawn.Points[1].X - end.X) <= tolerance && Math.Abs(drawn.Points[1].Y - end.Y) <= tolerance, "the second point is not under the pointer");
        }, s => { s.Snapping_ShowGuides = false; s.Snapping_ShowCursorBox = false; s.MaxGoogleZoomLevel = 25; s.ZoomStepsPerGoogleLevel = 1; });
    }

    private static Point Copy(Point point) => new(point.X, point.Y);
}
