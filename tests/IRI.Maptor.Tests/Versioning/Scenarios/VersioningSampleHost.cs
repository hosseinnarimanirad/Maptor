using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Infrastructure.WebApi;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Samples.Versioning;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>A <see cref="FactAttribute"/> that is skipped when no SQL Server answers (see <see cref="SampleDatabase"/>).</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (SampleDatabase.UnavailableReason is { } reason)
            Skip = reason;
    }
}

/// <summary>
/// One scenario's world: a fresh sample database, the sample API on a loopback port, and for each
/// made-up user what the application gives them: a layer on the map, and the versioning windows wired
/// to the API. Everything a scenario does goes user → client code → HTTP → services → SQL Server.
/// </summary>
internal sealed class VersioningSampleHost : IAsyncDisposable
{
    private readonly string _databaseName;
    private readonly Dictionary<int, HttpClient> _clients = new();

    private VersioningSampleHost(string databaseName, string connectionString, SampleApi api)
    {
        _databaseName = databaseName;
        ConnectionString = connectionString;
        Api = api;
    }

    public string ConnectionString { get; }

    public SampleApi Api { get; }

    /// <summary>What the windows told the user (the text of every message box), in order.</summary>
    public List<string> Messages { get; } = new();

    /// <summary>What "show on map" of "my sessions" sent to the map: whether a live and a proposed shape came.</summary>
    public List<(bool HasLive, bool HasProposed)> MapComparisons { get; } = new();

    /// <summary>The yes/no questions the windows asked the user, in order, and what the user answers.</summary>
    public List<string> Questions { get; } = new();

    public bool AnswerYes { get; set; } = true;

    /// <summary>The feature histories "my sessions" asked the application to open.</summary>
    public List<(Guid LayerKey, long FeatureId)> OpenedHistories { get; } = new();

    public static async Task<VersioningSampleHost> StartAsync()
    {
        var databaseName = "maptor_versioning_" + Guid.NewGuid().ToString("N").Substring(0, 12);

        var connectionString = await SampleDatabase.CreateAsync(databaseName);

        var api = await SampleApi.StartAsync(connectionString);

        return new VersioningSampleHost(databaseName, connectionString, api);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients.Values)
            client.Dispose();

        await Api.DisposeAsync();

        VersionedLayerGate.InvalidateCache();

        await SampleDatabase.DropAsync(_databaseName);
    }

    /// <summary>Direct access to the database, for looking at the outcome (and for what only an administrator does).</summary>
    public SampleVersioningContext Db() => new(ConnectionString);

    public HttpClient Http(SampleUser user)
    {
        if (!_clients.TryGetValue(user.Id, out var client))
        {
            client = new HttpClient();
            client.DefaultRequestHeaders.Add(SampleUsers.Header, user.Id.ToString());
            _clients[user.Id] = client;
        }

        return client;
    }

    // ------------------------------------------------------------------ editor

    /// <summary>
    /// Opens a layer the way an application does: it asks which layers are under versioning and gives those a
    /// <see cref="VersioningWebDataSource"/>, the others a plain <see cref="WebApiDataSource"/>.
    /// </summary>
    public async Task<EditorLayer> OpenLayerAsync(SampleUser user, string entityName)
    {
        var client = Http(user);

        var layers = Unwrap(await VersioningWebApi.GetLayersAsync(Api.BaseUrl, httpClient: client));

        var versioned = layers.FirstOrDefault(l => l.IsVersioningEnabled && l.EntityName == entityName);

        return await OpenLayerAsync(user, entityName, versioned?.LayerKey);
    }

    /// <summary>Opens a layer with a chosen kind of data source (null key = the plain one), whatever the registry says.</summary>
    public async Task<EditorLayer> OpenLayerAsync(SampleUser user, string entityName, Guid? versionedLayerKey)
    {
        var parameters = new WebApiSourceParameter(
            Api.ListUrl(entityName), Api.SyncUrl(entityName), srid: SridHelper.GeodeticWGS84)
        {
            HttpClient = Http(user),
        };

        WebApiDataSource source = versionedLayerKey is null
            ? new WebApiDataSource(parameters)
            : new VersioningWebDataSource(parameters, Api.BaseUrl, versionedLayerKey.Value);

        await source.LoadAsync();

        return new EditorLayer(source);
    }

    // ----------------------------------------------------------------- windows

    public ReviewFunctions ReviewFunctions(SampleUser user)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new ReviewFunctions
        {
            LoadQueueAsync = async ct => Unwrap(await VersioningWebApi.GetReviewQueueAsync(baseUrl, null, httpClient: client, cancellationToken: ct)),
            LoadCompareAsync = async (id, ct) => Unwrap(await VersioningWebApi.GetCompetitionCompareAsync(baseUrl, id, httpClient: client, cancellationToken: ct)),
            SelectWinnerAsync = async request => EnsureSuccess(await VersioningWebApi.SelectWinnerAsync(baseUrl, request, httpClient: client)),
            CloseNoWinnerAsync = async request => EnsureSuccess(await VersioningWebApi.CloseNoWinnerAsync(baseUrl, request, httpClient: client)),
            GroupProposalsAsync = async request => Unwrap(await VersioningWebApi.GroupProposalsAsync(baseUrl, request, httpClient: client)).CompetitionId,
            DismissSuggestionAsync = async id => EnsureSuccess(await VersioningWebApi.DismissSuggestionAsync(baseUrl, id, httpClient: client)),
            BulkAcceptAsync = async request => Unwrap(await VersioningWebApi.BulkAcceptAsync(baseUrl, request, httpClient: client)),
            BulkRejectAsync = async request => Unwrap(await VersioningWebApi.BulkRejectAsync(baseUrl, request, httpClient: client)),
            ShowMessage = Messages.Add,
        };
    }

    public ApprovalFunctions ApprovalFunctions(SampleUser user)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new ApprovalFunctions
        {
            LoadQueueAsync = async ct => Unwrap(await VersioningWebApi.GetApprovalQueueAsync(baseUrl, null, httpClient: client, cancellationToken: ct)),
            CommitAsync = async request => Unwrap(await VersioningWebApi.CommitAsync(baseUrl, request, httpClient: client)),
            ReturnAsync = async request => EnsureSuccess(await VersioningWebApi.ReturnCompetitionAsync(baseUrl, request, httpClient: client)),
            LoadCompareAsync = async (id, ct) => Unwrap(await VersioningWebApi.GetApprovalCompareAsync(baseUrl, id, httpClient: client, cancellationToken: ct)),
            ShowMessage = Messages.Add,
        };
    }

    public MyPendingFunctions MyPendingFunctions(SampleUser user)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new MyPendingFunctions
        {
            LoadMineAsync = async ct => Unwrap(await VersioningWebApi.GetMyProposalsAsync(baseUrl, httpClient: client, cancellationToken: ct)),
            ShowMessage = Messages.Add,
        };
    }

    public MySessionsFunctions MySessionsFunctions(SampleUser user)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new MySessionsFunctions
        {
            LoadSessionsAsync = async (fromUtc, ct) => Unwrap(await VersioningWebApi.GetMySessionsAsync(baseUrl, fromUtc, httpClient: client, cancellationToken: ct)),
            LoadProposalsAsync = async (sessionId, ct) => Unwrap(await VersioningWebApi.GetMySessionProposalsAsync(baseUrl, sessionId, httpClient: client, cancellationToken: ct)),
            LoadEditsAsync = async (filter, ct) => Unwrap(await VersioningWebApi.GetMyEditsAsync(baseUrl, filter, httpClient: client, cancellationToken: ct)),
            LoadLayersAsync = async ct => Unwrap(await VersioningWebApi.GetLayersAsync(baseUrl, httpClient: client, cancellationToken: ct)),
            LoadEditCompareAsync = async (proposalId, ct) => Unwrap(await VersioningWebApi.GetMyEditCompareAsync(baseUrl, proposalId, httpClient: client, cancellationToken: ct)),
            ShowGeometryComparison = (live, proposed) => MapComparisons.Add((live is not null, proposed is not null)),
            OpenFeatureHistory = (layerKey, featureId) => OpenedHistories.Add((layerKey, featureId)),
            WithdrawProposalAsync = async proposalId => EnsureSuccess(await VersioningWebApi.WithdrawProposalAsync(baseUrl, proposalId, httpClient: client)),
            WithdrawSessionAsync = async sessionId => EnsureSuccess(await VersioningWebApi.WithdrawSessionAsync(baseUrl, sessionId, httpClient: client)),
            ConfirmAsync = question => { Questions.Add(question); return Task.FromResult(AnswerYes); },
            ShowMessage = Messages.Add,
        };
    }

    /// <param name="savePath">Where the export goes, as if the user chose it in the save dialog; null = no export button.</param>
    public VersioningReportFunctions ReportFunctions(SampleUser user, string? savePath = null)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new VersioningReportFunctions
        {
            LoadReportAsync = async (filter, ct) => Unwrap(await VersioningWebApi.GetReportAsync(baseUrl, filter, httpClient: client, cancellationToken: ct)),
            LoadLayersAsync = async ct => Unwrap(await VersioningWebApi.GetLayersAsync(baseUrl, httpClient: client, cancellationToken: ct)),
            AskSavePathAsync = savePath is null ? null : () => Task.FromResult<string?>(savePath),
            ShowMessage = Messages.Add,
        };
    }

    public InboxFunctions InboxFunctions(SampleUser user)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new InboxFunctions
        {
            LoadInboxAsync = async ct => Unwrap(await VersioningWebApi.GetInboxAsync(baseUrl, httpClient: client, cancellationToken: ct)),
            MarkReadAsync = async request => Unwrap(await VersioningWebApi.MarkInboxReadAsync(baseUrl, request, httpClient: client)),
            ShowMessage = Messages.Add,
        };
    }

    public TimelineFunctions TimelineFunctions(SampleUser user)
    {
        var client = Http(user);
        var baseUrl = Api.BaseUrl;

        return new TimelineFunctions
        {
            LoadLayersAsync = async ct => Unwrap(await VersioningWebApi.GetLayersAsync(baseUrl, httpClient: client, cancellationToken: ct)),
            LoadTimelineAsync = async (layerKey, featureId, ct) => Unwrap(await VersioningWebApi.GetFeatureTimelineAsync(baseUrl, layerKey, featureId, httpClient: client, cancellationToken: ct)),
            ShowMessage = Messages.Add,
        };
    }

    /// <summary>
    /// A failed call becomes an exception whose message is the server's message key
    /// (for example <c>message_error_versioningStaleBaseRequiresOverride</c>): an application looks that
    /// key up in its resources, a scenario checks it as it is.
    /// </summary>
    public static T Unwrap<T>(Response<T> response) where T : class
        => response.IsSuccess && response.Result is not null
            ? response.Result
            : throw new VersioningCallFailedException(response.StatusCode, response.Error?.Title, response.Error?.Detail);

    public static void EnsureSuccess<T>(Response<T> response) where T : class
    {
        if (!response.IsSuccess)
            throw new VersioningCallFailedException(response.StatusCode, response.Error?.Title, response.Error?.Detail);
    }
}

internal sealed class VersioningCallFailedException : Exception
{
    public VersioningCallFailedException(int statusCode, string? title, string? detail)
        : base(detail ?? title ?? "Request failed.")
    {
        StatusCode = statusCode;
        Title = title;
    }

    public int StatusCode { get; }

    public string? Title { get; }
}

/// <summary>
/// A layer as an editor has it on the map: the data source the edit tools change, and the few things
/// those tools do to it (change an attribute, reshape, draw, delete), then Save.
/// </summary>
internal sealed class EditorLayer
{
    public EditorLayer(WebApiDataSource source)
    {
        Source = source;
    }

    public WebApiDataSource Source { get; }

    public VersioningWebDataSource Versioned => (VersioningWebDataSource)Source;

    public bool IsVersioned => Source is VersioningWebDataSource;

    public IReadOnlyList<Feature<Point>> Features => Source.GetAsFeatureSetAsync((Geometry<Point>?)null).Result.Features;

    public Feature<Point> Feature(int id) => Features.Single(f => f.Id == id);

    public void SetAttribute(Feature<Point> feature, string name, object value)
    {
        var before = new Dictionary<string, object>(feature.Attributes);

        feature.Attributes[name] = value;

        Assert.True(Source.UpdateAttributes(feature, before));
    }

    /// <summary>Replaces the feature's shape with a WGS84 geometry (the map works in Web Mercator).</summary>
    public void Reshape(Feature<Point> feature, Geometry<Point> wgs84Geometry)
        => Assert.True(Source.UpdateGeometry(feature, ToMap(wgs84Geometry)));

    public Feature<Point> Draw(Geometry<Point> wgs84Geometry, Dictionary<string, object> attributes)
    {
        var feature = new Feature<Point>(ToMap(wgs84Geometry), attributes) { Id = Source.GetNewId() };

        Source.Add(feature);

        return feature;
    }

    public void Delete(Feature<Point> feature) => Source.Remove(feature);

    /// <summary>Save on a versioned layer: submits the session and returns what the server answered.</summary>
    public async Task<SessionSubmitResultDto> SubmitAsync(string? title = null)
    {
        Versioned.NextSessionTitle = title;

        await Source.SaveChangesAsync();

        return Versioned.LastSubmissionResult!;
    }

    public static Dictionary<string, object> PipeAttributes(string name, int diameterMm = 200, string material = "PVC") => new()
    {
        ["Name"] = name,
        ["DiameterMm"] = diameterMm,
        ["Material"] = material,
        ["PressureBar"] = 6.0,
        ["IsActive"] = true,
    };

    private static Geometry<Point> ToMap(Geometry<Point> wgs84Geometry)
        => wgs84Geometry.Project(SrsBase.Create(SridHelper.WebMercator)!);
}
