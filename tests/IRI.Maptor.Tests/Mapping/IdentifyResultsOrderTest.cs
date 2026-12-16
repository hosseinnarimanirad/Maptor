using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Identify;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The order of the data layers in the identify results: points, then lines, then polygons, each by name;
/// the drawings group stays last.
/// </summary>
[Collection(WpfCollection.Name)]
public class IdentifyResultsOrderTest
{
    private static (VectorLayer Layer, FeatureSet<Point> Hits) CreateHit(string name, GeometryType type)
    {
        var points = new System.Collections.Generic.List<Point> { new(0, 0), new(10, 0), new(10, 10) };

        var geometry = type switch
        {
            GeometryType.Point => Geometry<Point>.Create(5, 5, SridHelper.WebMercator),
            GeometryType.LineString => Geometry<Point>.CreatePointOrLineString(points, SridHelper.WebMercator),
            _ => Geometry<Point>.CreatePolygon(points, SridHelper.WebMercator)
        };

        // a drawing layer is the simplest VectorLayer to build; its shape follows the geometry
        var layer = DrawingItemLayer.Create(name, geometry.AsFeature(), [])!;

        return (layer, FeatureSet<Point>.Create(name, [layer.Feature!]));
    }

    [Fact]
    public void PointsThenLinesThenPolygonsEachByName()
    {
        WpfTestHost.Run(() =>
        {
            var viewModel = new IdentifyResultsViewModel();

            var drawing = DrawingItemLayer.Create("a drawing", Geometry<Point>.Create(5, 5, SridHelper.WebMercator).AsFeature(), [])!;

            viewModel.Update(new Point(5, 5),
            [
                CreateHit("parcels", GeometryType.Polygon),
                CreateHit("valves", GeometryType.Point),
                CreateHit("pipes", GeometryType.LineString),
                CreateHit("blocks", GeometryType.Polygon),
                CreateHit("risers", GeometryType.Point),
                CreateHit("cables", GeometryType.LineString),
            ],
            [drawing]);

            Assert.Equal(
                ["risers", "valves", "cables", "pipes", "blocks", "parcels"],
                viewModel.Layers.Where(l => !l.IsDrawingGroup).Select(l => l.LayerName));

            Assert.True(viewModel.Layers.Last().IsDrawingGroup);

            // the first point layer's first feature is selected
            Assert.Same(viewModel.Layers[0].Features[0], viewModel.SelectedNode);
        });
    }
}
