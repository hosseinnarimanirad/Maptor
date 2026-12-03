using System.Collections.Generic;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Blazor.Rendering;

namespace IRI.Maptor.Tests.Blazor;

public class VectorHitTesterTest
{
    private const int WebMercatorSrid = 3857;

    private static MapViewport CreateViewport()
    {
        var viewport = new MapViewport(centerLongitude: 2.35, centerLatitude: 48.85, zoomLevel: 12);

        viewport.Resize(800, 600);

        return viewport;
    }

    /// <summary>A layer with one point feature drawn at the given screen position.</summary>
    private static MapVectorLayer PointLayerAt(MapViewport viewport, string id, double screenX, double screenY, int drawOrder = 0, bool isVisible = true)
    {
        var position = viewport.ScreenToWebMercator(screenX, screenY);

        var feature = new Feature<Point>(Geometry<Point>.Create(position.X, position.Y, WebMercatorSrid));

        return new MapVectorLayer
        {
            Id = id,
            Title = id,
            IsVisible = isVisible,
            DrawOrder = drawOrder,
            Features = FeatureSet<Point>.Create(id, new List<Feature<Point>> { feature }),
        };
    }

    [Fact]
    public void Click_OnAPoint_FindsItsFeature()
    {
        var viewport = CreateViewport();
        var layer = PointLayerAt(viewport, "towers", 300, 200);

        var hit = VectorHitTester.HitTest([layer], viewport, 302, 199);

        Assert.NotNull(hit);
        Assert.Equal("towers", hit.LayerId);
        Assert.Same(layer.FeatureList[0], hit.Feature);
    }

    [Fact]
    public void Click_AwayFromEverything_FindsNothing()
    {
        var viewport = CreateViewport();
        var layer = PointLayerAt(viewport, "towers", 300, 200);

        Assert.Null(VectorHitTester.HitTest([layer], viewport, 360, 200));
    }

    [Fact]
    public void Click_OnAHiddenLayer_FindsNothing()
    {
        var viewport = CreateViewport();
        var layer = PointLayerAt(viewport, "towers", 300, 200, isVisible: false);

        Assert.Null(VectorHitTester.HitTest([layer], viewport, 300, 200));
    }

    [Fact]
    public void Click_OnTwoLayers_FindsTheOneDrawnOnTop()
    {
        var viewport = CreateViewport();

        var below = PointLayerAt(viewport, "below", 300, 200, drawOrder: 1);
        var above = PointLayerAt(viewport, "above", 300, 200, drawOrder: 2);

        var hit = VectorHitTester.HitTest([above, below], viewport, 300, 200);

        Assert.Equal("above", hit?.LayerId);
    }

    [Fact]
    public void Click_InsideAPolygon_FindsIt()
    {
        var viewport = CreateViewport();

        var a = viewport.ScreenToWebMercator(100, 100);
        var b = viewport.ScreenToWebMercator(300, 100);
        var c = viewport.ScreenToWebMercator(300, 300);
        var d = viewport.ScreenToWebMercator(100, 300);

        var polygon = Geometry<Point>.CreatePolygon(new List<Point> { a, b, c, d }, WebMercatorSrid);

        var layer = new MapVectorLayer
        {
            Id = "areas",
            Title = "areas",
            IsVisible = true,
            Features = FeatureSet<Point>.Create("areas", new List<Feature<Point>> { new(polygon) }),
        };

        Assert.NotNull(VectorHitTester.HitTest([layer], viewport, 200, 200));
        Assert.Null(VectorHitTester.HitTest([layer], viewport, 400, 200));
    }
}
