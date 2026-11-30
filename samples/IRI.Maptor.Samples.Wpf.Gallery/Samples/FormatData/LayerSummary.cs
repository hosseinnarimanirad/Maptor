using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf.Layers;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.FormatData;

/// <summary>What the map read into each layer: the format, the number of features, geometry types, CRS and fields.</summary>
public static class LayerSummary
{
    public static async Task<string> DescribeAsync(IEnumerable<ILayer> layers)
    {
        var text = new StringBuilder();

        foreach (var layer in layers)
        {
            var source = layer.DataSource;

            text.AppendLine(layer.LayerName);
            text.AppendLine($"  format: {source?.DataSourceKind}");
            text.AppendLine($"  CRS: EPSG:{source?.OriginalSrid}");

            if (layer is RasterLayer)
            {
                text.AppendLine("  a picture (raster layer)");
            }
            else if (layer is VectorLayer vector)
            {
                // a shapefile layer is read when it is first drawn; read it now to describe it
                if (source is { IsLoaded: false })
                    await source.LoadAsync();

                var features = (await vector.GetFeaturesAsync())?.Features ?? [];

                text.AppendLine($"  features: {features.Count}");
                text.AppendLine($"  geometry: {string.Join(", ", features.Select(f => f.TheGeometry.Type).Distinct())}");

                var fields = features.SelectMany(f => f.Attributes?.Keys ?? Enumerable.Empty<string>()).Distinct().ToList();
                text.AppendLine($"  fields: {(fields.Count == 0 ? "none" : string.Join(", ", fields))}");
            }

            text.AppendLine();
        }

        return text.ToString();
    }
}
