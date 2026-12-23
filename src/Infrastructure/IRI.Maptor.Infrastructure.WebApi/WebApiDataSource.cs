using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Dtos;

namespace IRI.Maptor.Infrastructure.WebApi;

public partial class WebApiDataSource : MemoryDataSource
{
    public override DataSourceKind DataSourceKind => DataSourceKind.WebApi;

    //private const string _listEndPoint = "LIST";
    //private const string _updateEndPoint = "UPDATE";

    /// <summary>
    /// Library-wide gate on concurrent list downloads. A map typically fires LoadAsync for every
    /// layer at once (fire-and-forget per layer); unthrottled, that is dozens of simultaneous
    /// requests — and behind constrained proxies the surplus TLS handshakes are the ones that get
    /// dropped. Kept below typical MaxConnectionsPerServer values so interactive calls sharing the
    /// same HttpClient still find a free connection.
    /// </summary>
    private static readonly SemaphoreSlim _loadGate = new(4);

    /// <summary>Delays before the retry attempts of a failed list download.</summary>
    private static readonly TimeSpan[] _retryDelays = { TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(1500) };

    protected WebApiSourceParameter _parameters;

    public override SourceLocation? Location => _parameters is null
        ? null
        : new WebServiceLocation { ListUrl = _parameters.ListUrl, SyncUrl = _parameters.SyncUrl };

    public string? IdColumnName { get; set; }

    protected WebApiDataSource() : base()
    {
        _webMercatorFeatureSet = FeatureSet<Point>.Empty;
    }

    public WebApiDataSource(WebApiSourceParameter parameters) : this()
    {
        _parameters = parameters;
        IdColumnName = parameters.IdColumnName;
        GeometryType = parameters.GeometryType;
    }

    public WebApiDataSource(
        string listUrl,
        string syncUrl,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        int srid = SridHelper.WebMercator,
        string? idColumnName = null) : this()
    {
        _parameters = new WebApiSourceParameter(
            listUrl,
            syncUrl,
            bearerToken,
            headers,
            srid,
            idColumnName);

        IdColumnName = idColumnName;
    }

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken = default) => await LoadAsync((ListFeaturesQueryParams?)null, cancellationToken);

    /// <summary>
    /// Loads features from the list endpoint and assigns them to _features. Clears change tracking.
    /// </summary>
    public async Task LoadAsync(ListFeaturesQueryParams? queryParams = null, CancellationToken cancellationToken = default)
    {
        IsInitializing = true;

        try
        {
            HasError = false;

            // Live mode: no download of the layer; features come per map extent (WebApiDataSource.Live.cs).
            if (IsLive)
            {
                await LoadLiveAsync(cancellationToken);
                IsLoaded = true;
                return;
            }

            //var listEndpoint = !string.IsNullOrWhiteSpace(_parameters.CustomListPath)
            //    ? _parameters.CustomListPath.TrimStart('/')
            //    : _listEndPoint;

            var stopwatch = Stopwatch.StartNew();

            var featureSetDto = await FetchFeaturesAsync(queryParams, cancellationToken);

            var fetchElapsed = stopwatch.ElapsedMilliseconds;

            if (featureSetDto == null || featureSetDto.Features == null || featureSetDto.Features.Count == 0)
            {
                _webMercatorFeatureSet = FeatureSet<Point>.Empty;
                WebMercatorExtent = BoundingBox.NaN;

                // an empty layer still has its columns (the server sends them with no feature) and, when the
                // application knows it, its kind of geometry: the first feature added needs both
                if (featureSetDto?.Fields is { Count: > 0 } fields)
                    this.Fields = fields;

                this.GeometryType = _parameters?.GeometryType;
            }
            else
            {
                if (featureSetDto.Srid == 0)
                {
                    featureSetDto.SetSrid(_parameters.Srid);
                }

                //_featureSet = ConvertFeatureSetDtoToFeatureSet(featureSetDto);
                _webMercatorFeatureSet = featureSetDto.AsFeatureSet(this.IdColumnName);
                this.Fields = _webMercatorFeatureSet.Fields;
                this.GeometryType = _webMercatorFeatureSet.GeometryType;
                this.WebMercatorExtent = _webMercatorFeatureSet.Extent;
            }

            //_addedFeatures.Clear();
            //_updatedFeatures.Clear();
            //_deletedIds.Clear();
            _webMercatorFeatureSet.ApplyChanges();

            UpdateHasPendingChanges();
            IsLoaded = true;

            // Fetch = waiting for the gate + server + download + JSON parse; convert = WKB parse + projection.
            Trace.TraceInformation(
                $"Loaded {featureSetDto?.Features?.Count ?? 0} features from '{_parameters.ListUrl}': " +
                $"fetch {fetchElapsed} ms, convert {stopwatch.ElapsedMilliseconds - fetchElapsed} ms, total {stopwatch.ElapsedMilliseconds} ms");
        }
        catch
        {
            HasError = true;
            IsLoaded = false;
            throw;
        }
        finally
        {
            IsInitializing = false;
        }
    }


    /// <summary>
    /// Downloads the feature set with throttling and retry. The gate keeps a burst of per-layer
    /// loads from opening more simultaneous connections than the transport can sustain; transient
    /// failures (e.g. a dropped TLS handshake behind a proxy) are retried. A still-failing request
    /// throws, so the caller records HasError instead of a silently empty layer; a successful
    /// empty response returns null and remains a valid empty layer.
    /// </summary>
    private async Task<FeatureSetDto?> FetchFeaturesAsync(ListFeaturesQueryParams? queryParams, CancellationToken cancellationToken)
    {
        await _loadGate.WaitAsync(cancellationToken);

        try
        {
            string? lastError = null;

            for (int attempt = 0; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var response = await WebApiInfrastructure.GetFeaturesAsync(
                    _parameters.ListUrl,
                    queryParams,
                    _parameters.BearerToken,
                    _parameters.Headers,
                    _parameters.HttpClient,
                    cancellationToken,
                    _parameters.PreferCompactFormat);

                if (response.IsSuccess)
                    return response.Result;

                lastError = response.Error?.Detail ?? response.Error?.Title;

                // Only transport-level failures (no HTTP response, StatusCode 0) are worth
                // retrying; an HTTP status (401, 404, 500, …) will not change on its own.
                if (response.StatusCode != 0 || attempt >= _retryDelays.Length)
                    break;

                await Task.Delay(_retryDelays[attempt], cancellationToken);
            }

            throw new Exception($"Loading features failed for '{_parameters.ListUrl}': {lastError}");
        }
        finally
        {
            _loadGate.Release();
        }
    }

    /// <summary>
    /// Loads features from the list endpoint with an optional server-side geometry filter.
    /// </summary>
    public Task LoadAsync(Geometry<Point>? geometryFilter, CancellationToken cancellationToken = default)
    {
        if (geometryFilter == null || geometryFilter.IsNullOrEmpty())
            return LoadAsync((ListFeaturesQueryParams?)null, cancellationToken);

        var wkbBytes = geometryFilter.AsWkb();
        if (wkbBytes == null)
            return LoadAsync((ListFeaturesQueryParams?)null, cancellationToken);

        var wkbHex = HexStringHelper.ToHexStringUsingBitFiddle(wkbBytes, append0x: false);
        var queryParams = new ListFeaturesQueryParams { GeometryWkbHex = wkbHex };
        return LoadAsync(queryParams, cancellationToken);
    }

    public override async Task<FeatureSet<Point>> GetAsFeatureSetAsync(Geometry<Point>? geometry)
    {
        if (IsLive)
            return await GetLiveAsync(geometry);

        if (_webMercatorFeatureSet?.Features == null || _webMercatorFeatureSet.Features.Count == 0)
            return FeatureSet<Point>.Empty;

        if (FilterGeometry == null || FilterGeometry.IsNullOrEmpty())
            return await base.GetAsFeatureSetAsync(geometry);

        Predicate<Geometry<Point>> predicate = geometry == null || geometry.IsNullOrEmpty()
            ? g => g.Intersects(FilterGeometry!)
            : g => g.Intersects(FilterGeometry!) && g.Intersects(geometry);

        return await Task.FromResult(_webMercatorFeatureSet.FilterByGeometry(predicate));
    }


    /// <summary>
    /// The server refused a save for a reason of the application's own. Raised before SaveChangesAsync throws the same
    /// exception; the changes are still pending, so a handler can point to the features the parameters name.
    /// </summary>
    public event EventHandler<ServerRefusedException>? SaveRefused;

    /// <summary>The exception for a save the server did not accept: a versioning rule, the application's own reason, or the plain text.</summary>
    protected Exception ToSaveException(IRI.Maptor.Core.Common.Services.ProblemDetails? error, string? message)
    {
        if (IRI.Maptor.Core.Versioning.VersioningApiErrors.ToException(error?.Title, error?.Detail, error?.Parameters) is { } versioningError)
            return versioningError;

        if (ServerRefusedException.TryCreate(error?.Detail, error?.Parameters) is not { } refusal)
            return new Exception(message);

        SaveRefused?.Invoke(this, refusal);

        return refusal;
    }

    private int _lastTemporaryId;

    /// <summary>
    /// A temporary id for a feature added by the user: -1, -2, ... The server gives it its real id when it is saved
    /// (an id of 0 or less means "new" there). Counting up from 0 handed out ids of features the server already has,
    /// and the server stored a new feature under the id it was sent.
    /// </summary>
    public override int GetNewId() => --_lastTemporaryId;

    public override async Task SaveChangesAsync()
    {
        // nothing can be sent: say so, or the caller reports a save that did not happen (the changes stay pending)
        if (string.IsNullOrWhiteSpace(_parameters.SyncUrl))
        {
            HasError = true;

            throw new MaptorNoSaveAddressException("The layer has no sync address; its changes were not saved.");
        }

        IsProcessing = true;

        try
        {
            HasError = false;

            // Live mode: a changed feature the map fetched with its draw columns only is completed first
            await CompleteChangedLiveFeaturesAsync();

            var dto = new FeatureSetChangesDto
            {
                Added = _webMercatorFeatureSet.Features.Where(f => f.Status == FeatureStatus.New).Select(f => FeatureDto.Parse(f, SridHelper.GeodeticWGS84)).ToList(),
                Updated = _webMercatorFeatureSet.Features.Where(f => f.Status == FeatureStatus.Updated).Select(f => FeatureDto.Parse(f, SridHelper.GeodeticWGS84)).ToList(),
                Deleted = _webMercatorFeatureSet.GetAllFeatures().Where(f => f.Status == FeatureStatus.Removed).Select(f => FeatureDto.Parse(f, SridHelper.GeodeticWGS84)).ToList(),
                DeletedIds = _webMercatorFeatureSet.GetDeletedFeatureIds().ToList(),
            };

            var response = await WebApiInfrastructure.SaveChangesAsync(
                _parameters.SyncUrl,
                dto,
                _parameters.BearerToken,
                _parameters.Headers,
                _parameters.HttpClient);

            if (response.IsSuccess)
            {
                var syncResult = response.Result;

                if (syncResult.NewIds != null && syncResult.NewIds.Count > 0)
                {
                    foreach (var mapping in syncResult.NewIds)
                    {
                        if (mapping.Key == Guid.Empty)
                            continue;

                        var feature = _webMercatorFeatureSet.Features.FirstOrDefault(f => f.Key == mapping.Key);

                        if (feature != null)
                        {
                            feature.Id = mapping.Id;
                            ApplyRowVersion(feature, mapping.RowVersion);
                        }
                    }
                }

                if (syncResult.UpdatedRowVersions != null && syncResult.UpdatedRowVersions.Count > 0)
                {
                    foreach (var mapping in syncResult.UpdatedRowVersions)
                    {
                        var feature = _webMercatorFeatureSet.GetAllFeatures().FirstOrDefault(f => f.Key == mapping.Key);
                        if (feature == null && mapping.Id > 0)
                            feature = _webMercatorFeatureSet.GetAllFeatures().FirstOrDefault(f => f.Id == mapping.Id);

                        if (feature != null)
                            ApplyRowVersion(feature, mapping.RowVersion);
                    }
                }

                //_addedFeatures.Clear();
                //_updatedFeatures.Clear();
                //_deletedIds.Clear();

                // Live mode: a deleted feature is no longer known, or its removed object would be handed out again
                ForgetRemovedLiveFeatures();

                _webMercatorFeatureSet.ApplyChanges();
                UpdateHasPendingChanges();

                // Live mode: saved new features now have server ids; a later tile must not add them twice.
                RegisterSavedLiveFeatures();
            }
            else
            {
                if (response.Error?.Title == "ConcurrencyException")
                {
                    throw new ConcurrencyConflictException(response.ErrorMessage ?? string.Empty);
                }
                else
                {
                    // Typed versioning errors (e.g. the D26 direct-sync gate) rethrow as
                    // DomainExceptions so the standard dialog path localizes them.
                    throw ToSaveException(response.Error, response.ErrorMessage);
                }
            }
        }
        catch
        {
            HasError = true;
            throw;
        }
        finally
        {
            IsProcessing = false;
        }
    }

    public override Task<FeatureSet<Point>> SearchAsync(string searchText)
    {
        // Live mode searches the server (WebApiDataSource.Live.cs); Cache mode the features in memory.
        if (IsLive)
            return LiveSearchAsync(searchText);

        if (string.IsNullOrWhiteSpace(searchText))
            return Task.FromResult(FeatureSet<Point>.Empty);

        if (_webMercatorFeatureSet?.Features == null || _webMercatorFeatureSet.Features.Count == 0)
            return Task.FromResult(FeatureSet<Point>.Empty);

        var lower = searchText.ToLowerInvariant();
        var matching = _webMercatorFeatureSet.Features.Where(f =>
            f.Attributes != null &&
            f.Attributes.Values.Any(v => v?.ToString()?.ToLowerInvariant().Contains(lower) == true)).ToList();

        if (matching.Count == 0)
            return Task.FromResult(FeatureSet<Point>.Empty);

        var result = FeatureSet<Point>.Create(string.Empty, matching);

        result.Fields = _webMercatorFeatureSet.Fields;

        return Task.FromResult(result);
    }

    #region Conversion Helpers

    //private FeatureSet<Point> ConvertFeatureSetDtoToFeatureSet(FeatureSetDto featureSetDto)
    //{
    //    var features = new List<Feature<Point>>();

    //    foreach (var featureDto in featureSetDto.Features)
    //    {
    //        try
    //        {
    //            //var feature = ConvertFeatureDtoToFeature(featureDto);
    //            var feature = featureDto.AsFeature(IdColumnName, SridHelper.WebMercator);

    //            if (feature != null)
    //                features.Add(feature);
    //        }
    //        catch
    //        {
    //            continue;
    //        }
    //    }

    //    if (features.Count == 0)
    //        return FeatureSet<Point>.Empty;

    //    if (featureSetDto.Fields != null && featureSetDto.Fields.Count > 0)
    //        Fields = featureSetDto.Fields;

    //    else if (features.Count > 0 && features[0].Attributes != null)
    //        Fields = Field.FromDictionary(features[0].Attributes);

    //    if (features.Count > 0 && features[0].TheGeometry != null)
    //        GeometryType = features[0].GeometryType;

    //    if (features.Count > 0)
    //    {
    //        var extent = BoundingBox.GetMergedBoundingBox(features.Select(f => f.TheGeometry.GetBoundingBox()));
    //        if (!double.IsNaN(extent.Width) && !double.IsNaN(extent.Height))
    //            WebMercatorExtent = extent;
    //    }

    //    var result = FeatureSet<Point>.Create(string.Empty, features);

    //    result.Fields = this.Fields;

    //    return result;
    //}

    //private Feature<Point>? ConvertFeatureDtoToFeature(FeatureDto featureDto)
    //{
    //    if (featureDto.Shape == null || featureDto.Shape.Length == 0)
    //        return null;

    //    var geometry = Geometry<Point>.FromWkb(featureDto.Shape, _parameters.Srid);

    //    if (geometry == null || geometry.IsNullOrEmpty())
    //        return null;

    //    if (_parameters.Srid != SridHelper.WebMercator)
    //    {
    //        if (_parameters.Srid == SridHelper.GeodeticWGS84)
    //            geometry = geometry.Transform(MapProjects.GeodeticWgs84ToWebMercator, SridHelper.WebMercator);

    //        else
    //            geometry = geometry.Transform(p => p, SridHelper.WebMercator);
    //    }

    //    var feature = new Feature<Point>(geometry, featureDto.Attributes ?? new Dictionary<string, object>())
    //    {
    //        Id = featureDto.Id,
    //        Key = featureDto.Key != Guid.Empty ? featureDto.Key : Guid.NewGuid(),
    //    };

    //    if (!string.IsNullOrWhiteSpace(IdColumnName) && featureDto.Attributes != null && featureDto.Attributes.ContainsKey(IdColumnName))
    //    {
    //        if (featureDto.Attributes[IdColumnName] is int id)
    //            feature.Id = id;
    //    }

    //    return feature;
    //}

    //private FeatureDto ConvertFeatureToFeatureDto(Feature<Point> feature)
    //{
    //    var geometry = feature.TheGeometry;

    //    if (_parameters.Srid != SridHelper.WebMercator && geometry.Srid == SridHelper.WebMercator)
    //    {
    //        if (_parameters.Srid == SridHelper.GeodeticWGS84)
    //            geometry = geometry.Transform(MapProjects.WebMercatorToGeodeticWgs84, SridHelper.GeodeticWGS84);
    //        else
    //            geometry = geometry.Transform(p => p, _parameters.Srid);
    //    }

    //    var wkbBytes = geometry.AsWkb();

    //    var isNew = feature.Status == IRI.Maptor.Core.Common.Enums.FeatureStatus.New;

    //    return new FeatureDto
    //    {
    //        Id = isNew ? 0 : feature.Id,
    //        Shape = wkbBytes ?? Array.Empty<byte>(),
    //        Attributes = feature.Attributes ?? new Dictionary<string, object>(),
    //        Key = feature.Key,
    //        Srid = feature.Srid
    //    };
    //}

    private static void ApplyRowVersion(Feature<Point> feature, byte[]? rowVersion)
    {
        if (feature.Attributes == null)
            feature.Attributes = new Dictionary<string, object>();

        feature.Attributes["RowVersion"] = rowVersion ?? Array.Empty<byte>();
    }

    #endregion
}
