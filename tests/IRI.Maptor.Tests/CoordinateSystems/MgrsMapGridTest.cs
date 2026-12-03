using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections.Mgrs;

using Xunit;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// The MGRS grid as one of the map grids: drawn as lines, cut at the grid zone cells, numbered with
/// the digits of a reference.
/// </summary>
public class MgrsMapGridTest
{
    #region Helpers

    private static BoundingBox WebMercator(double west, double south, double east, double north)
        => new BoundingBox(west, south, east, north).Transform(MapProjects.GeodeticWgs84ToWebMercator);

    private static BoundingBox Around(double longitude, double latitude, double degrees)
        => WebMercator(longitude - degrees / 2, latitude - degrees / 2, longitude + degrees / 2, latitude + degrees / 2);

    private static Point ToGeodetic(Point webMercator) => MapProjects.WebMercatorToGeodeticWgs84(webMercator);

    /// <summary>The 100 km square a position on the map is in, as the grid writes it.</summary>
    private static string SquareAt(Point webMercator)
    {
        var geodetic = ToGeodetic(webMercator);

        return MgrsConverter.FromGeodetic(geodetic.X, geodetic.Y, MgrsPrecision.Km100);
    }

    private static MapGrid Create(BoundingBox extent, double? interval = null, double? pixelSize = null)
    {
        var definition = MapGridDefinition.Mgrs();

        definition.MajorInterval = interval;

        return MapGridHelper.Create(extent, definition, null, pixelSize);
    }

    #endregion

    /// <summary>
    /// Lines, never cells. Drawn as polygons every shared edge was on the map twice, once for each
    /// square, and so twice as dark as an edge at the border of the view.
    /// </summary>
    [Fact]
    public void TheGridIsLinesNeverPolygons()
    {
        var source = MapGridDataSource.Create(MapGridDefinition.Mgrs());

        var features = source.GetAsFeatureSetAsync(Around(8.5, 47.4, 0.1)).Result.Features;

        Assert.NotEmpty(features);

        Assert.All(features, feature =>
            Assert.NotEqual(Core.Common.Enums.GeometryType.Polygon, feature.TheGeometry.Type));

        Assert.Contains(features, feature => feature.TheGeometry.Type == Core.Common.Enums.GeometryType.LineString);
    }

    /// <summary>A view a few hundred kilometres across gets the 100 km squares: heavier lines, named, with nothing written on them.</summary>
    [Fact]
    public void AtAHundredKilometresTheSquaresAreNamedAndTheirEdgesCarryNoValues()
    {
        var grid = Create(Around(8.5, 47.4, 3));

        Assert.Equal(100_000, grid.MajorInterval);

        var gridLines = grid.Lines.Where(line => line.Kind != MapGridLineKind.ZoneSeam).ToList();

        Assert.NotEmpty(gridLines);
        Assert.All(gridLines, line => Assert.Equal(MapGridLineKind.Block, line.Kind));

        Assert.Empty(grid.Labels);

        Assert.True(grid.Captions.Count >= 4, $"only {grid.Captions.Count} squares named");

        // Each name is the square it is written in, and no square is named twice.
        Assert.All(grid.Captions, caption => Assert.Equal(SquareAt(caption.Position), caption.Text));

        Assert.Equal(grid.Captions.Count, grid.Captions.Select(caption => caption.Text).Distinct().Count());
    }

    /// <summary>
    /// Closer in, each line is known by its digits inside the 100 km square. The first one met on an
    /// edge spells the whole reference out; the rest are the bare digits.
    /// </summary>
    [Fact]
    public void FinerLinesCarryTheirDigitsAndTheFirstIsSpelledOut()
    {
        // About 11 km across: 1 km squares.
        var grid = Create(Around(8.5, 47.4, 0.1));

        Assert.Equal(1_000, grid.MajorInterval);

        Assert.NotEmpty(grid.Labels);

        foreach (var side in new[] { MapGridSide.Bottom, MapGridSide.Top, MapGridSide.Left, MapGridSide.Right })
        {
            var labels = grid.Labels.Where(label => label.Side == side).ToList();

            Assert.True(labels.Count >= 2, $"{side} carried {labels.Count} values");

            Assert.True(labels[0].IsFull);
        }

        Assert.All(grid.Labels, label =>
        {
            // A whole number of kilometres.
            Assert.Equal(0, label.Value % 1_000, 6);

            var digits = label.Text.Substring(label.Text.Length - 2);

            Assert.Equal(((int)Math.Round(label.Value / 1_000) % 100).ToString("00"), digits);

            if (label.IsFull)
                Assert.Equal(SquareAt(label.Position) + " " + digits, label.Text);
            else
                Assert.Equal(digits, label.Text);
        });

        // The one square the view is inside is named in the middle of it.
        var caption = Assert.Single(grid.Captions);

        Assert.Equal(SquareAt(caption.Position), caption.Text);
    }

    /// <summary>
    /// North and south of the equator are different UTM origins and different latitude bands. A view
    /// across it used to be numbered as one hemisphere throughout.
    /// </summary>
    [Fact]
    public void AcrossTheEquatorBothHalvesAreNamedForTheirOwnBand()
    {
        // Just north of Quito, across the equator in zone 17.
        var grid = Create(Around(-78.45, 0.0, 0.1));

        Assert.Equal(1_000, grid.MajorInterval);

        var names = grid.Captions.Select(caption => caption.Text).ToList();

        Assert.Contains(names, name => name.StartsWith("17N"));
        Assert.Contains(names, name => name.StartsWith("17M"));

        // Every spelled-out value names the square it is really in, either side of the line.
        var spelled = grid.Labels.Where(label => label.IsFull).ToList();

        Assert.NotEmpty(spelled);

        Assert.All(spelled, label => Assert.StartsWith(SquareAt(label.Position), label.Text));

        Assert.Contains(spelled, label => label.Text.StartsWith("17N"));
        Assert.Contains(spelled, label => label.Text.StartsWith("17M"));

        // The equator is where band M meets band N: a boundary of grid zone cells.
        Assert.Contains(grid.ZoneSeams, seam => seam.Axis == MapGridAxis.Y && Math.Abs(seam.Value) < 1e-9);
    }

    /// <summary>
    /// The grid is cut at the grid zone cells, not at the nominal 6° strips. Off south-west Norway
    /// cell 32V is widened to start at 3°E, so that is where the grid restarts, not at 6°E.
    /// </summary>
    [Fact]
    public void TheGridFollowsTheWidenedCellsOffNorway()
    {
        // 58°N to 62°N, inside band V (56°N to 64°N).
        var grid = Create(WebMercator(1, 58, 8, 62));

        var meridians = grid.ZoneSeams.Where(seam => seam.Axis == MapGridAxis.X).Select(seam => seam.Value).ToList();

        Assert.Contains(meridians, value => Math.Abs(value - 3.0) < 1e-9);
        Assert.DoesNotContain(meridians, value => Math.Abs(value - 6.0) < 1e-9);

        // East of 3°E the squares belong to zone 32, although 5°E is nominally in zone 31.
        var at5East = grid.Captions.Where(caption => ToGeodetic(caption.Position).X > 3.5).ToList();

        Assert.NotEmpty(at5East);
        Assert.All(at5East, caption => Assert.StartsWith("32V", caption.Text));
    }

    /// <summary>Further north the same view has the regular cells again.</summary>
    [Fact]
    public void OutsideTheWidenedCellsTheGridRestartsAtSixDegrees()
    {
        // Band U, 48°N to 56°N.
        var grid = Create(WebMercator(1, 50, 8, 54));

        var meridians = grid.ZoneSeams.Where(seam => seam.Axis == MapGridAxis.X).Select(seam => seam.Value).ToList();

        Assert.Contains(meridians, value => Math.Abs(value - 6.0) < 1e-9);
        Assert.DoesNotContain(meridians, value => Math.Abs(value - 3.0) < 1e-9);
    }

    /// <summary>From far out only the grid zone cells are drawn, each named.</summary>
    [Fact]
    public void FromFarOutOnlyTheGridZoneCellsAreDrawn()
    {
        // Western Europe, a few thousand kilometres.
        var grid = Create(WebMercator(-10, 36, 30, 60));

        Assert.NotEmpty(grid.Lines);
        Assert.All(grid.Lines, line => Assert.Equal(MapGridLineKind.ZoneSeam, line.Kind));

        Assert.Empty(grid.Labels);

        Assert.Contains(grid.Captions, caption => caption.Text == "32U");
        Assert.All(grid.Captions, caption => Assert.Matches("^[0-9]{1,2}[C-X]$", caption.Text));
    }

    /// <summary>
    /// Further out still, where even the grid zone names would run into each other, the grid writes
    /// nothing and has no collar to write in.
    /// </summary>
    [Fact]
    public void FromTooFarOutNothingIsWritten()
    {
        var world = WebMercator(-180, -80, 180, 84);

        var grid = Create(world, pixelSize: 20_000);

        Assert.NotEmpty(grid.ZoneSeams);

        Assert.Empty(grid.Captions);
        Assert.Empty(grid.Labels);
        Assert.Null(grid.Collar);
    }

    /// <summary>A pinned interval fixes the square size, whatever the view would have chosen.</summary>
    [Theory]
    [InlineData(10_000.0, 10_000.0)]
    [InlineData(1_000.0, 1_000.0)]
    [InlineData(1_000_000.0, 0.0)]
    public void APinnedIntervalFixesTheSquareSize(double pinned, double expected)
    {
        var grid = Create(Around(8.5, 47.4, 0.2), pinned);

        Assert.Equal(expected, grid.MajorInterval);
    }

    /// <summary>MGRS stops at 80°S and 84°N. Beyond them there is nothing to draw, and that is not an error.</summary>
    [Fact]
    public void BeyondItsLatitudesTheGridIsEmpty()
    {
        var grid = Create(WebMercator(10, 84.2, 20, 84.9));

        Assert.Empty(grid.Lines);
        Assert.Empty(grid.Captions);
    }
}
