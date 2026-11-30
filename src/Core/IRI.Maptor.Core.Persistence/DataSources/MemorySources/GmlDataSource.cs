using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Ogc.GML;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;

namespace IRI.Maptor.Core.Persistence.DataSources;

/// <summary>
/// Memory data source that loads the features of a GML file (a feature collection, see
/// <see cref="GmlFeatureReader"/>). Edits stay in memory: there is no writer for GML feature collections.
/// </summary>
public class GmlDataSource : MemoryDataSource
{
    private readonly string _fileName;

    private readonly int _sourceSrid;

    public override int OriginalSrid => _sourceSrid;

    public override SourceLocation? Location => new FileLocation { Path = _fileName };

    public override DataSourceKind DataSourceKind => DataSourceKind.GML;

    private GmlDataSource(string fileName, List<Feature<Point>> webMercatorFeatures, int sourceSrid)
        : base(webMercatorFeatures, resetIds: true, kind: DataSourceKind.GML)
    {
        _fileName = fileName;

        _sourceSrid = sourceSrid;
    }

    public override string ToString() => $"{nameof(GmlDataSource)}";

    /// <summary>
    /// Reads the file. A geometry's own srsName (or the collection's) wins; <paramref name="fallbackSrid"/> is
    /// used for geometries without one.
    /// </summary>
    /// <exception cref="InvalidOperationException">No feature with a geometry, or a geometry with no known CRS.</exception>
    public static Task<GmlDataSource> CreateFromFileAsync(string fileName, int fallbackSrid)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
            throw new FileNotFoundException($"GML file not found: {fileName}", fileName);

        return Task.Run(() =>
        {
            var features = GmlFeatureReader.ReadFile(fileName, fallbackSrid);

            if (features.Count == 0)
                throw new InvalidOperationException($"No features with a geometry found in GML file: {fileName}");

            if (features.Any(f => f.TheGeometry.Srid <= 0))
                throw new InvalidOperationException("The GML file names no coordinate system; choose one when adding it.");

            var sourceSrid = features[0].TheGeometry.Srid;

            var webMercator = features.Select(f => f.Project(SrsBases.WebMercator)).ToList();

            return new GmlDataSource(fileName, webMercator, sourceSrid);
        });
    }
}
