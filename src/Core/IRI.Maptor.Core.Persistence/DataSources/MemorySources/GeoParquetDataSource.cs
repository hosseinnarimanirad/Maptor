using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.GeoParquet;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;

namespace IRI.Maptor.Core.Persistence.DataSources;

/// <summary>
/// Memory data source that loads a GeoParquet file (WKB geometry column) and saves edits back to it, in the
/// file's own CRS. The CRS comes from the file's metadata; a file without one is WGS 84 (OGC:CRS84), as the
/// specification says.
/// </summary>
public class GeoParquetDataSource : MemoryDataSource
{
    private readonly string _fileName;

    private readonly int _sourceSrid;

    public override int OriginalSrid => _sourceSrid;

    public override SourceLocation? Location => new FileLocation { Path = _fileName };

    public override DataSourceKind DataSourceKind => DataSourceKind.GeoParquet;

    private GeoParquetDataSource(string fileName, List<Feature<Point>> webMercatorFeatures, int sourceSrid)
        : base(webMercatorFeatures, resetIds: true, kind: DataSourceKind.GeoParquet)
    {
        _fileName = fileName;

        _sourceSrid = sourceSrid;
    }

    public override string ToString() => $"{nameof(GeoParquetDataSource)}";

    public override async Task SaveChangesAsync()
    {
        var featureSet = _webMercatorFeatureSet.Project(_sourceSrid);

        await GeoParquetWriter.WriteFeaturesAsync(_fileName, featureSet.Features);

        _webMercatorFeatureSet.ApplyChanges();

        UpdateHasPendingChanges();
    }

    /// <exception cref="InvalidOperationException">The file has no features, or its CRS is not one Maptor can project.</exception>
    /// <exception cref="NotSupportedException">The geometry column is not WKB (GeoArrow encodings are not read).</exception>
    public static Task<GeoParquetDataSource> CreateFromFileAsync(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
            throw new FileNotFoundException($"GeoParquet file not found: {fileName}", fileName);

        return Task.Run(() =>
        {
            var features = GeoParquetReader.ReadFeatures(fileName).ToList();

            if (features.Count == 0)
                throw new InvalidOperationException($"No features found in GeoParquet file: {fileName}");

            var sourceSrid = features[0].TheGeometry.Srid;

            if (SrsBase.Create(sourceSrid) is null)
                throw new InvalidOperationException($"The coordinate system of the GeoParquet file (EPSG:{sourceSrid}) is not supported.");

            var webMercator = features.Select(f => f.Project(SrsBases.WebMercator)).ToList();

            return new GeoParquetDataSource(fileName, webMercator, sourceSrid);
        });
    }
}
