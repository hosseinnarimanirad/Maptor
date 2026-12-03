using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Add in the attribute table of an empty layer: a layer that cannot say its kind of geometry asks the user and
/// draws what was picked (it used to draw a point); a layer that knows its kind draws that, whatever is passed.
/// </summary>
[Collection(WpfCollection.Name)]
public class EmptyLayerTableAddTest
{
    private static SelectedLayer CreateTable(params Feature<Point>[] features)
    {
        var layer = new VectorLayer("table", new MemoryDataSource(features, resetIds: false), VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        return new SelectedLayer(null!, layer, new List<Field>())
        {
            Features = new ObservableCollection<Feature<Point>>(features),
        };
    }

    // the drawing is cancelled (null), so the check stops at what the table asked the map to draw
    private static List<GeometryType> RecordDrawRequests(SelectedLayer table)
    {
        var asked = new List<GeometryType>();

        table.RequestDrawAsync = type =>
        {
            asked.Add(type);

            return Task.FromResult<Geometry<Point>?>(null);
        };

        return asked;
    }

    [Fact]
    public void AnEmptyLayer_AsksTheKind_AndDrawsWhatWasPicked()
    {
        WpfTestHost.Run(() =>
        {
            var table = CreateTable();

            var asked = RecordDrawRequests(table);

            Assert.True(table.AsksGeometryType);

            // the plain Add has nothing to draw yet
            table.AddCommand.Execute(null);

            Assert.Empty(asked);

            table.AddCommand.Execute(GeometryType.Polygon);

            Assert.Equal([GeometryType.Polygon], asked);
        });
    }

    [Fact]
    public void ALayerThatKnowsItsKind_DoesNotAsk_AndDrawsItsOwn()
    {
        WpfTestHost.Run(() =>
        {
            var point = Geometry<Point>.Create(1, 1, SridHelper.WebMercator).AsFeature();

            var table = CreateTable(point);

            var asked = RecordDrawRequests(table);

            Assert.False(table.AsksGeometryType);

            table.AddCommand.Execute(GeometryType.Polygon);

            Assert.Equal([GeometryType.Point], asked);
        });
    }
}
