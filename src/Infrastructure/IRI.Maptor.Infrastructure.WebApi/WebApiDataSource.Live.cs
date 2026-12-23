using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Infrastructure.WebApi;

/// <summary>
/// Live mode (<see cref="WebApiSourceParameter.LoadMode"/> = Live): instead of downloading the whole layer,
/// every read first makes sure the web-mercator tiles covering it are fetched from
/// <see cref="WebApiSourceParameter.QueryUrl"/>, then filters in memory as Cache mode does.
/// <para>
/// Edits keep working while the map moves, because there is one feature set for both: fetched tiles only
/// ever <i>add</i> features to it, matched by id, and a feature already there is never replaced. So a pending
/// edit (Updated, Removed, or New) is never overwritten by the server's copy, also when that copy arrives
/// from a request started before the edit; an edited feature shows at its local geometry, wherever that is;
/// and SaveChangesAsync, which collects the changes from the set, sends edits made anywhere on the map.
/// </para>
/// <para>
/// A tile counts as loaded when it, or a tile that contains it, was fetched completely; a truncated tile
/// (more features than the server's cap) does not, so zooming in fetches its smaller tiles. Fetched
/// features stay until the next <see cref="LoadAsync(CancellationToken)"/>, unless
/// <see cref="WebApiSourceParameter.MaxLiveFeatures"/> is set: see the "Letting go" region.
/// </para>
/// <para>
/// With <see cref="WebApiSourceParameter.DrawColumns"/> the map's tiles bring only the attributes the map
/// draws with, and such a feature is "lean" until its other attributes are needed: see the "Lean features" region.
/// </para>
/// </summary>
public partial class WebApiDataSource : IServerQueryableVectorDataSource
{
    private const double WebMercatorHalfWorld = 20037508.342789244;

    /// <summary>Metres: a box edge this close to a tile's edge is on it. The edges are sums of large numbers, so they are rounded.</summary>
    private const double TileEdgeTolerance = 1e-6;

    /// <summary>The deepest tile level a fetch uses; smaller requests (identify) reuse a tile of this level or above.</summary>
    private const int MaxLiveZoom = 20;

    private enum LiveTileState { Complete, Truncated }

    private readonly record struct LiveTileKey(int Z, int X, int Y)
    {
        public LiveTileKey Parent(int levelsUp) => new(Z - levelsUp, X >> levelsUp, Y >> levelsUp);
    }

    /// <summary>One fetch per tile, shared by every read that needs it; a failed fetch is removed so a later read retries.</summary>
    private readonly ConcurrentDictionary<LiveTileKey, Lazy<Task<LiveTileState>>> _liveTiles = new();

    /// <summary>The fetched features by id, including those since edited or removed, so the server's copy is never added twice.</summary>
    private readonly Dictionary<int, Feature<Point>> _liveById = new();

    /// <summary>Guards the feature set against reads and merges on different threads.</summary>
    private readonly object _liveSync = new();

    /// <summary>Tile fetches in flight (waiting for the gate included); IsFetching while above zero.</summary>
    private int _liveFetchesInFlight;

    private readonly object _liveFetchingSync = new();

    private void ChangeLiveFetches(int delta)
    {
        lock (_liveFetchingSync)
        {
            _liveFetchesInFlight += delta;
            IsFetching = _liveFetchesInFlight > 0;
        }
    }

    /// <summary>
    /// The context the source was created on (the UI thread). Merges run there, as edits do, so a merge never
    /// changes the set while an edit, a save or the renderer is using it.
    /// </summary>
    private readonly SynchronizationContext? _ownerContext = SynchronizationContext.Current;

    /// <summary>True when the source works in Live mode; without a shared client or a query url it falls back to Cache.</summary>
    public bool IsLive =>
        _parameters?.LoadMode == LayerLoadMode.Live
        && _parameters.HttpClient is not null
        && !string.IsNullOrWhiteSpace(_parameters.QueryUrl);

    /// <summary>Some fetched tile had more features than the server's cap: the map shows only part of them until zoomed in.</summary>
    public bool HasTruncatedLiveTiles { get; private set; }

    public override async Task<FeatureSet<Point>> GetAsFeatureSetAsync(BoundingBox boundingBox)
    {
        if (!IsLive)
            return await base.GetAsFeatureSetAsync(boundingBox);

        await EnsureLiveTilesAsync(boundingBox, trackView: false);

        return FilterLive(g => g.Intersects(boundingBox));
    }

    /// <summary>The map's read (the renderer passes the scale): it also tracks whether the drawn area is complete.</summary>
    public override async Task<FeatureSet<Point>> GetAsFeatureSetAsync(double mapScale, BoundingBox boundingBox)
    {
        if (!IsLive)
            return await base.GetAsFeatureSetAsync(mapScale, boundingBox);

        await EnsureLiveTilesAsync(boundingBox, trackView: true);

        var result = FilterLive(g => g.Intersects(boundingBox));

        await TrimLiveAsync();

        return result;
    }

    #region View truncation

    /// <summary>The zoom level of the map's latest read, and its drawn tiles that are incomplete (truncated).</summary>
    private int _viewZoom = -1;

    private readonly HashSet<LiveTileKey> _viewTruncatedTiles = new();

    private bool _isViewTruncated;
    public bool IsViewTruncated
    {
        get => _isViewTruncated;
        private set
        {
            if (_isViewTruncated == value)
                return;

            _isViewTruncated = value;
            ViewTruncatedChanged?.Invoke(this, value);
        }
    }

    public event EventHandler<bool>? ViewTruncatedChanged;

    private void TrackView(int zoom, IReadOnlyList<(LiveTileKey Tile, bool Complete)> tiles)
    {
        lock (_liveSync)
        {
            if (zoom != _viewZoom)
            {
                _viewZoom = zoom;
                _viewTruncatedTiles.Clear();
            }

            foreach (var (tile, complete) in tiles)
            {
                if (complete)
                    _viewTruncatedTiles.Remove(tile);
                else
                    _viewTruncatedTiles.Add(tile);
            }
        }

        IsViewTruncated = _viewTruncatedTiles.Count > 0;
    }

    #endregion

    /// <summary>Best effort, after the start: "zoom to layer" needs the extent of features not loaded yet.</summary>
    private async Task LoadLiveExtentAsync()
    {
        try
        {
            var url = $"{_parameters.QueryUrl!.TrimEnd('/')}/Extent";

            var response = await Task.Run(() => HttpTransport.GetJsonStreamAsync<LayerExtentDto>(
                _parameters.HttpClient!, url, _parameters.BearerToken, _parameters.Headers));

            if (!response.IsSuccess || response.Result is not { MinX: double minX, MinY: double minY, MaxX: double maxX, MaxY: double maxY })
                return;

            var lowerLeft = MapProjects.GeodeticWgs84ToWebMercator(new Point(minX, minY));
            var upperRight = MapProjects.GeodeticWgs84ToWebMercator(new Point(maxX, maxY));

            var extent = new BoundingBox(lowerLeft.X, lowerLeft.Y, upperRight.X, upperRight.Y);

            await RunOnOwnerContextAsync(() => WebMercatorExtent = WebMercatorExtent.IsNaN()
                ? extent
                : BoundingBox.GetMergedBoundingBox(new[] { WebMercatorExtent, extent }));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Extent of '{_parameters.QueryUrl}' failed: {ex.Message}");
        }
    }

    /// <summary>The attribute table pages on the server in Live mode; in Cache mode it works in memory.</summary>
    public bool CanQueryServer => IsLive;

    public async Task<FeatureQueryPage> QueryPageAsync(FeatureQueryDto query, CancellationToken cancellationToken = default)
    {
        if (!IsLive)
            throw new InvalidOperationException("Server queries need Live mode.");

        var stopwatch = Stopwatch.StartNew();

        var (page, features) = await Task.Run(async () =>
        {
            var response = await WebApiInfrastructure.QueryFeaturesAsync(
                _parameters.HttpClient!, _parameters.QueryUrl!, query, _parameters.BearerToken, _parameters.Headers, cancellationToken);

            if (!response.IsSuccess || response.Result is null)
                throw new Exception(response.Error?.Detail ?? response.Error?.Title ?? "no answer");

            return (response.Result, ToWebMercatorFeatures(response.Result));
        }, cancellationToken);

        // The source's own objects, in the server's order: a feature already known (edited or not) is
        // returned as it is here, an unknown one joins the set so that it can be edited and saved.
        var canonical = new List<Feature<Point>>(features.Count);

        var lean = IsLeanAnswer(page, query);

        await RunOnOwnerContextAsync(() => MergeLive(features, canonical, lean));

        await TrimLiveAsync();

        Trace.TraceInformation($"Live page {query.PageIndex} ({canonical.Count} rows, total {page.TotalCount?.ToString() ?? "-"}) of '{_parameters.QueryUrl}' in {stopwatch.ElapsedMilliseconds} ms");

        return new FeatureQueryPage
        {
            Features = canonical,
            TotalCount = page.TotalCount,
            PageIndex = page.PageIndex ?? query.PageIndex ?? 0,
            PageSize = page.PageSize ?? query.PageSize,
        };
    }

    public async Task<DistinctValuesDto> GetDistinctValuesAsync(string fieldName, CancellationToken cancellationToken = default)
    {
        if (!IsLive)
            throw new InvalidOperationException("Server queries need Live mode.");

        return await GetFromQueryUrlAsync<DistinctValuesDto>($"Distinct/{Uri.EscapeDataString(fieldName)}", cancellationToken);
    }

    public Task<FieldStatisticsDto> GetFieldStatisticsAsync(string fieldName, CancellationToken cancellationToken = default)
        => GetFromQueryUrlAsync<FieldStatisticsDto>($"Statistics/Field/{Uri.EscapeDataString(fieldName)}", cancellationToken);

    public Task<GroupStatisticsDto> GetGroupStatisticsAsync(string fieldName, string? sumFieldName, string? measureKind, CancellationToken cancellationToken = default)
        => GetFromQueryUrlAsync<GroupStatisticsDto>(
            $"Statistics/Group/{Uri.EscapeDataString(fieldName)}{QueryString(("sumField", sumFieldName), ("measure", measureKind))}", cancellationToken);

    public Task<GeometryStatisticsDto> GetGeometryStatisticsAsync(string? measureKind, CancellationToken cancellationToken = default)
        => GetFromQueryUrlAsync<GeometryStatisticsDto>($"Statistics/Geometry{QueryString(("measure", measureKind))}", cancellationToken);

    /// <summary>A GET on the layer's query url (Live mode only); a refusal or no answer throws with the server's message.</summary>
    private async Task<T> GetFromQueryUrlAsync<T>(string relativePath, CancellationToken cancellationToken) where T : class
    {
        if (!IsLive)
            throw new InvalidOperationException("Server queries need Live mode.");

        var url = $"{_parameters.QueryUrl!.TrimEnd('/')}/{relativePath}";

        var response = await Task.Run(() => HttpTransport.GetJsonStreamAsync<T>(
            _parameters.HttpClient!, url, _parameters.BearerToken, _parameters.Headers, cancellationToken), cancellationToken);

        if (!response.IsSuccess || response.Result is null)
            throw new Exception(response.Error?.Detail ?? response.Error?.Title ?? "no answer");

        return response.Result;
    }

    private static string QueryString(params (string Name, string? Value)[] parameters)
    {
        var present = parameters.Where(p => !string.IsNullOrWhiteSpace(p.Value)).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}").ToList();

        return present.Count == 0 ? string.Empty : "?" + string.Join("&", present);
    }

    /// <summary>Starts Live mode: one 1-row query gives the fields and the geometry type; no features are kept yet.</summary>
    private async Task LoadLiveAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        _liveTiles.Clear();

        var response = await WebApiInfrastructure.QueryFeaturesAsync(
            _parameters.HttpClient!,
            _parameters.QueryUrl!,
            new FeatureQueryDto { PageIndex = 0, PageSize = 1 },
            _parameters.BearerToken,
            _parameters.Headers,
            cancellationToken);

        if (!response.IsSuccess || response.Result is null)
            throw new Exception($"Starting Live mode failed for '{_parameters.QueryUrl}': {response.Error?.Detail ?? response.Error?.Title}");

        var probe = ToWebMercatorFeatures(response.Result);

        var fields = response.Result.Fields ?? Field.FromDictionary(probe.FirstOrDefault()?.Attributes);

        // no feature to tell the kind of geometry: the layer definition says it, when the application gave it
        var geometryType = probe.FirstOrDefault()?.GeometryType ?? _parameters.GeometryType;

        lock (_liveSync)
        {
            _liveById.Clear();
            _liveLean.Clear();
            _liveHolds.Clear();
            _liveDropped.Clear();

            _webMercatorFeatureSet = FeatureSet<Point>.CreateEmpty(SridHelper.WebMercator, geometryType ?? Core.Common.Enums.GeometryType.None, fields);
        }

        Fields = fields;
        GeometryType = geometryType;
        WebMercatorExtent = BoundingBox.NaN;
        HasTruncatedLiveTiles = false;

        lock (_liveSync)
        {
            _viewZoom = -1;
            _viewTruncatedTiles.Clear();
        }

        _liveFullyLoaded = false;

        IsViewTruncated = false;

        _ = LoadLiveExtentAsync();

        UpdateHasPendingChanges();

        Trace.TraceInformation($"Live mode for '{_parameters.QueryUrl}': {fields?.Count ?? 0} fields, {geometryType}, started in {stopwatch.ElapsedMilliseconds} ms");
    }

    private async Task<FeatureSet<Point>> GetLiveAsync(Geometry<Point>? geometry)
    {
        // nothing is let go while a read by geometry or of the whole layer gathers its features
        Interlocked.Increment(ref _liveGatheringReads);

        FeatureSet<Point> result;

        try
        {
            result = await GetLiveCoreAsync(geometry);
        }
        finally
        {
            Interlocked.Decrement(ref _liveGatheringReads);
        }

        // the whole layer was read for this reader only: what the map does not show is let go again
        if (geometry is null || geometry.IsNullOrEmpty())
            await TrimLiveAsync();

        return result;
    }

    private async Task<FeatureSet<Point>> GetLiveCoreAsync(Geometry<Point>? geometry)
    {
        var hasGeometry = geometry is not null && !geometry.IsNullOrEmpty();
        var hasFilter = FilterGeometry is not null && !FilterGeometry.IsNullOrEmpty();

        // No geometry: the whole layer (an export), complete. Without a limit on what the layer holds it is fetched
        // once and then held as in Cache mode; with one, the reader gets a list of its own and the layer lets go.
        if (!hasGeometry)
        {
            await EnsureAllLiveAsync();

            if (!hasFilter)
            {
                if (!_liveFullyLoaded)
                    return FilterLive(_ => true);

                lock (_liveSync)
                    return _webMercatorFeatureSet;
            }

            return FilterLive(g => g.Intersects(FilterGeometry!));
        }

        // A drawn selection or an identify: its tiles, and when some are truncated (a large area), all of its box.
        var box = geometry!.GetBoundingBox();

        if (!await EnsureLiveTilesAsync(box, trackView: false))
            await FetchAllLiveAsync(box);

        var result = hasFilter
            ? FilterLive(g => g.Intersects(FilterGeometry!) && g.Intersects(geometry))
            : FilterLive(g => g.Intersects(geometry));

        // what is read by geometry is shown, selected or edited: it needs all its attributes
        await CompleteLiveReadAsync(result.Features, box);

        return result;
    }

    public FeatureSet<Point> GetLoadedFeatures()
    {
        lock (_liveSync)
            return _webMercatorFeatureSet ?? FeatureSet<Point>.Empty;
    }

    private FeatureSet<Point> FilterLive(Predicate<Geometry<Point>> predicate)
    {
        lock (_liveSync)
            return _webMercatorFeatureSet.FilterByGeometry(predicate);
    }

    #region Tiles

    /// <summary>True when every covering tile is complete (or the whole layer is loaded).</summary>
    private async Task<bool> EnsureLiveTilesAsync(BoundingBox webMercatorBox, bool trackView)
    {
        if (webMercatorBox.IsNaN())
            return true;

        var zoom = ChooseZoom(webMercatorBox);

        if (trackView)
            Volatile.Write(ref _liveAskedZoom, zoom);

        var tiles = CoveringTiles(webMercatorBox, zoom).ToList();

        var complete = _liveFullyLoaded
            ? tiles.Select(_ => true).ToArray()
            : await Task.WhenAll(tiles.Select(tile => EnsureTileAsync(tile, trackView)));

        if (trackView)
            TrackView(zoom, tiles.Select((tile, i) => (tile, complete[i])).ToList());

        return complete.All(c => c);
    }

    #region Whole layer and large areas

    /// <summary>
    /// Set once the whole layer has been fetched and is kept: from then on no tile is fetched (the layer is as in
    /// Cache mode). Never set for a layer that lets features go (<see cref="LetsLiveFeaturesGo"/>).
    /// </summary>
    private bool _liveFullyLoaded;

    private Lazy<Task>? _liveFullLoad;

    private Task EnsureAllLiveAsync()
    {
        if (_liveFullyLoaded)
            return Task.CompletedTask;

        var load = _liveFullLoad ??= new Lazy<Task>(async () =>
        {
            try
            {
                await FetchAllLiveAsync(null);

                if (!LetsLiveFeaturesGo)
                {
                    _liveFullyLoaded = true;
                    IsViewTruncated = false;
                }
            }
            finally
            {
                _liveFullLoad = null;
            }
        });

        return load.Value;
    }

    /// <summary>
    /// Every feature of the layer, or of <paramref name="webMercatorBox"/>, in chunks of the server's extent cap
    /// (Id > the last id, ordered by id), merged as tiles are: pending edits are kept. The layer is busy meanwhile.
    /// </summary>
    private async Task FetchAllLiveAsync(BoundingBox? webMercatorBox)
    {
        Interlocked.Increment(ref _liveGatheringReads);

        try
        {
            await QueryAllLiveAsync(webMercatorBox, null, features => RunOnOwnerContextAsync(() => MergeLive(features)), CancellationToken.None);
        }
        finally
        {
            Interlocked.Decrement(ref _liveGatheringReads);
        }
    }

    /// <summary>
    /// The server's features of the layer, or of <paramref name="webMercatorBox"/>, with <paramref name="columns"/>
    /// (null for all), chunk by chunk to <paramref name="onChunk"/>. It only asks: what is done with a chunk
    /// (merged into the layer, or gathered for one reader) is the caller's.
    /// </summary>
    private async Task QueryAllLiveAsync(BoundingBox? webMercatorBox, List<string>? columns, Func<List<Feature<Point>>, Task> onChunk, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        var query = new FeatureQueryDto { Columns = columns };

        if (webMercatorBox is BoundingBox box)
        {
            var lowerLeft = MapProjects.WebMercatorToGeodeticWgs84(new Point(box.XMin, box.YMin));
            var upperRight = MapProjects.WebMercatorToGeodeticWgs84(new Point(box.XMax, box.YMax));

            (query.MinX, query.MinY, query.MaxX, query.MaxY) = (lowerLeft.X, lowerLeft.Y, upperRight.X, upperRight.Y);
        }

        var keyField = LiveKeyField;

        IsProcessing = true;

        try
        {
            int? lastId = null;
            int total = 0, chunks = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                query.Filters = lastId is null
                    ? null
                    : new List<FeatureFilterDto> { new() { Field = keyField, Operator = FeatureFilterOperator.Gt, Value = lastId.Value } };

                var (page, features) = await Task.Run(async () =>
                {
                    var response = await WebApiInfrastructure.QueryFeaturesAsync(
                        _parameters.HttpClient!, _parameters.QueryUrl!, query, _parameters.BearerToken, _parameters.Headers);

                    if (!response.IsSuccess || response.Result is null)
                        throw new Exception(response.Error?.Detail ?? response.Error?.Title ?? "no answer");

                    return (response.Result, ToWebMercatorFeatures(response.Result));
                });

                await onChunk(features);

                total += features.Count;
                chunks++;

                if (!page.Truncated || page.Rows.Count == 0)
                    break;

                lastId = page.Rows.Max(r => r.Id);
            }

            Trace.TraceInformation($"Live {(webMercatorBox is null ? "whole layer" : "area")} of '{_parameters.QueryUrl}'{(columns is null ? "" : $", {columns.Count} columns")}: {total} features in {chunks} requests, {stopwatch.ElapsedMilliseconds} ms");
        }
        finally
        {
            IsProcessing = false;
        }
    }

    /// <summary>
    /// The whole layer for one reader, with the attributes it names: asked from the server and handed over, never
    /// merged into the layer, so the layer holds nothing more afterwards. Unsaved edits are applied to the copies.
    /// </summary>
    public async Task<IReadOnlyList<Feature<Point>>> ReadAllAsync(IReadOnlyCollection<string>? columns, CancellationToken cancellationToken = default)
    {
        // a layer that holds everything answers from memory, as a Cache layer does
        if (!IsLive || _liveFullyLoaded)
            return (await GetAsFeatureSetAsync((Geometry<Point>?)null)).Features;

        // the server refuses a name the layer does not have
        var asked = columns is null || Fields is null
            ? null
            : Fields.Select(f => f.Name).Where(name => columns.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();

        var result = new List<Feature<Point>>();

        await QueryAllLiveAsync(null, asked, features =>
        {
            result.AddRange(features);

            return Task.CompletedTask;
        }, cancellationToken);

        await RunOnOwnerContextAsync(() => ApplyPendingLive(result, asked));

        if (FilterGeometry is not null && !FilterGeometry.IsNullOrEmpty())
            result.RemoveAll(f => f.TheGeometry is null || !f.TheGeometry.Intersects(FilterGeometry));

        return result;
    }

    /// <summary>
    /// Makes <paramref name="serverFeatures"/> what the user sees: a feature removed here leaves, one changed here
    /// is replaced by a copy with its geometry and its values, and the new ones are added. Call under the lock.
    /// </summary>
    private void ApplyPendingLive(List<Feature<Point>> serverFeatures, List<string>? asked)
    {
        var changed = new Dictionary<int, Feature<Point>>();
        var added = new List<Feature<Point>>();

        foreach (var feature in _webMercatorFeatureSet.GetAllFeatures())
        {
            if (feature.Status == FeatureStatus.New)
                added.Add(feature);
            else if (feature.Status == FeatureStatus.Updated || feature.Status == FeatureStatus.Removed)
                changed[feature.Id] = feature;
        }

        if (changed.Count > 0)
        {
            for (int i = 0; i < serverFeatures.Count; i++)
            {
                if (changed.TryGetValue(serverFeatures[i].Id, out var held))
                    serverFeatures[i] = held.Status == FeatureStatus.Removed ? null! : PendingCopy(held, serverFeatures[i].Attributes, asked);
            }

            serverFeatures.RemoveAll(f => f is null);
        }

        serverFeatures.AddRange(added.Select(f => PendingCopy(f, null, asked)));
    }

    /// <summary>The server's values of the asked columns with the held feature's own values and geometry over them.</summary>
    private static Feature<Point> PendingCopy(Feature<Point> held, Dictionary<string, object>? serverAttributes, List<string>? asked)
    {
        var attributes = serverAttributes is null ? new Dictionary<string, object>() : new Dictionary<string, object>(serverAttributes);

        foreach (var pair in held.Attributes ?? new Dictionary<string, object>())
        {
            if (asked is null || attributes.ContainsKey(pair.Key) || asked.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
                attributes[pair.Key] = pair.Value;
        }

        return new Feature<Point>(held.TheGeometry, attributes) { Id = held.Id };
    }

    /// <summary>
    /// Map search in Live mode: the server's matches (up to one page, 1,000), as the source's own objects,
    /// plus the unsaved new features matching here (the server does not have them yet).
    /// </summary>
    private async Task<FeatureSet<Point>> LiveSearchAsync(string searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
            return FeatureSet<Point>.Empty;

        var page = await QueryPageAsync(new FeatureQueryDto { SearchText = searchText, PageIndex = 0, PageSize = 1000 });

        var lower = searchText.Trim().ToLowerInvariant();

        List<Feature<Point>> matching;

        lock (_liveSync)
        {
            var added = _webMercatorFeatureSet.Features.Where(f => f.Status == FeatureStatus.New &&
                f.Attributes?.Values.Any(v => v is string s && s.ToLowerInvariant().Contains(lower)) == true);

            matching = page.Features.Where(f => f.Status != FeatureStatus.Removed && f.Status != FeatureStatus.CanceledNew).Concat(added).ToList();
        }

        if (matching.Count == 0)
            return FeatureSet<Point>.Empty;

        var result = FeatureSet<Point>.Create(string.Empty, matching);

        result.Fields = Fields;

        return result;
    }

    #endregion

    /// <summary>
    /// True when the tile's features are all here (it or a tile containing it was fetched completely); false
    /// when they were truncated. Never throws: a tile that fails is logged and left out (and counts as
    /// complete, since too many features is not the problem), so the rest of the map still draws.
    /// </summary>
    private async Task<bool> EnsureTileAsync(LiveTileKey tile, bool forView)
    {
        // Already loaded: this tile or a tile containing it, fetched completely (in flight: wait for it).
        for (int levelsUp = 0; levelsUp <= tile.Z; levelsUp++)
        {
            if (!_liveTiles.TryGetValue(tile.Parent(levelsUp), out var existing))
                continue;

            try
            {
                if (await existing.Value == LiveTileState.Complete)
                {
                    TouchLiveTile(tile.Parent(levelsUp));

                    return true;
                }
            }
            catch
            {
                // That fetch failed; it removes itself and the loop goes on.
            }
        }

        var fetch = _liveTiles.GetOrAdd(tile, key => new Lazy<Task<LiveTileState>>(() => FetchTileAsync(key, forView)));

        try
        {
            var state = await fetch.Value;

            TouchLiveTile(tile);

            return state == LiveTileState.Complete;
        }
        catch (Exception ex)
        {
            _liveTiles.TryRemove(new KeyValuePair<LiveTileKey, Lazy<Task<LiveTileState>>>(tile, fetch));

            Trace.TraceWarning($"Live tile {tile} of '{_parameters.QueryUrl}' failed: {ex.Message}");

            return true;
        }
    }

    private async Task<LiveTileState> FetchTileAsync(LiveTileKey tile, bool forView)
    {
        ChangeLiveFetches(+1);

        try
        {
            return await FetchTileCoreAsync(tile, forView);
        }
        finally
        {
            ChangeLiveFetches(-1);
        }
    }

    /// <summary>The zoom level of the map's latest read, known as soon as that read starts.</summary>
    private int _liveAskedZoom = -1;

    private async Task<LiveTileState> FetchTileCoreAsync(LiveTileKey tile, bool forView)
    {
        var box = TileBox(tile);

        var stopwatch = Stopwatch.StartNew();

        // the columns this fetch asks for: the setting may change while it is on its way
        var drawColumns = _parameters.DrawColumns?.ToList();

        var lean = false;

        // Download and parsing off the UI thread; only the merge comes back to it.
        var (page, features) = await Task.Run(async () =>
        {
            var lowerLeft = MapProjects.WebMercatorToGeodeticWgs84(new Point(box.XMin, box.YMin));
            var upperRight = MapProjects.WebMercatorToGeodeticWgs84(new Point(box.XMax, box.YMax));

            var query = new FeatureQueryDto { MinX = lowerLeft.X, MinY = lowerLeft.Y, MaxX = upperRight.X, MaxY = upperRight.Y, Columns = drawColumns };

            await _loadGate.WaitAsync();

            // The map has left this tile's zoom level while the tile waited: the tiles of the level it shows now
            // go first. The tile is still fetched after them, not given up: a read may be waiting for it.
            if (forView && tile.Z != Volatile.Read(ref _liveAskedZoom))
            {
                _loadGate.Release();

                await _loadGate.WaitAsync();
            }

            try
            {
                var response = await WebApiInfrastructure.QueryFeaturesAsync(
                    _parameters.HttpClient!, _parameters.QueryUrl!, query, _parameters.BearerToken, _parameters.Headers);

                if (!response.IsSuccess || response.Result is null)
                    throw new Exception(response.Error?.Detail ?? response.Error?.Title ?? "no answer");

                lean = IsLeanAnswer(response.Result, query);

                return (response.Result, ToWebMercatorFeatures(response.Result));
            }
            finally
            {
                _loadGate.Release();
            }
        });

        var added = 0;

        await RunOnOwnerContextAsync(() => added = MergeLive(features, lean: lean, tile: tile));

        if (page.Truncated)
            HasTruncatedLiveTiles = true;

        Trace.TraceInformation($"Live tile {tile} of '{_parameters.QueryUrl}': {features.Count} features ({added} new){(page.Truncated ? ", TRUNCATED" : "")} in {stopwatch.ElapsedMilliseconds} ms");

        return page.Truncated ? LiveTileState.Truncated : LiveTileState.Complete;
    }

    /// <summary>
    /// Adds the features not known yet; a known feature, edited or not, keeps its object and state. With
    /// <paramref name="canonical"/>, also lists the source's object for every input feature, in input order.
    /// <paramref name="lean"/> says the input holds only part of the attributes: a new feature is then noted as
    /// lean, and a known lean feature takes from the input the attributes it does not hold yet (all of them, and
    /// it stops being lean, when the input is not lean). <paramref name="tile"/> is the fetched tile the input
    /// is the answer for; without it the input counts as rows (see the "Letting go" region).
    /// </summary>
    private int MergeLive(List<Feature<Point>> features, List<Feature<Point>>? canonical = null, bool lean = false, LiveTileKey? tile = null)
    {
        var fresh = new List<Feature<Point>>();

        foreach (var feature in features)
        {
            if (_liveById.TryGetValue(feature.Id, out var known))
            {
                if (_liveLean.Contains(known.Id))
                {
                    AddMissingAttributes(known, feature);

                    if (!lean)
                        _liveLean.Remove(known.Id);
                }

                canonical?.Add(known);
                continue;
            }

            _liveById[feature.Id] = feature;
            fresh.Add(feature);
            canonical?.Add(feature);

            if (lean)
                _liveLean.Add(feature.Id);
        }

        if (LetsLiveFeaturesGo)
        {
            if (tile is LiveTileKey fetched)
                _liveHolds.HoldTile(fetched, features.Select(f => f.Id));
            else
                _liveHolds.HoldRows(features.Select(f => f.Id));
        }

        if (fresh.Count == 0)
            return 0;

        _webMercatorFeatureSet.Attach(fresh);

        if (GeometryType is null)
        {
            GeometryType = fresh[0].GeometryType;
            _webMercatorFeatureSet.GeometryType = fresh[0].GeometryType;
        }

        var freshExtent = BoundingBox.GetMergedBoundingBox(fresh.Select(f => f.TheGeometry.GetBoundingBox()));

        WebMercatorExtent = WebMercatorExtent.IsNaN()
            ? freshExtent
            : BoundingBox.GetMergedBoundingBox(new[] { WebMercatorExtent, freshExtent });

        return fresh.Count;
    }

    /// <summary>After a save: new features now carry their server ids, so a tile fetched later does not add them again.</summary>
    protected void RegisterSavedLiveFeatures()
    {
        if (!IsLive)
            return;

        lock (_liveSync)
        {
            var saved = new List<int>();

            foreach (var feature in _webMercatorFeatureSet.GetAllFeatures())
            {
                if (_liveById.TryAdd(feature.Id, feature))
                    saved.Add(feature.Id);
            }

            // no tile brought them: they stay as rows do
            if (LetsLiveFeaturesGo)
                _liveHolds.HoldRows(saved);
        }
    }

    /// <summary>Before a save is applied: the features it deleted leave the id index (they leave the set with the save).</summary>
    protected void ForgetRemovedLiveFeatures()
    {
        if (!IsLive)
            return;

        lock (_liveSync)
        {
            foreach (var feature in _webMercatorFeatureSet.GetAllFeatures())
            {
                if (feature.Status == FeatureStatus.Removed && _liveById.TryGetValue(feature.Id, out var known) && ReferenceEquals(known, feature))
                {
                    _liveById.Remove(feature.Id);
                    _liveLean.Remove(feature.Id);
                }
            }
        }
    }

    /// <summary>
    /// Live mode holds only what was fetched so far, so a feature from elsewhere (a search hit in an area the
    /// map has not shown) may be unknown: those are asked from the server by id and join the set exactly as
    /// tile and table-page features do, which makes them the source's own. One the server does not answer
    /// with (or a failed request) is returned as it came.
    /// </summary>
    public override async Task<IReadOnlyList<Feature<Point>>> GetOwnFeaturesAsync(IReadOnlyList<Feature<Point>> features)
    {
        if (!IsLive)
            return await base.GetOwnFeaturesAsync(features);

        List<Feature<Point>> own;
        List<int> missingIds;

        lock (_liveSync)
        {
            own = _webMercatorFeatureSet.GetOwnFeatures(features);

            missingIds = own.Where(f => !_webMercatorFeatureSet.Contains(f)).Select(f => f.Id).Distinct().ToList();
        }

        if (missingIds.Count == 0)
        {
            await CompleteLiveAsync(own, required: false);

            return own;
        }

        var fetched = new Dictionary<int, Feature<Point>>();

        try
        {
            await QueryLiveByIdsAsync(missingIds, fetched);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Features by id of '{_parameters.QueryUrl}' failed: {ex.Message}");
        }

        lock (_liveSync)
            own = own.Select(f => !_webMercatorFeatureSet.Contains(f) && fetched.TryGetValue(f.Id, out var known) ? known : f).ToList();

        // the source's own features are handed out to be shown or edited: with all their attributes
        await CompleteLiveAsync(own, required: false);

        return own;
    }

    /// <summary>The name of the id column, as the layer's fields spell it.</summary>
    private string LiveKeyField => Fields?.FirstOrDefault(f => string.Equals(f.Name, "Id", StringComparison.OrdinalIgnoreCase))?.Name ?? "Id";

    /// <summary>
    /// Asks the server for the features with these ids, all attributes, in chunks (the server refuses an 'In' of
    /// more than 1,000 values), and merges them as a table page is merged. <paramref name="into"/> gets the
    /// source's object per id; on a failure it keeps what arrived before it.
    /// </summary>
    private async Task QueryLiveByIdsAsync(IReadOnlyList<int> ids, Dictionary<int, Feature<Point>>? into = null)
    {
        const int chunkSize = 200;

        var keyField = LiveKeyField;

        for (int i = 0; i < ids.Count; i += chunkSize)
        {
            var chunk = ids.Skip(i).Take(chunkSize).ToList();

            var page = await QueryPageAsync(new FeatureQueryDto
            {
                Filters = new List<FeatureFilterDto> { new() { Field = keyField, Operator = FeatureFilterOperator.In, Values = chunk.Cast<object?>().ToList() } },
                PageIndex = 0,
                PageSize = chunk.Count,
            });

            if (into is null)
                continue;

            foreach (var feature in page.Features)
                into[feature.Id] = feature;
        }
    }

    #region Lean features

    /// <summary>
    /// The ids of the features that hold only part of their attributes: fetched for the map with
    /// <see cref="WebApiSourceParameter.DrawColumns"/>. Guarded by <see cref="_liveSync"/>. A feature leaves it
    /// when the server's full row arrives: a table page, a read by geometry, the whole layer, or a save.
    /// </summary>
    private readonly HashSet<int> _liveLean = new();

    public bool CanDrawWithColumns => IsLive && _parameters.LeanMapFeatures;

    public Task CompleteAsync(IReadOnlyCollection<Feature<Point>> features) => CompleteLiveAsync(features, required: true);

    /// <summary>
    /// A lean feature moved on the map (dragged, aligned, fixed by a topology rule) is asked for its other
    /// attributes at once, so whatever lists the pending changes shows them; the save asks again if this failed.
    /// </summary>
    public override bool UpdateGeometry(Feature<Point> feature, Geometry<Point> newGeometry)
    {
        TakeBackLive(feature);

        var updated = base.UpdateGeometry(feature, newGeometry);

        if (updated && IsLive)
            _ = CompleteLiveAsync(new[] { feature }, required: false);

        return updated;
    }

    /// <summary>Above this many lean features in one read by geometry, its whole box is fetched instead of the features by id.</summary>
    private const int MaxLeanFeaturesCompletedById = 2000;

    /// <summary>
    /// Changes the attributes the map's tiles bring (<see cref="WebApiSourceParameter.DrawColumns"/>), e.g. when
    /// the layer is labelled or styled by another column. When a column is asked that fetched tiles do not
    /// carry, the tiles are asked again as the map needs them and known lean features take the new column.
    /// </summary>
    public void SetDrawColumns(IReadOnlyCollection<string>? columns)
    {
        var before = _parameters.DrawColumns;

        var now = columns?.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        _parameters.DrawColumns = now;

        if (before is null)
            return;

        if (now is null || now.Any(column => !before.Contains(column, StringComparer.OrdinalIgnoreCase)))
            _liveTiles.Clear();
    }

    /// <summary>The answer holds only the asked columns (a server that does not know the column list answers with all of them).</summary>
    private static bool IsLeanAnswer(FeaturePageDto page, FeatureQueryDto query)
        => query.Columns is not null && page.Columns.Count <= query.Columns.Count + 1;

    /// <summary>Gives a lean feature the attributes it does not hold; what it holds, edited or not, is kept.</summary>
    private static void AddMissingAttributes(Feature<Point> known, Feature<Point> from)
    {
        if (from.Attributes is null)
            return;

        known.Attributes ??= new Dictionary<string, object>();

        foreach (var pair in from.Attributes)
        {
            known.Attributes.TryAdd(pair.Key, pair.Value);

            // the version before a pending edit lacks them too, and they were not edited
            known.OldVersion?.Attributes?.TryAdd(pair.Key, pair.Value);
        }
    }

    /// <summary>
    /// Makes the lean ones among <paramref name="features"/> complete: their rows are asked from the server by
    /// id. A feature the server no longer has stays as it is. When <paramref name="required"/> is false a
    /// failed request is logged and the features stay lean; otherwise it throws.
    /// </summary>
    private async Task CompleteLiveAsync(IEnumerable<Feature<Point>> features, bool required)
    {
        var ids = LeanIdsOf(features);

        if (ids.Count == 0)
            return;

        try
        {
            await QueryLiveByIdsAsync(ids);
        }
        catch (Exception ex) when (!required)
        {
            Trace.TraceWarning($"Attributes of {ids.Count} features of '{_parameters.QueryUrl}' failed: {ex.Message}");
        }
    }

    /// <summary>The same for the result of a read by geometry: many lean features are fetched by their box, not by id.</summary>
    private async Task CompleteLiveReadAsync(IEnumerable<Feature<Point>> features, BoundingBox webMercatorBox)
    {
        if (LeanIdsOf(features).Count <= MaxLeanFeaturesCompletedById)
        {
            await CompleteLiveAsync(features, required: false);

            return;
        }

        try
        {
            await FetchAllLiveAsync(webMercatorBox);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Attributes of an area of '{_parameters.QueryUrl}' failed: {ex.Message}");
        }
    }

    private List<int> LeanIdsOf(IEnumerable<Feature<Point>> features)
    {
        lock (_liveSync)
        {
            if (_liveLean.Count == 0)
                return new List<int>();

            return features.Where(f => f is not null && _liveLean.Contains(f.Id)).Select(f => f.Id).Distinct().ToList();
        }
    }

    /// <summary>
    /// Before a save: a changed feature that is still lean (its geometry was moved on the map, or it was
    /// deleted there) gets its other attributes first, so the save never sends a row with attributes missing.
    /// Throws when the server cannot be asked: the save must not go on.
    /// </summary>
    protected Task CompleteChangedLiveFeaturesAsync()
    {
        if (!IsLive)
            return Task.CompletedTask;

        List<Feature<Point>> changed;

        lock (_liveSync)
            changed = _webMercatorFeatureSet.GetAllFeatures().Where(f => f.Status is FeatureStatus.Updated or FeatureStatus.Removed).ToList();

        return CompleteLiveAsync(changed, required: true);
    }

    #endregion

    #region Letting go

    /// <summary>The most recent rows (features read for a table page or by id, not held by a tile) that stay.</summary>
    private const int MaxLiveRows = 5000;

    /// <summary>The tiles used last that are never let go: more than a large screen shows at once.</summary>
    private const int LiveTilesAlwaysKept = 256;

    private static readonly object DroppedLean = new(), DroppedComplete = new();

    /// <summary>Why each feature is still held; guarded by <see cref="_liveSync"/>.</summary>
    private readonly LiveFeatureHolds<LiveTileKey> _liveHolds = new();

    /// <summary>
    /// The feature objects let go, for as long as someone else still has them (weak: it keeps none alive), each
    /// with whether it was lean. So an edit through such an object can take it back instead of being lost.
    /// </summary>
    private readonly ConditionalWeakTable<Feature<Point>, object> _liveDropped = new();

    /// <summary>Reads that gather features over several requests (by geometry, a large area, the whole layer) and are not done.</summary>
    private int _liveGatheringReads;

    private bool LetsLiveFeaturesGo => _parameters.MaxLiveFeatures > 0;

    private void TouchLiveTile(LiveTileKey tile)
    {
        if (!LetsLiveFeaturesGo)
            return;

        lock (_liveSync)
            _liveHolds.TouchTile(tile);
    }

    /// <summary>
    /// With <see cref="WebApiSourceParameter.MaxLiveFeatures"/>: lets go of the rows beyond the most recent and,
    /// above the limit, of the tiles the map used longest ago with the features only they held. A feature with a
    /// pending change stays. Nothing is let go once the whole layer was read (it is then held as in Cache mode).
    /// </summary>
    private Task TrimLiveAsync()
    {
        if (!LetsLiveFeaturesGo || !IsLiveOverLimit())
            return Task.CompletedTask;

        return RunOnOwnerContextAsync(TrimLive);
    }

    private bool IsLiveOverLimit()
        => _liveById.Count > _parameters.MaxLiveFeatures || _liveHolds.RowCount > MaxLiveRows + MaxLiveRows / 4;

    private void TrimLive()
    {
        if (_liveFullyLoaded || Volatile.Read(ref _liveGatheringReads) > 0 || !IsLiveOverLimit())
            return;

        var limit = _parameters.MaxLiveFeatures;
        var held = _liveById.Count;

        // down to three quarters, so the next tile does not start it again
        var (tiles, ids) = _liveHolds.Release(held, held > limit ? limit / 4 * 3 : limit, MaxLiveRows, LiveTilesAlwaysKept);

        foreach (var tile in tiles)
            _liveTiles.TryRemove(tile, out _);

        var going = new HashSet<Feature<Point>>();
        var staying = new List<int>();

        foreach (var id in ids)
        {
            if (!_liveById.TryGetValue(id, out var feature))
                continue;

            if (feature.Status == FeatureStatus.Unchanged)
                going.Add(feature);
            else
                staying.Add(id);
        }

        // a pending change is never let go; saved, it goes as rows do
        _liveHolds.HoldRows(staying);

        if (going.Count == 0)
            return;

        _webMercatorFeatureSet.Detach(going.Contains);

        foreach (var feature in going)
            ForgetLive(feature);

        Trace.TraceInformation($"Live layer '{_parameters.QueryUrl}': let go of {going.Count} features and {tiles.Count} tiles, {_liveById.Count} features held");
    }

    private void ForgetLive(Feature<Point> feature)
    {
        _liveDropped.AddOrUpdate(feature, _liveLean.Remove(feature.Id) ? DroppedLean : DroppedComplete);

        _liveById.Remove(feature.Id);
    }

    /// <summary>
    /// Before an edit: a feature this layer handed out and has let go since (a row of a table left open, an
    /// identify result) joins the layer again, so the edit is tracked and saved. When the layer has fetched the
    /// feature again meanwhile, the edited object takes that one's place, unless that one has a pending change.
    /// </summary>
    private void TakeBackLive(Feature<Point> feature)
    {
        if (feature is null || !IsLive || !LetsLiveFeaturesGo)
            return;

        lock (_liveSync)
        {
            if (!_liveDropped.TryGetValue(feature, out var was) || feature.Status != FeatureStatus.Unchanged)
                return;

            if (_liveById.TryGetValue(feature.Id, out var later))
            {
                if (later.Status != FeatureStatus.Unchanged)
                    return;

                _webMercatorFeatureSet.Detach(f => ReferenceEquals(f, later));

                ForgetLive(later);
            }

            _liveDropped.Remove(feature);

            _webMercatorFeatureSet.Attach(new[] { feature });

            _liveById[feature.Id] = feature;

            if (ReferenceEquals(was, DroppedLean))
                _liveLean.Add(feature.Id);

            _liveHolds.HoldRows(new[] { feature.Id });
        }
    }

    public override bool UpdateAttributes(Feature<Point> feature, Dictionary<string, object> oldAttributes)
    {
        TakeBackLive(feature);

        return base.UpdateAttributes(feature, oldAttributes);
    }

    public override void Remove(Feature<Point> feature)
    {
        TakeBackLive(feature);

        base.Remove(feature);
    }

    #endregion

    private Task RunOnOwnerContextAsync(Action action)
    {
        if (_ownerContext is null || SynchronizationContext.Current == _ownerContext)
        {
            lock (_liveSync)
                action();

            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _ownerContext.Post(_ =>
        {
            try
            {
                lock (_liveSync)
                    action();

                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }, null);

        return done.Task;
    }

    private List<Feature<Point>> ToWebMercatorFeatures(FeaturePageDto page)
    {
        var featureSetDto = page.ToFeatureSetDto();

        if (featureSetDto.Features is null || featureSetDto.Features.Count == 0)
            return new List<Feature<Point>>();

        if (featureSetDto.Srid == 0)
            featureSetDto.SetSrid(_parameters.Srid);

        return featureSetDto.AsFeatureSet(IdColumnName).GetAllFeatures().ToList();
    }

    /// <summary>The level whose tile is at least as large as the box, so a box is covered by at most 2 × 2 tiles.</summary>
    private static int ChooseZoom(BoundingBox box)
    {
        // a box of exactly one tile is that tile's level, also when rounding made it a hair larger
        var span = Math.Max(box.Width, box.Height) - TileEdgeTolerance;

        if (!(span > 0))
            return MaxLiveZoom;

        var zoom = (int)Math.Floor(Math.Log2(2 * WebMercatorHalfWorld / span));

        return Math.Clamp(zoom, 0, MaxLiveZoom);
    }

    private static IEnumerable<LiveTileKey> CoveringTiles(BoundingBox box, int zoom)
    {
        var count = 1 << zoom;
        var size = 2 * WebMercatorHalfWorld / count;

        // Half-open: a box's max edges are exclusive, so a box that is exactly one tile (as the renderer
        // asks) is that one tile, not also the three neighbours whose edges it touches.
        int First(double offset) => Math.Clamp((int)Math.Floor((offset + TileEdgeTolerance) / size), 0, count - 1);
        int Last(double offset, int first) => Math.Clamp(Math.Max((int)Math.Ceiling((offset - TileEdgeTolerance) / size) - 1, first), 0, count - 1);

        var firstColumn = First(box.XMin + WebMercatorHalfWorld);
        var lastColumn = Last(box.XMax + WebMercatorHalfWorld, firstColumn);
        var firstRow = First(WebMercatorHalfWorld - box.YMax);
        var lastRow = Last(WebMercatorHalfWorld - box.YMin, firstRow);

        for (int x = firstColumn; x <= lastColumn; x++)
            for (int y = firstRow; y <= lastRow; y++)
                yield return new LiveTileKey(zoom, x, y);
    }

    private static BoundingBox TileBox(LiveTileKey tile)
    {
        var size = 2 * WebMercatorHalfWorld / (1 << tile.Z);

        var xMin = -WebMercatorHalfWorld + tile.X * size;
        var yMax = WebMercatorHalfWorld - tile.Y * size;

        return new BoundingBox(xMin, yMax - size, xMin + size, yMax);
    }

    #endregion
}
