using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The scale bar: the numbers on its ruler (<see cref="ScalebarHelper.GetTickLabels"/>) and the
/// <see cref="Scalebar"/> control in a real (off-screen) window.
/// </summary>
[Collection(WpfCollection.Name)]
public class ScalebarTest
{
    [Theory]
    [InlineData(0.1, "0.05", "0.1 m")]
    [InlineData(0.5, "0.25", "0.5 m")]
    [InlineData(5, "2.5", "5 m")]
    [InlineData(500, "250", "500 m")]
    [InlineData(1_000, "0.5", "1 km")]
    [InlineData(5_000, "2.5", "5 km")]
    [InlineData(5_000_000, "2,500", "5,000 km")]
    [InlineData(20_000_000, "10,000", "20,000 km")]
    public void TickLabels_ShareTheUnitOfTheEnd(double groundLength, string middle, string end)
    {
        ScalebarHelper.GetTickLabels(groundLength, out var actualMiddle, out var actualEnd);

        Assert.Equal(middle, actualMiddle);
        Assert.Equal(end, actualEnd);
        Assert.Equal(end, ScalebarHelper.GetGroundLengthLabel(groundLength));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Control_DrawsARoundLength_AndHidesWithoutAScale(bool isGoogleStyle)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            var scalebar = new Scalebar
            {
                IsGoogleStyle = isGoogleStyle,
                ShowScaleValue = true,
                ShowZoomLevel = true,
                ShowOptionsButton = true,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8),
            };

            var window = new Window
            {
                Content = scalebar,
                Width = 480,
                Height = 120,
                Left = -10_000,
                Top = -10_000,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                Background = Brushes.Gainsboro,
            };

            try
            {
                window.Show();

                // nothing to show yet, and the zoom level was asked for but never given
                Assert.False(scalebar.HasScale);
                Assert.False(scalebar.IsZoomLevelShown);

                scalebar.CurrentScale = 1.0 / 25_000;
                scalebar.ZoomLevel = 14;
                window.UpdateLayout();

                Assert.True(scalebar.HasScale);
                Assert.True(scalebar.IsZoomLevelShown);
                Assert.Equal("1:25,000", scalebar.CurrentScaleText);
                Assert.Equal("14", scalebar.ZoomLevelText);
                Assert.Equal("0", scalebar.StartLabel);
                Assert.EndsWith(" km", scalebar.GroundLength);
                Assert.InRange(scalebar.ScaleBarLength, 100, 250);
                Assert.True(scalebar.ActualWidth > scalebar.ScaleBarLength);

                SaveShot(window, $"scalebar-{(isGoogleStyle ? "line" : "alternating")}.png");

                // a scale that cannot be drawn hides the bar instead of leaving the last one
                scalebar.CurrentScale = double.NaN;

                Assert.False(scalebar.HasScale);
            }
            finally
            {
                window.Close();
            }
        });
    }

    // a picture for the eye, only when MAPTOR_UI_TEST_SHOTS names a folder
    private static void SaveShot(Window window, string fileName)
    {
        var folder = Environment.GetEnvironmentVariable("MAPTOR_UI_TEST_SHOTS");

        if (string.IsNullOrWhiteSpace(folder))
            return;

        Directory.CreateDirectory(folder);

        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(window);

        // twice the size, so the hairlines can be judged
        var bitmap = new RenderTargetBitmap(
            (int)(window.ActualWidth * dpi.DpiScaleX * 2), (int)(window.ActualHeight * dpi.DpiScaleY * 2),
            96 * dpi.DpiScaleX * 2, 96 * dpi.DpiScaleY * 2, PixelFormats.Pbgra32);

        var visual = new DrawingVisual();

        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.Gainsboro, null, new Rect(0, 0, window.ActualWidth, window.ActualHeight));
            context.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null,
                new Rect(content.Margin.Left, content.Margin.Top, content.ActualWidth, content.ActualHeight));
        }

        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var stream = File.Create(Path.Combine(folder, fileName));
        encoder.Save(stream);
    }
}
