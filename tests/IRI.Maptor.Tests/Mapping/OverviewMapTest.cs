using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What the overview map shows for a main map extent: its level, its extent and the rectangle of the main view.
/// The picture itself (tiles, the plate) is looked at in the running application.
/// </summary>
public class OverviewMapTest
{
    private const double Width = 218;
    private const double Height = 158;

    private const double World = 2 * 20037508.342789244;

    /// <summary>A main map of the given size in pixels at a tile level, centred on a lon/lat.</summary>
    private static BoundingBox MainView(double longitude, double latitude, int level, double widthPixels = 1600, double heightPixels = 900)
    {
        var centre = MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude, latitude));

        var pixel = OverviewMapLayout.PixelSizeAt(level);

        return new BoundingBox(
            centre.X - widthPixels * pixel / 2, centre.Y - heightPixels * pixel / 2,
            centre.X + widthPixels * pixel / 2, centre.Y + heightPixels * pixel / 2);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(15)]
    [InlineData(19)]
    public void TheMainView_TakesAModestShareOfTheOverview_AtEveryZoom(int mainLevel)
    {
        var layout = OverviewMapLayout.Create(MainView(8.5, 47.4, mainLevel), Width, Height)!;

        Assert.True(layout.ShowsView);
        Assert.True(layout.ZoomLevel < mainLevel);

        var share = System.Math.Max(layout.ViewWidth / Width, layout.ViewHeight / Height);

        // never more than the limit, and never so small that a level deeper would still have fitted
        Assert.InRange(share, OverviewMapLayout.MaxViewShare / 2, OverviewMapLayout.MaxViewShare);
    }

    [Fact]
    public void TheOverview_IsCentredOnTheMainView_AndTheRectangleIsWhereTheViewIs()
    {
        var main = MainView(-74, 40.7, 14);

        var layout = OverviewMapLayout.Create(main, Width, Height)!;

        Assert.Equal(main.Center.X, layout.Extent.Center.X, 3);
        Assert.Equal(main.Center.Y, layout.Extent.Center.Y, 3);

        // the rectangle sits in the middle
        Assert.Equal(Width / 2, layout.ViewLeft + layout.ViewWidth / 2, 6);
        Assert.Equal(Height / 2, layout.ViewTop + layout.ViewHeight / 2, 6);

        // and its corners are the main view's corners
        var topLeft = layout.ToMap(layout.ViewLeft, layout.ViewTop);
        var bottomRight = layout.ToMap(layout.ViewLeft + layout.ViewWidth, layout.ViewTop + layout.ViewHeight);

        Assert.Equal(main.XMin, topLeft.X, 3);
        Assert.Equal(main.YMax, topLeft.Y, 3);
        Assert.Equal(main.XMax, bottomRight.X, 3);
        Assert.Equal(main.YMin, bottomRight.Y, 3);
    }

    [Fact]
    public void TheOverview_ShowsWholePixelsOfItsLevel()
    {
        var layout = OverviewMapLayout.Create(MainView(116.4, 39.9, 13), Width, Height)!;

        var pixel = OverviewMapLayout.PixelSizeAt(layout.ZoomLevel);

        Assert.Equal(Width * pixel, layout.Extent.Width, 6);
        Assert.Equal(Height * pixel, layout.Extent.Height, 6);
    }

    [Fact]
    public void AMainMapShowingTheWorld_HasNoRectangle_AndTheOverviewStopsAtItsFirstLevel()
    {
        var layout = OverviewMapLayout.Create(MainView(0, 0, 2), Width, Height)!;

        Assert.Equal(OverviewMapLayout.MinZoomLevel, layout.ZoomLevel);
        Assert.False(layout.ShowsView);
    }

    [Fact]
    public void TheOverview_DoesNotLeaveTheWorld()
    {
        // far north, zoomed out: centred on the view the overview would show what lies beyond the top of the world
        var main = MainView(10, 84, 4, widthPixels: 300, heightPixels: 200);

        var layout = OverviewMapLayout.Create(main, Width, Height)!;

        Assert.True(layout.Extent.YMax <= World / 2 + 1e-6);
        Assert.True(layout.Extent.XMin >= -World / 2 - 1e-6);

        // the rectangle is still where the view is, now off the middle
        Assert.Equal(main.YMax, layout.ToMap(layout.ViewLeft, layout.ViewTop).Y, 3);
    }

    [Fact]
    public void NoExtent_OrNoSize_GivesNoLayout()
    {
        Assert.Null(OverviewMapLayout.Create(BoundingBox.NaN, Width, Height));
        Assert.Null(OverviewMapLayout.Create(MainView(0, 0, 10), 0, Height));
        Assert.Null(OverviewMapLayout.Create(new BoundingBox(5, 5, 5, 5), Width, Height));
    }

    [Fact]
    public void CentringAtAPixel_AsksForThePointUnderIt_AndKeepsToTheOverview()
    {
        var viewModel = new OverviewMapViewModel();

        Point? asked = null;
        viewModel.CentreRequested += point => asked = point;

        // no layout yet: nothing to ask for
        viewModel.CentreMainMapAt(10, 10);
        Assert.Null(asked);

        var main = MainView(8.5, 47.4, 12);
        viewModel.Update(main);

        var layout = viewModel.Layout!;

        // the middle of the rectangle is where the main map already is
        viewModel.CentreMainMapAt(layout.ViewLeft + layout.ViewWidth / 2, layout.ViewTop + layout.ViewHeight / 2);

        Assert.Equal(main.Center.X, asked!.X, 3);
        Assert.Equal(main.Center.Y, asked.Y, 3);

        // the top left pixel is the overview's top left corner
        viewModel.CentreMainMapAt(0, 0);

        Assert.Equal(layout.Extent.XMin, asked!.X, 3);
        Assert.Equal(layout.Extent.YMax, asked.Y, 3);

        // beyond the overview: the nearest point on its edge
        viewModel.CentreMainMapAt(-500, 5000);

        Assert.Equal(layout.Extent.XMin, asked!.X, 3);
        Assert.Equal(layout.Extent.YMin, asked.Y, 3);
    }

    [Fact]
    public void TheViewModel_FollowsTheExtentAndTheSize()
    {
        var viewModel = new OverviewMapViewModel();

        var changes = 0;
        viewModel.Changed += () => changes++;

        Assert.Null(viewModel.Layout);
        Assert.Null(viewModel.Provider);

        viewModel.Update(MainView(8.5, 47.4, 12));

        var first = viewModel.Layout!;
        Assert.Equal(1, changes);

        // twice the plate: the same view fits one level deeper
        viewModel.SetSize(OverviewMapViewModel.DefaultWidth * 2, OverviewMapViewModel.DefaultHeight * 2);

        Assert.Equal(2, changes);
        Assert.Equal(first.ZoomLevel + 1, viewModel.Layout!.ZoomLevel);

        // the same size again is not a change
        viewModel.SetSize(OverviewMapViewModel.DefaultWidth * 2, OverviewMapViewModel.DefaultHeight * 2);

        Assert.Equal(2, changes);
    }
}
