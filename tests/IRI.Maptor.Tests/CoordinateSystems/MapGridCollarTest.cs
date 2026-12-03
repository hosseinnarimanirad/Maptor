using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Xunit;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// The parts of a map grid that depend on the screen: the collar its values are written in, how
/// values keep clear of each other, and what a grid leaves out when the view is too wide for it.
/// Also the rule for spelling a graticule value out, west of Greenwich and south of the equator.
/// </summary>
public class MapGridCollarTest
{
    #region Helpers

    private static BoundingBox WebMercator(double west, double south, double east, double north)
        => new BoundingBox(west, south, east, north).Transform(MapProjects.GeodeticWgs84ToWebMercator);

    private static BoundingBox Around(double longitude, double latitude, double degrees)
        => WebMercator(longitude - degrees / 2, latitude - degrees / 2, longitude + degrees / 2, latitude + degrees / 2);

    /// <summary>The size of a pixel when the view is this many pixels wide.</summary>
    private static double PixelSize(BoundingBox extent, double widthInPixels) => extent.Width / widthInPixels;

    private static bool IsInside(BoundingBox box, Point point, double tolerance)
        => point.X >= box.XMin - tolerance && point.X <= box.XMax + tolerance
        && point.Y >= box.YMin - tolerance && point.Y <= box.YMax + tolerance;

    private static List<MapGridLabel> LabelsOn(MapGrid grid, MapGridAxis axis, MapGridSide side)
        => grid.Labels.Where(l => l.Axis == axis && l.Side == side).ToList();

    private static IEnumerable<MapGridLine> DrawnLines(MapGrid grid) => grid.Lines.Where(l => l.Kind != MapGridLineKind.Tick);

    #endregion

    #region Spelling a value out, west and south

    /// <summary>
    /// West of Greenwich the printed degrees grow as the longitude falls. The run a short value is
    /// read within has to follow the printed degrees: it used to follow the signed value, so
    /// 104°40′W came out as a bare <c>40′</c> straight after <c>105°W</c> and read as 105°40′W.
    /// </summary>
    [Fact]
    public void WestOfGreenwichAShortValueIsReadAgainstItsOwnDegree()
    {
        // East of Denver, from 105°W to 104°W at 20′: two round degrees with two lines between them.
        var grid = MapGridHelper.Create(WebMercator(-105.25, 39.2, -103.9, 40.0), MapGridDefinition.Geodetic());

        Assert.True(grid.MajorInterval < 1.0);

        AssertEveryShortValueFollowsItsOwnDegree(LabelsOn(grid, MapGridAxis.X, MapGridSide.Bottom), "W");
    }

    /// <summary>The same south of the equator, where the printed latitude grows as the value falls.</summary>
    [Fact]
    public void SouthOfTheEquatorAShortValueIsReadAgainstItsOwnDegree()
    {
        // Brasília, from 16°S to 15°S at 20′.
        var grid = MapGridHelper.Create(WebMercator(-48.4, -16.25, -47.4, -14.9), MapGridDefinition.Geodetic());

        Assert.True(grid.MajorInterval < 1.0);

        AssertEveryShortValueFollowsItsOwnDegree(LabelsOn(grid, MapGridAxis.Y, MapGridSide.Left), "S");
    }

    /// <summary>East and north the rule was right already; it must stay so.</summary>
    [Fact]
    public void EastOfGreenwichAShortValueIsStillReadAgainstItsOwnDegree()
    {
        // Zurich, straddling 9°E.
        var grid = MapGridHelper.Create(WebMercator(8.4, 47.0, 9.6, 47.8), MapGridDefinition.Geodetic());

        Assert.True(grid.MajorInterval < 1.0);

        AssertEveryShortValueFollowsItsOwnDegree(LabelsOn(grid, MapGridAxis.X, MapGridSide.Bottom), "E");
    }

    private static void AssertEveryShortValueFollowsItsOwnDegree(List<MapGridLabel> labels, string hemisphere)
    {
        Assert.True(labels.Count >= 3, $"only {labels.Count} values to check");

        Assert.Contains(labels, label => !label.IsFull);

        // A round degree in the middle of the run, or the test proves nothing.
        Assert.Contains(labels.Skip(1), label => Math.Abs(label.Value - Math.Round(label.Value)) < 1e-9);

        MapGridLabel? lastFull = null;

        foreach (var label in labels)
        {
            if (label.IsFull)
            {
                Assert.EndsWith(hemisphere, label.Text);

                lastFull = label;

                continue;
            }

            Assert.NotNull(lastFull);

            // The degrees a reader carries over from the last spelled-out value are the degrees
            // this value really has.
            var carried = int.Parse(lastFull!.Text.Substring(0, lastFull.Text.IndexOf('°')));

            Assert.Equal((int)Math.Floor(Math.Abs(label.Value) + 1e-9), carried);
        }
    }

    #endregion

    #region The collar

    /// <summary>A caller with no screen gets the plain layout: no band, no ticks, lines to the edge.</summary>
    [Fact]
    public void WithoutAPixelSizeThereIsNoCollar()
    {
        var grid = MapGridHelper.Create(Around(8.5, 47.4, 1), MapGridDefinition.Geodetic());

        Assert.Null(grid.Collar);

        Assert.DoesNotContain(grid.Lines, line => line.Kind == MapGridLineKind.Tick);
    }

    [Theory]
    [InlineData(MapGridKind.Geodetic)]
    [InlineData(MapGridKind.Utm)]
    [InlineData(MapGridKind.Mgrs)]
    public void WithAPixelSizeTheValuesSitInABandAndTheLinesStopAtItsEdge(MapGridKind kind)
    {
        var extent = Around(8.5, 47.4, 1);

        var pixelSize = PixelSize(extent, 1200);

        var definition = kind switch
        {
            MapGridKind.Geodetic => MapGridDefinition.Geodetic(),
            MapGridKind.Utm => MapGridDefinition.Utm(),
            _ => MapGridDefinition.Mgrs(),
        };

        // A fixed 10 km square, so the MGRS grid has values on its lines at this view.
        if (kind == MapGridKind.Mgrs)
            definition.MajorInterval = 10_000;

        var grid = MapGridHelper.Create(extent, definition, null, pixelSize);

        var collar = grid.Collar;

        Assert.NotNull(collar);

        Assert.Equal(4, collar!.Bands.Count);

        var tolerance = pixelSize * 0.01;

        // The band is as deep as the options say, in pixels.
        Assert.Equal(MapGridOptions.Default.BandDepth, (collar.Inner.YMin - extent.YMin) / pixelSize, 3);
        Assert.Equal(MapGridOptions.Default.SideBandWidth, (collar.Inner.XMin - extent.XMin) / pixelSize, 3);

        // The four strips meet without overlapping: the band is translucent, and a doubled corner
        // would show.
        for (var i = 0; i < collar.Bands.Count; i++)
        {
            for (var j = i + 1; j < collar.Bands.Count; j++)
            {
                var a = collar.Bands[i];
                var b = collar.Bands[j];

                var overlapX = Math.Min(a.XMax, b.XMax) - Math.Max(a.XMin, b.XMin);
                var overlapY = Math.Min(a.YMax, b.YMax) - Math.Max(a.YMin, b.YMin);

                Assert.False(overlapX > tolerance && overlapY > tolerance, $"bands {i} and {j} overlap");
            }
        }

        // No line runs under the band.
        Assert.NotEmpty(DrawnLines(grid));

        Assert.All(DrawnLines(grid), line =>
            Assert.All(line.WebMercatorPoints, point => Assert.True(IsInside(collar.Inner, point, tolerance))));

        // Every value is in the band, and has the tick that ties it to its line.
        Assert.NotEmpty(grid.Labels);

        Assert.All(grid.Labels, label =>
            Assert.Contains(collar.Bands, band => IsInside(band, label.Position, tolerance)));

        var ticks = grid.Lines.Where(line => line.Kind == MapGridLineKind.Tick).ToList();

        Assert.Equal(grid.Labels.Count, ticks.Count);

        Assert.All(ticks, tick =>
        {
            Assert.True(tick.WebMercatorPoints.Count >= 2);

            Assert.All(tick.WebMercatorPoints, point =>
                Assert.Contains(collar.Bands, band => IsInside(band, point, tolerance)));
        });
    }

    /// <summary>
    /// Two grids on one map get a ring each, one inside the other, and <em>both</em> stop their
    /// lines at the inner one: the outer grid's lines must not run through the inner grid's values.
    /// </summary>
    [Fact]
    public void TwoGridsNestAndBothStopAtTheInnerRing()
    {
        var extent = Around(8.5, 47.4, 1);

        var pixelSize = PixelSize(extent, 1200);

        var outer = MapGridDefinition.Geodetic();
        var inner = MapGridDefinition.Utm();

        outer.LabelTier = 0;
        inner.LabelTier = 1;
        outer.LabelTierCount = inner.LabelTierCount = 2;

        var outerGrid = MapGridHelper.Create(extent, outer, null, pixelSize);
        var innerGrid = MapGridHelper.Create(extent, inner, null, pixelSize);

        var tolerance = pixelSize * 0.01;

        // The inner ring lies wholly inside the outer one.
        Assert.All(innerGrid.Collar!.Bands, band =>
        {
            Assert.True(IsInside(outerGrid.Collar!.Inner, new Point(band.XMin, band.YMin), tolerance));
            Assert.True(IsInside(outerGrid.Collar!.Inner, new Point(band.XMax, band.YMax), tolerance));
        });

        Assert.All(DrawnLines(outerGrid), line =>
            Assert.All(line.WebMercatorPoints, point => Assert.True(IsInside(innerGrid.Collar.Inner, point, tolerance))));

        // And the outer grid still writes its values in its own ring.
        Assert.NotEmpty(outerGrid.Labels);

        Assert.All(outerGrid.Labels, label =>
            Assert.Contains(outerGrid.Collar!.Bands, band => IsInside(band, label.Position, tolerance)));
    }

    /// <summary>A view too small to frame is laid out the plain way rather than drowned in its collar.</summary>
    [Fact]
    public void AViewTooSmallToFrameGetsNoCollar()
    {
        var extent = Around(8.5, 47.4, 1);

        var grid = MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), null, PixelSize(extent, 120));

        Assert.Null(grid.Collar);
        Assert.NotEmpty(grid.Lines);
    }

    /// <summary>
    /// In a band the values keep clear of each other by their real width in pixels. The view
    /// straddles a UTM zone seam, where the last easting of one zone, the first of the next and the
    /// seam's own caption all land close together.
    /// </summary>
    [Theory]
    [InlineData(700)]
    [InlineData(1200)]
    [InlineData(2600)]
    public void ValuesInABandKeepClearOfEachOtherInPixels(double widthInPixels)
    {
        // Around 12°E, the seam between zones 32 and 33.
        var extent = WebMercator(11.4, 47.0, 12.6, 47.7);

        var pixelSize = PixelSize(extent, widthInPixels);

        var grid = MapGridHelper.Create(extent, MapGridDefinition.Utm(), null, pixelSize);

        Assert.NotNull(grid.Collar);

        var options = MapGridOptions.Default;

        foreach (var side in new[] { MapGridSide.Bottom, MapGridSide.Top })
        {
            var labels = grid.Labels.Where(label => label.Side == side).ToList();

            Assert.True(labels.Count >= 2, $"{side} carried {labels.Count} values at {widthInPixels} px");

            for (var i = 0; i < labels.Count; i++)
            {
                for (var j = i + 1; j < labels.Count; j++)
                {
                    var apart = Math.Abs(labels[i].Position.X - labels[j].Position.X) / pixelSize;

                    var needed = (labels[i].Text.Length + labels[j].Text.Length) * options.LabelCharacterWidth / 2 + options.LabelGap;

                    Assert.True(apart >= needed - 0.01, $"'{labels[i].Text}' and '{labels[j].Text}' are {apart:F1} px apart, need {needed:F1}");
                }
            }
        }

        // The caption naming the two zones is the one value a reader cannot infer from the others.
        Assert.Contains(grid.Labels, label => label.Kind == MapGridLineKind.ZoneSeam && label.Text == "32 | 33");
    }

    /// <summary>The map layer asks at a scale, and gets the collar as features: four band polygons and the frame.</summary>
    [Fact]
    public void DataSource_AtAScaleCarriesTheCollar()
    {
        var extent = Around(8.5, 47.4, 1);

        var mapScale = ConversionHelper.PixelToMeterFactor / PixelSize(extent, 1200);

        var source = MapGridDataSource.Create(MapGridDefinition.Geodetic());

        var features = source.GetAsFeatureSetAsync(mapScale, extent).Result.Features;

        string KindOf(Core.Spatial.Primitives.Feature<Point> feature) => (string)feature.Attributes[MapGridDataSource.KindFieldName];

        var bands = features.Where(f => KindOf(f) == MapGridDataSource.BandKind).ToList();

        Assert.Equal(4, bands.Count);
        Assert.All(bands, band => Assert.Equal(Core.Common.Enums.GeometryType.Polygon, band.TheGeometry.Type));

        var frame = Assert.Single(features, f => KindOf(f) == MapGridDataSource.FrameKind);

        Assert.Equal(Core.Common.Enums.GeometryType.LineString, frame.TheGeometry.Type);

        Assert.Contains(features, f => KindOf(f) == nameof(MapGridLineKind.Tick));

        // Nothing but the band is a polygon.
        Assert.All(features.Where(f => KindOf(f) != MapGridDataSource.BandKind), feature =>
            Assert.NotEqual(Core.Common.Enums.GeometryType.Polygon, feature.TheGeometry.Type));
    }

    #endregion

    #region A UTM grid over many zones

    /// <summary>
    /// Past a few zones only the seams and their captions are left. The line budget used to be
    /// spent west to east, so the western zones got a full grid and the eastern ones nothing.
    /// </summary>
    [Fact]
    public void Utm_PastAFewZonesOnlyTheSeamsAreDrawn()
    {
        // Europe, zones 29 to 35.
        var grid = MapGridHelper.Create(WebMercator(-10, 40, 30, 55), MapGridDefinition.Utm());

        Assert.Empty(grid.MajorLines);
        Assert.Empty(grid.MinorLines);

        Assert.Equal(6, grid.ZoneSeams.Count());

        Assert.NotEmpty(grid.Labels);
        Assert.All(grid.Labels, label => Assert.Equal(MapGridLineKind.ZoneSeam, label.Kind));
    }

    /// <summary>Up to that many, every zone in view gets its lines — the easternmost too.</summary>
    [Fact]
    public void Utm_UpToAFewZonesEveryZoneGetsItsLines()
    {
        // Zones 31, 32 and 33.
        var grid = MapGridHelper.Create(WebMercator(4, 45, 14, 50), MapGridDefinition.Utm());

        var zones = grid.MajorLines.Select(line => line.Zone).Distinct().OrderBy(zone => zone).ToList();

        Assert.Equal(new int?[] { 31, 32, 33 }, zones);
    }

    #endregion
}
