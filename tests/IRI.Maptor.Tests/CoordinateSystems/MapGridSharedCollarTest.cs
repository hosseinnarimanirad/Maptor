using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Xunit;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// Several grids on one map write in one collar: laid out together, they stop at the same line,
/// keep clear of each other's values, and the collar is there once.
/// </summary>
public class MapGridSharedCollarTest
{
    #region Helpers

    /// <summary>The layout with a band drawn along the edges, which is not the default.</summary>
    private static readonly MapGridOptions Banded = new MapGridOptions { ShowBand = true, TurnSideValues = false };

    private const double WidthInPixels = 1200;

    private static BoundingBox Around(double longitude, double latitude, double degrees)
        => new BoundingBox(longitude - degrees / 2, latitude - degrees / 2, longitude + degrees / 2, latitude + degrees / 2)
            .Transform(MapProjects.GeodeticWgs84ToWebMercator);

    private static double PixelSize(BoundingBox extent) => extent.Width / WidthInPixels;

    private static bool IsInside(BoundingBox box, Point point, double tolerance)
        => point.X >= box.XMin - tolerance && point.X <= box.XMax + tolerance
        && point.Y >= box.YMin - tolerance && point.Y <= box.YMax + tolerance;

    private static IEnumerable<MapGridLine> DrawnLines(MapGrid grid) => grid.Lines.Where(l => l.Kind != MapGridLineKind.Tick);

    private static string Describe(MapGridLabel label) => $"{label.Side}|{label.Text}|{label.Position.X:F3}|{label.Position.Y:F3}";

    private static MapGridDefinition[] ThreeGrids()
        => new[] { MapGridDefinition.Geodetic(), MapGridDefinition.Utm(), MapGridDefinition.Mgrs() };

    #endregion

    /// <summary>
    /// One collar for every grid: the first carries it, the others have none of their own, and all
    /// of them stop their lines at it and write inside it.
    /// </summary>
    [Fact]
    public void GridsBuiltTogetherShareOneCollar()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var grids = MapGridHelper.CreateTogether(extent, ThreeGrids(), Banded, pixelSize);

        Assert.Equal(3, grids.Count);

        var collar = grids[0].Collar;

        Assert.NotNull(collar);
        Assert.Null(grids[1].Collar);
        Assert.Null(grids[2].Collar);

        // It is the collar a grid on its own would have had: no wider for being shared.
        var alone = MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), Banded, pixelSize).Collar!;

        Assert.Equal(alone.Inner.XMin, collar!.Inner.XMin, 6);
        Assert.Equal(alone.Inner.YMax, collar.Inner.YMax, 6);

        var tolerance = pixelSize * 0.01;

        Assert.All(grids, grid =>
        {
            Assert.NotEmpty(grid.Lines);

            Assert.All(DrawnLines(grid), line =>
                Assert.All(line.WebMercatorPoints, point => Assert.True(IsInside(collar.Inner, point, tolerance))));

            Assert.NotEmpty(grid.Labels);

            Assert.All(grid.Labels, label =>
                Assert.Contains(collar.Bands, band => IsInside(band, label.Position, tolerance)));

            Assert.All(grid.Lines.Where(line => line.Kind == MapGridLineKind.Tick), tick =>
                Assert.All(tick.WebMercatorPoints, point =>
                    Assert.Contains(collar.Bands, band => IsInside(band, point, tolerance))));
        });
    }

    /// <summary>Whatever grid a value belongs to, it never prints on another one in the same band.</summary>
    [Theory]
    [InlineData(8.5, 47.4, 0.6)]
    [InlineData(8.5, 47.4, 0.12)]
    [InlineData(12.0, 47.4, 1.2)]
    [InlineData(-104.6, 39.6, 1.6)]
    public void NoValuePrintsOnAnotherGridsValue(double longitude, double latitude, double degrees)
    {
        var extent = Around(longitude, latitude, degrees);

        var pixelSize = PixelSize(extent);

        var options = MapGridOptions.Default;

        var labels = MapGridHelper.CreateTogether(extent, ThreeGrids(), Banded, pixelSize).SelectMany(grid => grid.Labels).ToList();

        Assert.NotEmpty(labels);

        foreach (var side in new[] { MapGridSide.Bottom, MapGridSide.Top, MapGridSide.Left, MapGridSide.Right })
        {
            var isHorizontal = side == MapGridSide.Bottom || side == MapGridSide.Top;

            // Where each value starts and ends along its band, in pixels.
            var spans = labels
                .Where(label => label.Side == side)
                .Select(label =>
                {
                    var middle = (isHorizontal ? label.Position.X : label.Position.Y) / pixelSize;

                    var half = (isHorizontal ? label.Text.Length * options.LabelCharacterWidth : options.LabelHeight) / 2;

                    return (From: middle - half, To: middle + half, label.Text);
                })
                .OrderBy(span => span.From)
                .ToList();

            for (var i = 1; i < spans.Count; i++)
            {
                Assert.True(
                    spans[i].From - spans[i - 1].To >= options.LabelGap - 1e-6,
                    $"{side}: '{spans[i - 1].Text}' and '{spans[i].Text}' are {spans[i].From - spans[i - 1].To:F1} px apart");
            }
        }
    }

    /// <summary>
    /// Two grids whose lines fall on each other split the edges: the first keeps the bottom and the
    /// left, the second the top and the right. With one order for all four edges the second wrote
    /// nothing at all, which is what a UTM grid did to an MGRS grid at the same interval.
    /// </summary>
    [Fact]
    public void TwoGridsOnTheSameLinesSplitTheEdges()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        // The same grid twice is the plainest clash there is: every value of the second falls on
        // the first's.
        var first = MapGridDefinition.Geodetic();
        var second = MapGridDefinition.Geodetic();

        var grids = MapGridHelper.CreateTogether(extent, new[] { first, second }, Banded, pixelSize);

        var alone = MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), Banded, pixelSize);

        static bool IsNear(MapGridLabel label) => label.Side == MapGridSide.Bottom || label.Side == MapGridSide.Left;

        // On its two edges each writes exactly what it would have written alone, and nothing on
        // the other two.
        Assert.Equal(alone.Labels.Where(IsNear).Select(Describe), grids[0].Labels.Select(Describe));

        Assert.Equal(alone.Labels.Where(label => !IsNear(label)).Select(Describe), grids[1].Labels.Select(Describe));

        Assert.NotEmpty(grids[0].Labels);
        Assert.NotEmpty(grids[1].Labels);

        // Every value has its tick, and only the values give way: the lines are all still there.
        Assert.All(grids, grid =>
        {
            Assert.Equal(grid.Labels.Count, grid.Lines.Count(line => line.Kind == MapGridLineKind.Tick));

            Assert.Equal(DrawnLines(alone).Count(), DrawnLines(grid).Count());
        });
    }

    /// <summary>
    /// The case it is for: UTM and MGRS at the same interval are the same lines. Both are numbered, UTM along
    /// the bottom and the left, MGRS along the top and the right, and the graticule, first of the
    /// three, loses nothing along the bottom and the left.
    /// </summary>
    [Fact]
    public void UtmAndMgrsOnTheSameLinesAreBothNumbered()
    {
        // A view the shape of a screen, about 45 km by 29 km: both grids choose 10 km.
        var extent = new BoundingBox(8.2, 47.27, 8.8, 47.53).Transform(MapProjects.GeodeticWgs84ToWebMercator);

        var pixelSize = PixelSize(extent);

        var grids = MapGridHelper.CreateTogether(extent, ThreeGrids(), Banded, pixelSize);

        // The same interval, so the same lines.
        Assert.Equal(grids[1].MajorInterval, grids[2].MajorInterval);

        Assert.Contains(grids[1].Labels, label => label.Side == MapGridSide.Bottom);
        Assert.Contains(grids[1].Labels, label => label.Side == MapGridSide.Left);

        Assert.Contains(grids[2].Labels, label => label.Side == MapGridSide.Top);
        Assert.Contains(grids[2].Labels, label => label.Side == MapGridSide.Right);

        static bool IsNear(MapGridLabel label) => label.Side == MapGridSide.Bottom || label.Side == MapGridSide.Left;

        var graticuleAlone = MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), Banded, pixelSize);

        Assert.Equal(
            graticuleAlone.Labels.Where(IsNear).Select(Describe),
            grids[0].Labels.Where(IsNear).Select(Describe));

        // And the last grid loses nothing along the top and the right.
        var mgrsAlone = MapGridHelper.Create(extent, MapGridDefinition.Mgrs(), Banded, pixelSize);

        Assert.Equal(
            mgrsAlone.Labels.Where(label => !IsNear(label)).Select(Describe),
            grids[2].Labels.Where(label => !IsNear(label)).Select(Describe));
    }

    /// <summary>A grid further down the order writes what there is room for, never more than it would alone.</summary>
    [Fact]
    public void ALaterGridWritesWhatThereIsRoomFor()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var together = MapGridHelper.CreateTogether(extent, ThreeGrids(), Banded, pixelSize);

        var utmAlone = MapGridHelper.Create(extent, MapGridDefinition.Utm(), Banded, pixelSize);

        Assert.NotEmpty(together[1].Labels);

        Assert.True(together[1].Labels.Count <= utmAlone.Labels.Count);

        // What it does write is where it would have written it alone.
        var alone = utmAlone.Labels.Select(label => label.Side + "|" + label.Value + "|" + label.Position.X.ToString("F3")).ToHashSet();

        Assert.All(together[1].Labels, label =>
            Assert.Contains(label.Side + "|" + label.Value + "|" + label.Position.X.ToString("F3"), alone));
    }

    /// <summary>
    /// The caption on a zone seam, <c>32 | 33</c>, is the one thing written on a map that cannot be
    /// read off its neighbours. Whatever the order of the grids, it is written: a value of a grid
    /// that comes before gives way to it, not the other way round.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASeamCaptionIsWrittenWhateverTheOrderOfTheGrids(bool utmFirst)
    {
        // Across 12°E, where zone 32 meets zone 33, with a graticule line on the seam itself: the
        // meridian of 12°E is a line of both grids.
        var extent = new BoundingBox(11.4, 47.2, 12.6, 47.75).Transform(MapProjects.GeodeticWgs84ToWebMercator);

        var pixelSize = PixelSize(extent);

        var graticule = MapGridDefinition.Geodetic();
        var utm = MapGridDefinition.Utm();

        var alone = MapGridHelper.Create(extent, MapGridDefinition.Utm(), Banded, pixelSize);

        var seams = alone.Labels.Where(label => label.Kind == MapGridLineKind.ZoneSeam).Select(Describe).OrderBy(text => text).ToList();

        // One on the bottom, one on the top.
        Assert.Equal(2, seams.Count);

        // The graticule alone does write on the seam's meridian, so there is something to give way.
        Assert.Contains(
            MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), Banded, pixelSize).Labels,
            label => label.Axis == MapGridAxis.X && Math.Abs(label.Value - 12.0) < 1e-9);

        var definitions = utmFirst ? new[] { utm, graticule } : new[] { graticule, utm };

        var grids = MapGridHelper.CreateTogether(extent, definitions, Banded, pixelSize);

        var together = grids[utmFirst ? 0 : 1];

        Assert.Equal(
            seams,
            together.Labels.Where(label => label.Kind == MapGridLineKind.ZoneSeam).Select(Describe).OrderBy(text => text));

        // Written once each, with a tick each, and the seam itself drawn once.
        Assert.Equal(together.Labels.Count, together.Lines.Count(line => line.Kind == MapGridLineKind.Tick));

        Assert.Single(together.ZoneSeams);

        // And the graticule's value on that meridian is the one left out.
        Assert.DoesNotContain(
            grids[utmFirst ? 1 : 0].Labels,
            label => label.Axis == MapGridAxis.X && Math.Abs(label.Value - 12.0) < 1e-9);
    }

    /// <summary>Without a screen there is no collar, but the grids still keep clear of each other.</summary>
    [Fact]
    public void WithoutAPixelSizeTheSameGridTwiceStillWritesEachValueOnce()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var grids = MapGridHelper.CreateTogether(extent, new[] { MapGridDefinition.Geodetic(), MapGridDefinition.Geodetic() });

        Assert.All(grids, grid => Assert.Null(grid.Collar));

        Assert.NotEmpty(grids[0].Labels);
        Assert.NotEmpty(grids[1].Labels);

        Assert.All(grids[0].Labels, label => Assert.True(label.Side == MapGridSide.Bottom || label.Side == MapGridSide.Left));
        Assert.All(grids[1].Labels, label => Assert.True(label.Side == MapGridSide.Top || label.Side == MapGridSide.Right));
    }

    /// <summary>
    /// From far out an MGRS grid writes nothing and, alone, has no collar. Beside another grid it
    /// still stops its lines at the collar they share.
    /// </summary>
    [Fact]
    public void ASilentGridStillStopsAtTheSharedCollar()
    {
        var extent = new BoundingBox(-30, 20, 60, 70).Transform(MapProjects.GeodeticWgs84ToWebMercator);

        var pixelSize = MapGridOptions.Default.MgrsMaxLabelPixelSize * 1.5;

        var grids = MapGridHelper.CreateTogether(extent, new[] { MapGridDefinition.Geodetic(), MapGridDefinition.Mgrs() }, Banded, pixelSize);

        var collar = grids[0].Collar;

        Assert.NotNull(collar);

        Assert.NotEmpty(grids[1].Lines);
        Assert.Empty(grids[1].Labels);
        Assert.Empty(grids[1].Captions);

        Assert.All(grids[1].Lines, line =>
            Assert.All(line.WebMercatorPoints, point => Assert.True(IsInside(collar!.Inner, point, pixelSize * 0.01))));
    }

    #region Without a band (the default)

    /// <summary>
    /// By default nothing is drawn along the edges: no band over the map, no frame, no ticks. The
    /// lines run to the edge of the view and the values are written on the map, in the strips a
    /// band would have filled.
    /// </summary>
    [Fact]
    public void ByDefaultThereIsNoBandAndTheLinesRunToTheEdge()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var options = MapGridOptions.Default;

        Assert.False(options.ShowBand);

        var grids = MapGridHelper.CreateTogether(extent, ThreeGrids(), null, pixelSize);

        Assert.All(grids, grid =>
        {
            Assert.Null(grid.Collar);

            Assert.DoesNotContain(grid.Lines, line => line.Kind == MapGridLineKind.Tick);

            Assert.NotEmpty(grid.Labels);
        });

        // A meridian of the graticule reaches the bottom and the top of the view.
        var meridian = grids[0].Lines.First(line => line.Axis == MapGridAxis.X && line.Kind == MapGridLineKind.Major);

        Assert.Equal(extent.YMin, meridian.WebMercatorPoints.Min(point => point.Y), 3);
        Assert.Equal(extent.YMax, meridian.WebMercatorPoints.Max(point => point.Y), 3);

        // The values are where the band's would be: the same row, half its depth in from the edge.
        Assert.All(grids.SelectMany(grid => grid.Labels).Where(label => label.Side == MapGridSide.Bottom), label =>
            Assert.Equal(options.BandDepth / 2, (label.Position.Y - extent.YMin) / pixelSize, 3));

        Assert.All(grids.SelectMany(grid => grid.Labels).Where(label => label.Side == MapGridSide.Left), label =>
            Assert.Equal(options.SideStripWidth / 2, (label.Position.X - extent.XMin) / pixelSize, 3));

        // Up the sides the values are to be written turned, so the strip is as narrow as the rows.
        Assert.Equal(options.BandDepth, options.SideStripWidth);

        // And nothing is written in a corner, where a row and a column would meet.
        Assert.All(grids.SelectMany(grid => grid.Labels).Where(label => label.Side == MapGridSide.Bottom), label =>
            Assert.InRange((label.Position.X - extent.XMin) / pixelSize, options.SideStripWidth, WidthInPixels - options.SideStripWidth));
    }

    /// <summary>With or without a band the same values are written, in the same order of precedence.</summary>
    [Fact]
    public void WithoutABandTheSameValuesAreWritten()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var plain = MapGridHelper.CreateTogether(extent, ThreeGrids(), null, pixelSize);

        var banded = MapGridHelper.CreateTogether(extent, ThreeGrids(), new MapGridOptions { ShowBand = true }, pixelSize);

        for (var i = 0; i < plain.Count; i++)
        {
            Assert.Equal(
                banded[i].Labels.Select(label => label.Side + "|" + label.Text),
                plain[i].Labels.Select(label => label.Side + "|" + label.Text));
        }
    }

    /// <summary>On the map: without a band no layer has a band or a frame to draw.</summary>
    [Fact]
    public void ByDefaultNoDataSourceDrawsACollar()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var mapScale = Core.Common.Helpers.ConversionHelper.PixelToMeterFactor / PixelSize(extent);

        var definitions = ThreeGrids();

        var composer = new MapGridComposer();

        composer.SetGrids(definitions);

        var kinds = definitions
            .Select(definition => MapGridDataSource.Create(definition, null, composer))
            .SelectMany(source => source.GetAsFeatureSetAsync(mapScale, extent).Result.Features)
            .Select(feature => (string)feature.Attributes[MapGridDataSource.KindFieldName])
            .ToList();

        Assert.DoesNotContain(MapGridDataSource.BandKind, kinds);
        Assert.DoesNotContain(MapGridDataSource.FrameKind, kinds);
        Assert.DoesNotContain(nameof(MapGridLineKind.Tick), kinds);

        Assert.Contains(MapGridDataSource.LabelKind, kinds);
    }

    #endregion

    #region Turned values up the sides

    /// <summary>
    /// A turned value takes its length of the edge, not its height: two that would run into each
    /// other end to end are not both written, where level they would have been.
    /// </summary>
    [Fact]
    public void TurnedValuesUpTheSidesKeepClearOfEachOtherAlongTheEdge()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var options = MapGridOptions.Default;

        var grids = MapGridHelper.CreateTogether(extent, ThreeGrids(), null, pixelSize);

        foreach (var side in new[] { MapGridSide.Left, MapGridSide.Right })
        {
            var onTheSide = grids.SelectMany(grid => grid.Labels).Where(label => label.Side == side).OrderBy(label => label.Position.Y).ToList();

            Assert.True(onTheSide.Count >= 2, $"{side} carried {onTheSide.Count} values");

            for (var i = 1; i < onTheSide.Count; i++)
            {
                var apart = (onTheSide[i].Position.Y - onTheSide[i - 1].Position.Y) / pixelSize;

                var lengths = (onTheSide[i].Text.Length + onTheSide[i - 1].Text.Length) * options.LabelCharacterWidth / 2;

                Assert.True(apart >= lengths + options.LabelGap - 1e-6, $"{onTheSide[i - 1].Text} and {onTheSide[i].Text} are {apart:0} px apart");
            }
        }
    }

    #endregion

    #region Metric values in two sizes

    /// <summary>
    /// The zeros a metric value ends in at the grid's interval are its scale, not its value: they
    /// are written small, and the split is in the same place on every line of the grid.
    /// </summary>
    [Theory]
    [InlineData("5,260,000", 10_000.0, "5,26")]
    [InlineData("5,300,000", 10_000.0, "5,30")]
    [InlineData("460,000", 10_000.0, "46")]
    [InlineData("5,261,000", 1_000.0, "5,261,")]
    [InlineData("461,000", 1_000.0, "461,")]
    [InlineData("5,261,300", 100.0, "5,261,3")]
    [InlineData("5,260,000", 20_000.0, "5,26")]
    [InlineData("5,250,000", 50_000.0, "5,25")]
    [InlineData("5,200,000", 100_000.0, "5,2")]
    [InlineData("5,000,000", 1_000_000.0, "5,")]
    [InlineData("461,250", 10.0, "461,25")]
    [InlineData("0", 10_000.0, "0")]
    [InlineData("-20,000", 10_000.0, "-2")]
    public void TheZerosOfTheIntervalAreTheSmallPart(string text, double interval, string principal)
        => Assert.Equal(principal, text.Substring(0, MapGridLabelFormatter.GetMetricPrincipalLength(text, interval)));

    /// <summary>On a UTM grid every value is split; on a graticule and an MGRS grid none is.</summary>
    [Fact]
    public void OnlyMetricValuesAreWrittenInTwoSizes()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var utm = MapGridHelper.Create(extent, MapGridDefinition.Utm(), null, pixelSize);

        var values = utm.Labels.Where(label => label.Kind != MapGridLineKind.ZoneSeam).ToList();

        Assert.NotEmpty(values);

        Assert.All(values, label =>
        {
            Assert.InRange(label.PrincipalLength, 1, label.Text.Length - 1);

            // What is small is zeros and their separators, and nothing else.
            Assert.Matches("^[0,]+$", label.Text.Substring(label.PrincipalLength));
        });

        foreach (var definition in new[] { MapGridDefinition.Geodetic(), MapGridDefinition.Mgrs() })
        {
            var grid = MapGridHelper.Create(Around(8.5, 47.4, 0.1), definition, null, PixelSize(Around(8.5, 47.4, 0.1)));

            Assert.NotEmpty(grid.Labels);

            Assert.All(grid.Labels, label => Assert.Equal(label.Text.Length, label.PrincipalLength));
        }
    }

    /// <summary>The map layer is told where the small part begins by a marker in the text, which is not itself written.</summary>
    [Fact]
    public void TheDataSourceMarksWhereTheSmallPartBegins()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var mapScale = Core.Common.Helpers.ConversionHelper.PixelToMeterFactor / PixelSize(extent);

        var texts = MapGridDataSource.Create(MapGridDefinition.Utm())
            .GetAsFeatureSetAsync(mapScale, extent).Result.Features
            .Where(feature => (string)feature.Attributes[MapGridDataSource.KindFieldName] == MapGridDataSource.LabelKind)
            .Select(feature => (string)feature.Attributes[MapGridDataSource.LabelFieldName])
            .ToList();

        Assert.NotEmpty(texts);

        Assert.All(texts, text =>
        {
            Assert.Equal(1, text.Count(character => character == MapGridDataSource.SmallTextMarker));

            Assert.Matches("^[0,]+$", text.Substring(text.IndexOf(MapGridDataSource.SmallTextMarker) + 1));
        });
    }

    #endregion

    #region The composer

    /// <summary>
    /// Each layer of a map asks for its own grid. Through the composer they get the parts of one
    /// build: the grids are laid out once for a view, not once per layer.
    /// </summary>
    [Fact]
    public void TheComposerBuildsTheGridsOfAViewOnce()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var definitions = ThreeGrids();

        var composer = new MapGridComposer { Options = Banded };

        composer.SetGrids(definitions);

        var first = composer.Create(extent, definitions[0], pixelSize);
        var second = composer.Create(extent, definitions[1], pixelSize);

        Assert.NotNull(first.Collar);
        Assert.Null(second.Collar);

        Assert.Same(first, composer.Create(extent, definitions[0], pixelSize));
        Assert.Same(second, composer.Create(extent, definitions[1], pixelSize));

        // Another view is another build.
        Assert.NotSame(first, composer.Create(Around(8.6, 47.4, 0.6), definitions[0], pixelSize));
    }

    /// <summary>A definition is edited in place; the next build has to notice.</summary>
    [Fact]
    public void TheComposerNoticesAnEditedDefinitionAndAChangedSet()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var pixelSize = PixelSize(extent);

        var geodetic = MapGridDefinition.Geodetic();
        var utm = MapGridDefinition.Utm();

        var composer = new MapGridComposer { Options = Banded };

        composer.SetGrids(new[] { geodetic, utm });

        var before = composer.Create(extent, utm, pixelSize);

        utm.MajorInterval = before.MajorInterval / 2;

        var after = composer.Create(extent, utm, pixelSize);

        Assert.Equal(before.MajorInterval / 2, after.MajorInterval);

        // The first grid leaves: the second is now first, and carries the collar.
        Assert.Null(after.Collar);

        composer.SetGrids(new[] { utm });

        Assert.NotNull(composer.Create(extent, utm, pixelSize).Collar);
    }

    /// <summary>A grid the composer was not told about is built on its own, with its own collar.</summary>
    [Fact]
    public void AGridOutsideTheSetIsBuiltOnItsOwn()
    {
        var extent = Around(8.5, 47.4, 0.6);

        var composer = new MapGridComposer { Options = Banded };

        composer.SetGrids(new[] { MapGridDefinition.Geodetic() });

        var grid = composer.Create(extent, MapGridDefinition.Utm(), PixelSize(extent));

        Assert.NotNull(grid.Collar);
        Assert.NotEmpty(grid.Labels);
    }

    /// <summary>On the map: of the layers that share a composer, one draws the band and the frame.</summary>
    [Fact]
    public void OnlyOneDataSourceDrawsTheCollar()
    {
        var extent = Around(8.5, 47.4, 0.6);

        // The map hands a scale, not a pixel size: 96 dots to the inch.
        var mapScale = Core.Common.Helpers.ConversionHelper.PixelToMeterFactor / PixelSize(extent);

        var definitions = ThreeGrids();

        var composer = new MapGridComposer { Options = Banded };

        composer.SetGrids(definitions);

        var counts = definitions
            .Select(definition => MapGridDataSource.Create(definition, null, composer))
            .Select(source => source.GetAsFeatureSetAsync(mapScale, extent).Result.Features)
            .Select(features => (
                Bands: features.Count(feature => (string)feature.Attributes[MapGridDataSource.KindFieldName] == MapGridDataSource.BandKind),
                Frames: features.Count(feature => (string)feature.Attributes[MapGridDataSource.KindFieldName] == MapGridDataSource.FrameKind),
                Lines: features.Count(feature => (string)feature.Attributes[MapGridDataSource.KindFieldName] == nameof(MapGridLineKind.Major))))
            .ToList();

        Assert.Equal(new[] { 4, 0, 0 }, counts.Select(count => count.Bands));
        Assert.Equal(new[] { 1, 0, 0 }, counts.Select(count => count.Frames));

        Assert.All(counts, count => Assert.True(count.Lines > 0));
    }

    #endregion
}
