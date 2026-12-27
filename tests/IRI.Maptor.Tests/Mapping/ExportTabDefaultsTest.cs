using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

namespace IRI.Maptor.Tests.Mapping;

public class ExportTabDefaultsTest
{
    /// <summary>GeoJSON is longitude, latitude; written the other way round, the features land far from their place.</summary>
    [Fact]
    public void GeoJsonIsLongitudeFirstByDefault()
    {
        var source = new MemoryDataSource(new List<Geometry<Point>> { Geometry<Point>.Create(100_000, 6_250_000, SridHelper.WebMercator) });

        var layer = new VectorLayer("points", source, new List<ISymbolizer>(), LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);

        Assert.True(new LayerSettings_VectorExportViewModel(null!, layer).IsLongitudeFirst);
    }
}
