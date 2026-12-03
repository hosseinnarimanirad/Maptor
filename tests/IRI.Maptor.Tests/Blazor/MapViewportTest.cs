using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Blazor.Rendering;

namespace IRI.Maptor.Tests.Blazor;

public class MapViewportTest
{
    private static MapViewport CreateViewport(int zoomLevel = 10)
    {
        // Paris, so the test reads the same anywhere.
        var viewport = new MapViewport(centerLongitude: 2.35, centerLatitude: 48.85, zoomLevel);

        viewport.Resize(800, 600);

        return viewport;
    }

    [Fact]
    public void ScreenAndMapPositions_RoundTrip()
    {
        var viewport = CreateViewport();

        var map = viewport.ScreenToWebMercator(123, 456);
        var (x, y) = viewport.WebMercatorToScreen(map);

        Assert.Equal(123, x, 6);
        Assert.Equal(456, y, 6);
    }

    [Fact]
    public void PanByPixels_MovesTheMapUnderThePointerByTheSameAmount()
    {
        var viewport = CreateViewport();

        var grabbed = viewport.ScreenToWebMercator(100, 100);

        viewport.PanByPixels(50, 20);

        var (x, y) = viewport.WebMercatorToScreen(grabbed);

        Assert.Equal(150, x, 6);
        Assert.Equal(120, y, 6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ZoomAtScreenPoint_KeepsThePointUnderThePointerInPlace(int levelDelta)
    {
        var viewport = CreateViewport(zoomLevel: 10);

        var pivot = viewport.ScreenToWebMercator(200, 150);

        viewport.ZoomAtScreenPoint(levelDelta, 200, 150);

        var (x, y) = viewport.WebMercatorToScreen(pivot);

        Assert.Equal(10 + levelDelta, viewport.ZoomLevel);
        Assert.Equal(200, x, 6);
        Assert.Equal(150, y, 6);
    }

    [Fact]
    public void ZoomAtScreenPoint_StopsAtTheDeepestLevel()
    {
        var viewport = CreateViewport(zoomLevel: 18);

        for (var i = 0; i < 5; i++)
            viewport.ZoomAtScreenPoint(1, 400, 300);

        Assert.Equal(19, viewport.ZoomLevel);
    }

    [Fact]
    public void VisibleExtent_WithMargin_IsWiderByThatManyPixelsOnEachSide()
    {
        var viewport = CreateViewport();

        var exact = viewport.GetVisibleWebMercatorExtent();
        var widened = viewport.GetVisibleWebMercatorExtent(marginPixels: 100);

        var margin = 100 * viewport.MapUnitsPerPixel;

        Assert.Equal(exact.XMin - margin, widened.XMin, 6);
        Assert.Equal(exact.XMax + margin, widened.XMax, 6);
        Assert.Equal(exact.YMin - margin, widened.YMin, 6);
        Assert.Equal(exact.YMax + margin, widened.YMax, 6);
    }

    [Fact]
    public void ZoomToExtent_OfNothing_DoesNotMoveTheMap()
    {
        var viewport = CreateViewport();

        var before = viewport.ScreenToWebMercator(400, 300);

        Assert.False(viewport.ZoomToExtent(BoundingBox.NaN));

        var after = viewport.ScreenToWebMercator(400, 300);

        Assert.Equal(before.X, after.X, 6);
        Assert.Equal(before.Y, after.Y, 6);
        Assert.Equal(10, viewport.ZoomLevel);
    }

    [Fact]
    public void ZoomToExtent_OfOnePoint_CentresOnItAtAFixedLevel()
    {
        var viewport = CreateViewport();

        var target = viewport.ScreenToWebMercator(700, 80);

        Assert.True(viewport.ZoomToExtent(new BoundingBox(target.X, target.Y, target.X, target.Y)));

        var (x, y) = viewport.WebMercatorToScreen(target);

        Assert.Equal(16, viewport.ZoomLevel);
        Assert.Equal(400, x, 6);
        Assert.Equal(300, y, 6);
    }

    [Fact]
    public void ZoomToExtent_FitsTheWholeExtentOnScreen()
    {
        var viewport = CreateViewport();

        var corner1 = viewport.ScreenToWebMercator(-2000, -1500);
        var corner2 = viewport.ScreenToWebMercator(3000, 2500);

        var extent = new BoundingBox(corner1.X, corner2.Y, corner2.X, corner1.Y);

        Assert.True(viewport.ZoomToExtent(extent));

        var (left, top) = viewport.WebMercatorToScreen(new Point(extent.XMin, extent.YMax));
        var (right, bottom) = viewport.WebMercatorToScreen(new Point(extent.XMax, extent.YMin));

        Assert.InRange(left, 0, 800);
        Assert.InRange(right, 0, 800);
        Assert.InRange(top, 0, 600);
        Assert.InRange(bottom, 0, 600);
    }
}
