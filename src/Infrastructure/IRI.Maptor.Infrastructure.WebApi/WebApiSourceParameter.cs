using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Infrastructure.WebApi;

public class WebApiSourceParameter
{
    /// <summary>
    /// Optional shared <see cref="System.Net.Http.HttpClient"/> for all requests of this source.
    /// When set, connections are pooled and reused across layers (one TLS handshake per pooled
    /// connection instead of one per request) and the client's handler policies (TLS versions,
    /// certificate validation, proxy, connection limits) apply. When null, each request builds a
    /// throwaway client (legacy behavior). With a shared client, a null <see cref="BearerToken"/>
    /// means the client's default Authorization header is used.
    /// </summary>
    public HttpClient? HttpClient { get; set; }

    public string? BearerToken { get; set; }

    public Dictionary<string, string>? Headers { get; set; }

    public int Srid { get; set; } = SridHelper.WebMercator;

    public string? IdColumnName { get; set; }

    /// <summary>
    /// When set, used instead of "LIST" as the list endpoint path. The full URL becomes BaseUrl + "/" + CustomListPath.TrimStart('/').
    /// Use for APIs where the list endpoint is a custom path (e.g. "/Substation/ListSubstat").
    /// </summary>
    public string ListUrl { get; set; }

    public string SyncUrl { get; set; }

    /// <summary>
    /// Asks the list endpoint for <see cref="IRI.Maptor.Core.Spatial.Dtos.CompactFeatureSetDto"/> (attribute
    /// names once instead of on every row). Off by default. A server that does not know the format
    /// answers with the usual JSON, which is still read, so turning it on never breaks a layer.
    /// Applies only with a shared <see cref="HttpClient"/>.
    /// </summary>
    public bool PreferCompactFormat { get; set; }

    /// <summary>
    /// How the layer gets its features, from the server's layer settings. <see cref="LayerLoadMode.Cache"/>
    /// (default) downloads the whole layer once. <see cref="LayerLoadMode.Live"/> fetches the features of
    /// the map's extent as it moves, through <see cref="QueryUrl"/>; it needs <see cref="HttpClient"/> and
    /// <see cref="QueryUrl"/>, otherwise the layer loads like Cache.
    /// </summary>
    public LayerLoadMode LoadMode { get; set; } = LayerLoadMode.Cache;

    /// <summary>The layer's query endpoint, <c>{base}/LayerQuery/{layerSettingId}</c>; used in Live mode.</summary>
    public string? QueryUrl { get; set; }

    /// <summary>
    /// Live mode: the attributes the map draws with (labels, symbology). When set, the features fetched for the
    /// map hold only these and the id; a feature gets its other attributes from the server when it is read by
    /// geometry (identify, a selection), shown in the table, or saved. Null (the default): every fetched feature
    /// holds all its attributes. An empty list: the id only.
    /// </summary>
    public IReadOnlyCollection<string>? DrawColumns { get; set; }

    /// <summary>
    /// Live mode: lets the map layer name <see cref="DrawColumns"/> itself, from its labels and symbology, and
    /// keep them up to date (<c>IServerQueryableVectorDataSource.CanDrawWithColumns</c>). Off by default; a layer
    /// in Cache mode ignores it.
    /// </summary>
    public bool LeanMapFeatures { get; set; }

    /// <summary>
    /// Live mode: about how many fetched features the layer keeps in memory. Above it, the tiles the map used
    /// longest ago are let go with their features and are fetched again when the map comes back; rows read for
    /// a table or by id are kept only while they are among the most recent. A feature with a pending change
    /// always stays, and so do the tiles the map used last, so this is a target and not a hard limit.
    /// 0 (the default): everything fetched stays until the layer is loaded again.
    /// </summary>
    public int MaxLiveFeatures { get; set; }

    /// <summary>
    /// The kind of geometry the layer holds, from the application's layer definition when it has one. Only an
    /// empty layer needs it (its first feature is drawn as this kind); a layer with features says it itself.
    /// </summary>
    public IRI.Maptor.Core.Common.Enums.GeometryType? GeometryType { get; set; }

    public WebApiSourceParameter(
        string listUrl,
        string syncUrl,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        int srid = SridHelper.WebMercator,
        string? idColumnName = null)
    {
        ListUrl = listUrl;
        SyncUrl = syncUrl;

        BearerToken = bearerToken;
        Headers = headers;
        Srid = srid;
        IdColumnName = idColumnName;
    }
}
