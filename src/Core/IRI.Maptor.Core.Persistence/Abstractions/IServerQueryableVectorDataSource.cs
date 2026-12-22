using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Persistence.Abstractions;

/// <summary>
/// A vector source whose features stay on a server and can be queried there (a web layer in Live mode): the
/// attribute table pages, filters, sorts and counts through it instead of loading the whole layer.
/// </summary>
public interface IServerQueryableVectorDataSource : IVectorDataSource
{
    /// <summary>True when queries go to the server; false (e.g. a layer in Cache mode) means: work in memory.</summary>
    bool CanQueryServer { get; }

    /// <summary>
    /// One page of features matching <paramref name="query"/>, in the server's order. The features are the
    /// source's own objects: a feature with pending edits is returned as edited (its local version and status),
    /// and every returned feature can be edited and saved through the source.
    /// </summary>
    Task<FeatureQueryPage> QueryPageAsync(FeatureQueryDto query, CancellationToken cancellationToken = default);

    /// <summary>The distinct values of <paramref name="fieldName"/> over the whole layer (server values; unsaved edits are not included).</summary>
    Task<DistinctValuesDto> GetDistinctValuesAsync(string fieldName, CancellationToken cancellationToken = default);

    /// <summary>The statistics of one attribute over the whole layer, computed by the server (unsaved edits are not included).</summary>
    Task<FieldStatisticsDto> GetFieldStatisticsAsync(string fieldName, CancellationToken cancellationToken = default);

    /// <summary>
    /// The layer's features grouped by <paramref name="fieldName"/>, with the total of <paramref name="sumFieldName"/> (optional)
    /// and of the geodesic <paramref name="measureKind"/> (<see cref="GeometryMeasureKinds"/>; null for none) per group.
    /// </summary>
    Task<GroupStatisticsDto> GetGroupStatisticsAsync(string fieldName, string? sumFieldName, string? measureKind, CancellationToken cancellationToken = default);

    /// <summary>Empty geometries and the per-feature geodesic <paramref name="measureKind"/> (<see cref="GeometryMeasureKinds"/>; null for none).</summary>
    Task<GeometryStatisticsDto> GetGeometryStatisticsAsync(string? measureKind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Some area drawn at the current zoom has more features than the server sends at once, so the map shows
    /// only part of them there: the user should zoom in. Reset when the map changes zoom.
    /// </summary>
    bool IsViewTruncated { get; }

    event EventHandler<bool>? ViewTruncatedChanged;

    /// <summary>
    /// The features already in memory (the tiles fetched so far, or the whole layer once it was read), without
    /// asking the server for more. Includes local edits. Used to check what the user has seen, e.g. geometries.
    /// </summary>
    FeatureSet<Point> GetLoadedFeatures();

    /// <summary>
    /// True when the features fetched for the map hold only the attributes they are drawn with (the application
    /// turned it on): then <see cref="GetLoadedFeatures"/> and a read by box may return features with few
    /// attributes, while a read by geometry, a page and a save always work with all of them. A source that
    /// always holds every attribute keeps the defaults of these three members.
    /// </summary>
    bool CanDrawWithColumns => false;

    /// <summary>The attributes the map draws with now (labels, symbology); null for all of them. See <see cref="CanDrawWithColumns"/>.</summary>
    void SetDrawColumns(IReadOnlyCollection<string>? columns) { }

    /// <summary>
    /// Gives those of <paramref name="features"/> that hold only their draw columns all their attributes, from
    /// the server; the objects stay the same. Throws when the server cannot be asked.
    /// </summary>
    Task CompleteAsync(IReadOnlyCollection<Feature<Point>> features) => Task.CompletedTask;

    /// <summary>
    /// Every feature of the layer for one reader that names the attributes it reads (an analysis, a check):
    /// <paramref name="columns"/> only, null for all of them, an empty list for none. A source that asks the
    /// server returns copies it does not keep, with the unsaved edits applied (a removed feature is left out, a
    /// new one added), so the layer holds no more afterwards than before; they are not for editing. A source
    /// that holds the whole layer returns its own features, with every attribute.
    /// </summary>
    async Task<IReadOnlyList<Feature<Point>>> ReadAllAsync(IReadOnlyCollection<string>? columns, CancellationToken cancellationToken = default)
        => (await GetAsFeatureSetAsync().ConfigureAwait(false)).Features;
}

public class FeatureQueryPage
{
    public IReadOnlyList<Feature<Point>> Features { get; set; } = new List<Feature<Point>>();

    /// <summary>All matching features on the server; set when the query asked for the count.</summary>
    public int? TotalCount { get; set; }

    public int PageIndex { get; set; }

    /// <summary>The page size the server used (it may lower the requested one).</summary>
    public int PageSize { get; set; }
}
