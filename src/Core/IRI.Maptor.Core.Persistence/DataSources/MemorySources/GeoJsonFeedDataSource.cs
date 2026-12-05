using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.GeoJsonFormat;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;

namespace IRI.Maptor.Core.Persistence.DataSources;

/// <summary>
/// A GeoJSON file that changes over time (the local copy of a feed): its features can be read again from the file
/// with <see cref="ReloadAsync"/>, replacing the ones it holds. Unlike <see cref="GeoJsonDataSource"/> it accepts a
/// file without features (a feed can be empty for a while) and it is always longitude/latitude on WGS 84, as
/// RFC 7946 says. It only reads the file; fetching a new copy is the caller's job.
/// </summary>
public class GeoJsonFeedDataSource : MemoryDataSource
{
    private const int Wgs84Srid = 4326;

    private readonly string _fileName;

    private GeoJsonFeedDataSource(string fileName, List<Feature<Point>> features)
        : base(features, resetIds: true, kind: DataSourceKind.GeoJson)
    {
        _fileName = fileName;
    }

    public override SourceLocation? Location => new FileLocation { Path = _fileName };

    public override DataSourceKind DataSourceKind => DataSourceKind.GeoJson;

    public override int OriginalSrid => Wgs84Srid;

    /// <summary>How many features it holds now.</summary>
    public int FeatureCount => _webMercatorFeatureSet.Features.Count;

    public override string ToString() => $"{nameof(GeoJsonFeedDataSource)}";

    public static async Task<GeoJsonFeedDataSource> CreateFromFileAsync(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
            throw new FileNotFoundException($"GeoJSON file not found: {fileName}", fileName);

        return new GeoJsonFeedDataSource(fileName, await ReadFeaturesAsync(fileName));
    }

    /// <summary>
    /// Reads the file again and replaces the features with what it holds now. When the file cannot be read or is not
    /// GeoJSON, this throws and the features stay as they were. Edits made to the features are lost: a feed is not
    /// for editing.
    /// </summary>
    public async Task ReloadAsync()
    {
        var features = await ReadFeaturesAsync(_fileName);

        foreach (var feature in features)
            feature.Id = GetNewId();

        var geometryType = features.FirstOrDefault()?.GeometryType ?? GeometryType;

        _webMercatorFeatureSet = FeatureSet<Point>.Create(string.Empty, features);

        // an empty copy keeps the fields and the geometry type the layer already shows
        if (features.Count > 0)
            Fields = _webMercatorFeatureSet.Fields;

        GeometryType = geometryType;

        UpdateExtent();

        UpdateHasPendingChanges();
    }

    private static async Task<List<Feature<Point>>> ReadFeaturesAsync(string fileName)
    {
        var json = await File.ReadAllTextAsync(fileName).ConfigureAwait(false);

        // parsing a large feed takes a while: off the calling thread
        return await Task.Run(() =>
            (GeoJsonFeatureSet.Parse(json).Features ?? [])
                .Select(f => f.AsFeature(true, SrsBases.WebMercator, Wgs84Srid))
                .ToList()).ConfigureAwait(false);
    }
}
