using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Dtos;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Infrastructure.Versioning;
using IRI.Maptor.Infrastructure.Versioning.Services;
using IRI.Maptor.Samples.Versioning.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IRI.Maptor.Samples.Versioning;

/// <summary>
/// A small HTTP API over the sample database with the routes the Maptor clients expect:
/// <c>/Layers/List{Entity}</c> and <c>/Layers/Sync{Entity}</c> for the feature tables
/// (<c>WebApiDataSource</c>) and <c>/Versioning/...</c> for the versioning pipeline (<c>VersioningWebApi</c>).
/// Each endpoint is one call to a versioning service; the caller is read from <see cref="SampleUsers.Header"/>.
/// </summary>
public sealed class SampleApi : IAsyncDisposable
{
    private readonly WebApplication _application;

    private SampleApi(WebApplication application, string baseUrl)
    {
        _application = application;
        BaseUrl = baseUrl;
    }

    public string BaseUrl { get; }

    public string ListUrl(string entityName) => $"{BaseUrl}/Layers/List{entityName}";

    public string SyncUrl(string entityName) => $"{BaseUrl}/Layers/Sync{entityName}";

    /// <summary>Starts the API on a free loopback port (or on <paramref name="url"/>).</summary>
    public static async Task<SampleApi> StartAsync(string connectionString, string url = "http://127.0.0.1:0")
    {
        var builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(url);
        builder.Services.AddScoped(_ => new SampleVersioningContext(connectionString));

        var application = builder.Build();

        application.Use(TranslateErrorsAsync);

        MapFeatureEndpoints(application);
        MapVersioningEndpoints(application);

        await application.StartAsync();

        var address = application.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();

        return new SampleApi(application, address.TrimEnd('/'));
    }

    public async ValueTask DisposeAsync()
    {
        await _application.StopAsync();
        await _application.DisposeAsync();
    }

    // ------------------------------------------------------------------ errors

    /// <summary>
    /// A domain error travels as its type name plus its message resource key, which is what the clients
    /// turn back into a typed exception (<c>VersioningApiErrors.ToException</c>) or a localized text.
    /// The technical message is added for people reading the response; clients do not depend on it.
    /// </summary>
    private static async Task TranslateErrorsAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (SampleAccessDeniedException ex)
        {
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, "Forbidden", ex.Message, ex.Message);
        }
        catch (DomainException ex)
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, ex.GetType().Name, ex.MessageResourceKey, ex.Message, ex.MessageResourceParameters);
        }
        catch (Exception ex)
        {
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, ex.GetType().Name, "message_error_unexpected", ex.GetBaseException().Message);
        }
    }

    private static Task WriteErrorAsync(HttpContext context, int status, string title, string detail, string technical, object[]? parameters = null)
    {
        context.Response.Clear();
        context.Response.StatusCode = status;

        return context.Response.WriteAsJsonAsync(new { title, detail, status, technical, parameters });
    }

    private sealed class SampleAccessDeniedException : Exception
    {
        public SampleAccessDeniedException(string message) : base(message) { }
    }

    private static SampleUser Caller(HttpContext http, SampleRole required = SampleRole.None)
    {
        var user = int.TryParse(http.Request.Headers[SampleUsers.Header], out var id) ? SampleUsers.Find(id) : null;

        if (user is null)
            throw new SampleAccessDeniedException($"Unknown caller: send a known user id in the {SampleUsers.Header} header.");

        if (required != SampleRole.None && (user.Roles & required) == 0)
            throw new SampleAccessDeniedException($"{user.Name} does not hold the {required} permission.");

        return user;
    }

    // ---------------------------------------------------------------- features

    private static void MapFeatureEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/Layers/ListWaterPipe", (HttpContext http, SampleVersioningContext db)
            => ListAsync<WaterPipe>(http, db, PipeAttributes));

        routes.MapGet("/Layers/ListPumpStation", (HttpContext http, SampleVersioningContext db)
            => ListAsync<PumpStation>(http, db, StationAttributes));

        routes.MapPut("/Layers/SyncWaterPipe", (HttpContext http, SampleVersioningContext db, FeatureSetChangesDto changes)
            => SyncAsync<WaterPipe>(http, db, changes, ApplyPipe));

        routes.MapPut("/Layers/SyncPumpStation", (HttpContext http, SampleVersioningContext db, FeatureSetChangesDto changes)
            => SyncAsync<PumpStation>(http, db, changes, ApplyStation));
    }

    private static async Task<FeatureSetDto> ListAsync<TEntity>(
        HttpContext http, SampleVersioningContext db, Func<TEntity, Dictionary<string, object>> attributes)
        where TEntity : SampleFeature
    {
        Caller(http);

        var entities = await db.Set<TEntity>().AsNoTracking().OrderBy(e => e.Id).ToListAsync();

        var features = entities
            .Where(e => e.SHAPE is not null)
            .Select(e => new FeatureDto
            {
                Id = e.Id,
                Srid = SridHelper.GeodeticWGS84,
                Shape = e.SHAPE!.AsWkb(),
                Attributes = attributes(e),
            })
            .ToList();

        return new FeatureSetDto(features, fields: null);
    }

    /// <summary>
    /// The ordinary save path of a layer that is not under versioning. The first thing it does is ask the
    /// write gate: a layer under versioning accepts changes only as version sessions.
    /// </summary>
    private static async Task<SyncResultDto> SyncAsync<TEntity>(
        HttpContext http, SampleVersioningContext db, FeatureSetChangesDto changes, Action<TEntity, FeatureDto> apply)
        where TEntity : SampleFeature, new()
    {
        var user = Caller(http, SampleRole.Edit);

        if (await VersionedLayerGate.IsVersioningEnabledAsync(db, typeof(TEntity).Name))
            throw new VersionedLayerWriteRejectedException(typeof(TEntity).Name);

        var now = DateTime.UtcNow;
        var added = new List<(FeatureDto Dto, TEntity Entity)>();
        var updated = new List<(FeatureDto Dto, TEntity Entity)>();

        foreach (var dto in changes.Added)
        {
            var entity = new TEntity { CreatedById = user.Id, CreatedByFullName = user.Name, CreatedAt = now };

            apply(entity, dto);
            db.Add(entity);
            added.Add((dto, entity));
        }

        foreach (var dto in changes.Updated)
        {
            var entity = await db.Set<TEntity>().SingleOrDefaultAsync(e => e.Id == dto.Id);

            if (entity is null)
                continue;

            apply(entity, dto);
            entity.LastUpdatedById = user.Id;
            entity.LastUpdatedByFullName = user.Name;
            entity.LastUpdatedAt = now;
            updated.Add((dto, entity));
        }

        var deletedIds = changes.DeletedIds.Concat(changes.Deleted.Select(d => d.Id)).Distinct().ToList();

        db.RemoveRange(await db.Set<TEntity>().Where(e => deletedIds.Contains(e.Id)).ToListAsync());

        await db.SaveChangesAsync();

        return new SyncResultDto
        {
            NewIds = added.Select(a => new KeyIdPairDto { Key = a.Dto.Key, Id = a.Entity.Id, RowVersion = a.Entity.RowVersion }).ToList(),
            UpdatedRowVersions = updated.Select(u => new KeyIdPairDto { Key = u.Dto.Key, Id = u.Entity.Id, RowVersion = u.Entity.RowVersion }).ToList(),
        };
    }

    private static Dictionary<string, object> PipeAttributes(WaterPipe pipe) => new()
    {
        [nameof(WaterPipe.Name)] = pipe.Name,
        [nameof(WaterPipe.DiameterMm)] = pipe.DiameterMm,
        [nameof(WaterPipe.Material)] = pipe.Material!,
        [nameof(WaterPipe.PressureBar)] = pipe.PressureBar!,
        [nameof(WaterPipe.InstalledAt)] = pipe.InstalledAt!,
        [nameof(WaterPipe.IsActive)] = pipe.IsActive,
        [nameof(WaterPipe.RowVersion)] = pipe.RowVersion,
    };

    private static Dictionary<string, object> StationAttributes(PumpStation station) => new()
    {
        [nameof(PumpStation.Name)] = station.Name,
        [nameof(PumpStation.CapacityLps)] = station.CapacityLps,
        [nameof(PumpStation.Status)] = station.Status!,
        [nameof(PumpStation.RowVersion)] = station.RowVersion,
    };

    private static void ApplyPipe(WaterPipe pipe, FeatureDto dto)
    {
        pipe.SHAPE = Geometry<Point>.FromWkb(dto.Shape, dto.Srid);
        pipe.Name = Convert.ToString(dto.Attributes.GetValueOrDefault(nameof(WaterPipe.Name))) ?? string.Empty;
        pipe.DiameterMm = Convert.ToInt32(dto.Attributes.GetValueOrDefault(nameof(WaterPipe.DiameterMm)) ?? 0);
        pipe.Material = Convert.ToString(dto.Attributes.GetValueOrDefault(nameof(WaterPipe.Material)));
        pipe.IsActive = Convert.ToBoolean(dto.Attributes.GetValueOrDefault(nameof(WaterPipe.IsActive)) ?? false);
    }

    private static void ApplyStation(PumpStation station, FeatureDto dto)
    {
        station.SHAPE = Geometry<Point>.FromWkb(dto.Shape, dto.Srid);
        station.Name = Convert.ToString(dto.Attributes.GetValueOrDefault(nameof(PumpStation.Name))) ?? string.Empty;
        station.CapacityLps = Convert.ToDouble(dto.Attributes.GetValueOrDefault(nameof(PumpStation.CapacityLps)) ?? 0d);
        station.Status = Convert.ToString(dto.Attributes.GetValueOrDefault(nameof(PumpStation.Status)));
    }

    // -------------------------------------------------------------- versioning

    private static void MapVersioningEndpoints(IEndpointRouteBuilder routes)
    {
        var versioning = routes.MapGroup("/Versioning");

        versioning.MapGet("/Layers", async (HttpContext http, SampleVersioningContext db) =>
        {
            Caller(http);
            return await VersioningQueryService.GetLayersAsync(db);
        });

        // the sample has no administrator, so the approver holds the switch
        versioning.MapPut("/Layers/{layerKey:guid}", async (HttpContext http, SampleVersioningContext db, Guid layerKey, SetLayerVersioningRequest request) =>
        {
            Caller(http, SampleRole.Approve);
            return await VersionedLayerSwitch.SetAsync(db, layerKey, request.IsEnabled);
        });

        // ---- editor
        versioning.MapPost("/Sessions", async (HttpContext http, SampleVersioningContext db, SessionSubmitDto submission) =>
        {
            var user = Caller(http, SampleRole.Edit);
            return await SubmissionService.SubmitAsync(db, submission, user.Id, user.Name);
        });

        versioning.MapGet("/MyProposals", async (HttpContext http, SampleVersioningContext db)
            => await VersioningQueryService.GetMyProposalsAsync(db, Caller(http, SampleRole.Edit).Id));

        versioning.MapGet("/MySessions", async (HttpContext http, SampleVersioningContext db, DateTime? from)
            => await VersioningQueryService.GetMySessionsAsync(db, Caller(http, SampleRole.Edit).Id, from?.ToUniversalTime()));

        versioning.MapGet("/MySessions/{sessionId:long}", async (HttpContext http, SampleVersioningContext db, long sessionId)
            => await VersioningQueryService.GetMySessionProposalsAsync(db, sessionId, Caller(http, SampleRole.Edit).Id));

        versioning.MapGet("/MyEdits", async (HttpContext http, SampleVersioningContext db, DateTime? from, Guid? layerKey, MyEditOutcome? outcome, ProposalChangeType? changeType, long? featureId)
            => await VersioningQueryService.GetMyEditsAsync(db, Caller(http, SampleRole.Edit).Id, new MyEditsFilterDto
            {
                FromUtc = from?.ToUniversalTime(), LayerKey = layerKey, Outcome = outcome, ChangeType = changeType, FeatureId = featureId,
            }));

        versioning.MapGet("/MyEdits/{proposalId:long}", async (HttpContext http, SampleVersioningContext db, long proposalId)
            => await VersioningQueryService.GetMyEditCompareAsync(db, proposalId, Caller(http, SampleRole.Edit).Id));

        versioning.MapPost("/MyEdits/{proposalId:long}/Withdraw", async (HttpContext http, SampleVersioningContext db, long proposalId) =>
        {
            await WithdrawService.WithdrawProposalAsync(db, proposalId, Caller(http, SampleRole.Edit).Id);
            return Results.Ok();
        });

        versioning.MapPost("/MySessions/{sessionId:long}/Withdraw", async (HttpContext http, SampleVersioningContext db, long sessionId) =>
        {
            await WithdrawService.WithdrawSessionAsync(db, sessionId, Caller(http, SampleRole.Edit).Id);
            return Results.Ok();
        });

        // ---- reports: an approver sees everyone, a reviewer the editors they have reviewed, an editor themselves
        versioning.MapGet("/Reports/Summary", async (HttpContext http, SampleVersioningContext db, DateTime? from, Guid? layerKey, int? editorUserId) =>
        {
            var user = Caller(http, SampleRole.Edit | SampleRole.Review | SampleRole.Approve);

            var access = (user.Roles & SampleRole.Approve) != 0 ? VersioningReportAccess.All
                : (user.Roles & SampleRole.Review) != 0 ? VersioningReportAccess.ReviewedEditors
                : VersioningReportAccess.Own;

            var filter = new VersioningReportFilterDto { FromUtc = from?.ToUniversalTime(), LayerKey = layerKey, EditorUserId = editorUserId };

            return await VersioningReportService.GetReportAsync(db, filter, user.Id, access);
        });

        versioning.MapGet("/MyLayerPending", async (HttpContext http, SampleVersioningContext db, Guid layerKey)
            => await VersioningQueryService.GetMyLayerPendingAsync(db, layerKey, Caller(http, SampleRole.Edit).Id));

        versioning.MapGet("/PendingStatus", async (HttpContext http, SampleVersioningContext db, Guid layerKey, long featureId)
            => await VersioningQueryService.GetPendingStatusAsync(db, layerKey, featureId, Caller(http, SampleRole.Edit).Id));

        // ---- reviewer
        versioning.MapGet("/Review/Queue", async (HttpContext http, SampleVersioningContext db, Guid? layerKey) =>
        {
            Caller(http, SampleRole.Review);
            return await ReviewService.GetQueueAsync(db, layerKey);
        });

        versioning.MapGet("/Review/Competitions/{competitionId:long}", async (HttpContext http, SampleVersioningContext db, long competitionId) =>
        {
            Caller(http, SampleRole.Review);
            return await ReviewService.GetCompareAsync(db, competitionId);
        });

        versioning.MapPost("/Review/Competitions/{competitionId:long}/Select", async (HttpContext http, SampleVersioningContext db, long competitionId, SelectWinnerRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Review);
            request.CompetitionId = competitionId;
            await ReviewService.SelectWinnerAsync(db, request, user.Id, user.Name);
            return Results.Ok();
        });

        versioning.MapPost("/Review/Competitions/{competitionId:long}/CloseNoWinner", async (HttpContext http, SampleVersioningContext db, long competitionId, CloseNoWinnerRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Review);
            request.CompetitionId = competitionId;
            await ReviewService.CloseNoWinnerAsync(db, request, user.Id, user.Name);
            return Results.Ok();
        });

        versioning.MapPost("/Review/Group", async (HttpContext http, SampleVersioningContext db, GroupProposalsRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Review);
            return new GroupResultDto { CompetitionId = await ReviewService.GroupProposalsAsync(db, request, user.Id, user.Name) };
        });

        versioning.MapPost("/Review/Suggestions/{suggestionId:long}/Dismiss", async (HttpContext http, SampleVersioningContext db, long suggestionId) =>
        {
            var user = Caller(http, SampleRole.Review);
            await ReviewService.DismissSuggestionAsync(db, suggestionId, user.Id, user.Name);
            return Results.Ok();
        });

        versioning.MapPost("/Review/BulkReject", async (HttpContext http, SampleVersioningContext db, BulkRejectRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Review);
            return await ReviewService.BulkRejectAsync(db, request, user.Id, user.Name);
        });

        versioning.MapPost("/Review/BulkAccept", async (HttpContext http, SampleVersioningContext db, BulkAcceptRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Review);
            return await ReviewService.BulkAcceptAsync(db, request, user.Id, user.Name);
        });

        // ---- approver
        versioning.MapGet("/Approval/Queue", async (HttpContext http, SampleVersioningContext db, Guid? layerKey) =>
        {
            Caller(http, SampleRole.Approve);
            return await CommitService.GetApprovalQueueAsync(db, layerKey);
        });

        versioning.MapGet("/Approval/Competitions/{competitionId:long}", async (HttpContext http, SampleVersioningContext db, long competitionId) =>
        {
            Caller(http, SampleRole.Approve);
            return await CommitService.GetApprovalCompareAsync(db, competitionId);
        });

        versioning.MapPost("/Approval/Commit", async (HttpContext http, SampleVersioningContext db, CommitRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Approve);
            return await CommitService.CommitAsync(db, request, user.Id, user.Name);
        });

        versioning.MapPost("/Approval/Competitions/{competitionId:long}/Return", async (HttpContext http, SampleVersioningContext db, long competitionId, ReturnRequestDto request) =>
        {
            var user = Caller(http, SampleRole.Approve);
            request.CompetitionId = competitionId;
            await CommitService.ReturnAsync(db, request, user.Id, user.Name);
            return Results.Ok();
        });

        // ---- history + inbox
        versioning.MapGet("/History/{layerKey:guid}/{featureId:long}", async (HttpContext http, SampleVersioningContext db, Guid layerKey, long featureId) =>
        {
            Caller(http, SampleRole.HistoryRead);
            return await HistoryService.GetFeatureTimelineAsync(db, layerKey, featureId);
        });

        versioning.MapGet("/Inbox", async (HttpContext http, SampleVersioningContext db, bool? unreadOnly)
            => await InboxService.GetInboxAsync(db, Caller(http).Id, unreadOnly ?? false));

        versioning.MapPost("/Inbox/MarkRead", async (HttpContext http, SampleVersioningContext db, InboxMarkReadRequestDto request)
            => await InboxService.MarkReadAsync(db, Caller(http).Id, request));
    }
}
