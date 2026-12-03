using System.Linq;

using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// When the MGRS grid writes on itself. Its lines are drawn at every zoom; the text is not.
/// </summary>
/// <remarks>
/// The gate is a <c>ScaleInterval</c> on each label symbolizer, which the render strategies test
/// with the inverse map scale — the scale denominator. Reading that off a zoom level is the whole
/// subtlety, so the test goes through <see cref="WebMercatorUtility"/> exactly as the map does
/// rather than hard-coding a denominator.
/// </remarks>
[Collection(WpfCollection.Name)]
public class MgrsGridLayerTest
{
    /// <summary>What the render strategies pass to a symbolizer at a given Google zoom level.</summary>
    private static double InverseMapScaleAt(int zoomLevel) => 1.0 / WebMercatorUtility.GetGoogleMapScale(zoomLevel);

    /// <summary>Level 3 is out; 4 and everything closer in is in.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(8, true)]
    [InlineData(16, true)]
    public void LabelsAreWrittenOnlyFromZoomLevelFour(int zoomLevel, bool expected)
    {
        WpfTestHost.Run(() =>
        {
            var layer = MgrsGridLayers.Create();

            var labels = layer.Symbolizers.OfType<LabelSymbolizer>().ToList();

            // The square names, and the values on the lines: level along the top and bottom,
            // turned up the sides.
            Assert.Equal(3, labels.Count);

            Assert.Single(labels, label => label.Param!.LabelAngle == -90);

            foreach (var label in labels)
            {
                Assert.Equal(expected, label.Param!.IsInScaleRangeAndSelected(InverseMapScaleAt(zoomLevel)));
            }
        });
    }

    /// <summary>The small digits of a grid value are raised to the top of the large ones, as on a chart.</summary>
    [Fact]
    public void TheSmallDigitsOfAValueAreRaised()
    {
        WpfTestHost.Run(() =>
        {
            var values = MapGridLayers.Create(MapGridDefinition.Utm()).Symbolizers.OfType<LabelSymbolizer>().ToList();

            Assert.NotEmpty(values);

            Assert.All(values, value =>
            {
                Assert.True(value.Param!.IsSmallTextRaised);
                Assert.NotNull(value.Param.SmallTextMarker);
            });
        });
    }

    /// <summary>
    /// From far out the UTM grid has nothing to draw but its zone boundaries, twenty or more of
    /// them on a screen, so the whole layer is switched off below zoom level 5. The graticule is
    /// drawn at every level.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(12, true)]
    public void TheUtmGridIsDrawnOnlyFromZoomLevelFive(int zoomLevel, bool expected)
    {
        WpfTestHost.Run(() =>
        {
            var inverseScale = InverseMapScaleAt(zoomLevel);

            Assert.Equal(expected, MapGridLayers.Create(MapGridDefinition.Utm()).VisibleRange.IsInRange(inverseScale));

            Assert.True(MapGridLayers.Create(MapGridDefinition.Geodetic()).VisibleRange.IsInRange(inverseScale));
        });
    }

    /// <summary>
    /// The lines themselves are not gated: the grid stays on the map at every zoom, it simply
    /// goes unnamed at the far end.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(16)]
    public void TheLinesAreDrawnAtEveryZoomLevel(int zoomLevel)
    {
        WpfTestHost.Run(() =>
        {
            var layer = MgrsGridLayers.Create();

            var strokes = layer.Symbolizers.OfType<SimpleSymbolizer>().ToList();

            Assert.NotEmpty(strokes);

            Assert.All(strokes, stroke => Assert.True(stroke.Param!.IsInScaleRangeAndSelected(InverseMapScaleAt(zoomLevel))));
        });
    }

    /// <summary>
    /// The grid is drawn as lines by the map-grid engine, not as the square polygons it used to be:
    /// a shared edge drawn by both its squares came out twice as dark as the rest.
    /// </summary>
    [Fact]
    public void TheGridIsAMapGridOfTheMgrsKind()
    {
        WpfTestHost.Run(() =>
        {
            var layer = MgrsGridLayers.Create();

            var source = Assert.IsType<IRI.Maptor.Core.Persistence.DataSources.MapGridDataSource>(layer.DataSource);

            Assert.Equal(IRI.Maptor.Core.Spatial.Helpers.MapGrids.MapGridKind.Mgrs, source.Definition.Kind);
        });
    }
}
