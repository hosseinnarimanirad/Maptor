using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Versioning;

namespace IRI.Maptor.Infrastructure.WebApi;

/// <summary>
/// Client for the /Versioning API.
/// Mirrors <see cref="WebApiInfrastructure"/>: static, bearer/headers optional, and a
/// caller-provided shared HttpClient (with its default Authorization) is preferred.
/// </summary>
public static class VersioningWebApi
{
    /// <summary>GET {baseUrl}/Versioning/Layers — which layers are versioned; clients route saves by this.</summary>
    public static Task<Response<List<VersionedLayerInfoDto>>> GetLayersAsync(
        string baseUrl,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Layers";

        return httpClient is not null
            ? HttpTransport.GetAsync<List<VersionedLayerInfoDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<VersionedLayerInfoDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>PUT {baseUrl}/Versioning/Layers/{layerKey} — switch versioning on or off for a layer (an administrator's call).</summary>
    public static Task<Response<VersionedLayerInfoDto>> SetLayerVersioningAsync(
        string baseUrl,
        Guid layerKey,
        bool isEnabled,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Layers/{layerKey}";
        var request = new SetLayerVersioningRequest { IsEnabled = isEnabled };

        return httpClient is not null
            ? HttpTransport.PutAsync<VersionedLayerInfoDto>(httpClient, url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.PutAsync<VersionedLayerInfoDto>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>POST {baseUrl}/Versioning/Sessions — submit a version session.</summary>
    public static Task<Response<SessionSubmitResultDto>> SubmitSessionAsync(
        string baseUrl,
        SessionSubmitDto submission,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Sessions";

        return httpClient is not null
            ? HttpTransport.PostAsync<SessionSubmitResultDto>(httpClient, url, submission, cancellationToken)
            : HttpTransport.PostAsync<SessionSubmitResultDto>(url, submission, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/MyProposals — own proposals with collapsed statuses.</summary>
    public static Task<Response<List<MyProposalDto>>> GetMyProposalsAsync(
        string baseUrl,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MyProposals";

        return httpClient is not null
            ? HttpTransport.GetAsync<List<MyProposalDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<MyProposalDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/MySessions — the editor's submitted sessions, newest first.</summary>
    public static Task<Response<List<MySessionDto>>> GetMySessionsAsync(
        string baseUrl, DateTime? fromUtc = null,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MySessions" + (fromUtc is null ? string.Empty : $"?from={FormatTime(fromUtc.Value)}");

        return httpClient is not null
            ? HttpTransport.GetAsync<List<MySessionDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<MySessionDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/MySessions/{sessionId} — the proposals of one of the editor's sessions.</summary>
    public static Task<Response<List<MySessionProposalDto>>> GetMySessionProposalsAsync(
        string baseUrl, long sessionId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MySessions/{sessionId}";

        return httpClient is not null
            ? HttpTransport.GetAsync<List<MySessionProposalDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<MySessionProposalDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/MyEdits — the editor's own proposals across their sessions, narrowed by the filter.</summary>
    public static Task<Response<List<MySessionProposalDto>>> GetMyEditsAsync(
        string baseUrl, MyEditsFilterDto filter,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var parameters = new List<string>();

        if (filter.FromUtc is not null)
            parameters.Add($"from={FormatTime(filter.FromUtc.Value)}");

        if (filter.LayerKey is not null)
            parameters.Add($"layerKey={filter.LayerKey}");

        if (filter.Outcome is not null)
            parameters.Add($"outcome={filter.Outcome}");

        if (filter.ChangeType is not null)
            parameters.Add($"changeType={filter.ChangeType}");

        if (filter.FeatureId is not null)
            parameters.Add($"featureId={filter.FeatureId}");

        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MyEdits" + (parameters.Count == 0 ? string.Empty : "?" + string.Join("&", parameters));

        return httpClient is not null
            ? HttpTransport.GetAsync<List<MySessionProposalDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<MySessionProposalDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/MyEdits/{proposalId} — one of the editor's own proposals next to the live feature.</summary>
    public static Task<Response<CompetitionCompareDto>> GetMyEditCompareAsync(
        string baseUrl, long proposalId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MyEdits/{proposalId}";

        return httpClient is not null
            ? HttpTransport.GetAsync<CompetitionCompareDto>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<CompetitionCompareDto>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>POST {baseUrl}/Versioning/MyEdits/{proposalId}/Withdraw — the editor takes back one proposal the reviewer has not decided.</summary>
    public static Task<Response<object>> WithdrawProposalAsync(
        string baseUrl, long proposalId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MyEdits/{proposalId}/Withdraw";

        return httpClient is not null
            ? HttpTransport.PostAsync<object>(httpClient, url, null, cancellationToken)
            : HttpTransport.PostAsync<object>(url, null, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>POST {baseUrl}/Versioning/MySessions/{sessionId}/Withdraw — the editor takes back every waiting proposal of a session, or nothing.</summary>
    public static Task<Response<object>> WithdrawSessionAsync(
        string baseUrl, long sessionId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MySessions/{sessionId}/Withdraw";

        return httpClient is not null
            ? HttpTransport.PostAsync<object>(httpClient, url, null, cancellationToken)
            : HttpTransport.PostAsync<object>(url, null, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/Reports/Summary — counts in total, by editor and by layer, within the caller's scope.</summary>
    public static Task<Response<VersioningReportDto>> GetReportAsync(
        string baseUrl, VersioningReportFilterDto filter,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var parameters = new List<string>();

        if (filter.FromUtc is not null)
            parameters.Add($"from={FormatTime(filter.FromUtc.Value)}");

        if (filter.LayerKey is not null)
            parameters.Add($"layerKey={filter.LayerKey}");

        if (filter.EditorUserId is not null)
            parameters.Add($"editorUserId={filter.EditorUserId}");

        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Reports/Summary" + (parameters.Count == 0 ? string.Empty : "?" + string.Join("&", parameters));

        return httpClient is not null
            ? HttpTransport.GetAsync<VersioningReportDto>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<VersioningReportDto>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    private static string FormatTime(DateTime utc)
        => Uri.EscapeDataString(utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>GET {baseUrl}/Versioning/MyLayerPending — own active proposals with geometry (overlay).</summary>
    public static Task<Response<List<MyLayerPendingFeatureDto>>> GetMyLayerPendingAsync(
        string baseUrl,
        Guid layerKey,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/MyLayerPending?layerKey={layerKey}";

        return httpClient is not null
            ? HttpTransport.GetAsync<List<MyLayerPendingFeatureDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<MyLayerPendingFeatureDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    /// <summary>GET {baseUrl}/Versioning/PendingStatus — on-demand per-feature check (count + authors).</summary>
    public static Task<Response<PendingStatusDto>> GetPendingStatusAsync(
        string baseUrl,
        Guid layerKey,
        long featureId,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/PendingStatus?layerKey={layerKey}&featureId={featureId}";

        return httpClient is not null
            ? HttpTransport.GetAsync<PendingStatusDto>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<PendingStatusDto>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    // ------------------------------------------------------------- review (M3)

    public static Task<Response<List<ReviewQueueItemDto>>> GetReviewQueueAsync(
        string baseUrl, Guid? layerKey = null,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/Queue" + (layerKey is null ? string.Empty : $"?layerKey={layerKey}");

        return httpClient is not null
            ? HttpTransport.GetAsync<List<ReviewQueueItemDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<ReviewQueueItemDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<CompetitionCompareDto>> GetCompetitionCompareAsync(
        string baseUrl, long competitionId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/Competitions/{competitionId}";

        return httpClient is not null
            ? HttpTransport.GetAsync<CompetitionCompareDto>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<CompetitionCompareDto>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<object>> SelectWinnerAsync(
        string baseUrl, SelectWinnerRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/Competitions/{request.CompetitionId}/Select";

        return httpClient is not null
            ? HttpTransport.PostAsync<object>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<object>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<object>> CloseNoWinnerAsync(
        string baseUrl, CloseNoWinnerRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/Competitions/{request.CompetitionId}/CloseNoWinner";

        return httpClient is not null
            ? HttpTransport.PostAsync<object>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<object>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<GroupResultDto>> GroupProposalsAsync(
        string baseUrl, GroupProposalsRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/Group";

        return httpClient is not null
            ? HttpTransport.PostAsync<GroupResultDto>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<GroupResultDto>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<object>> DismissSuggestionAsync(
        string baseUrl, long suggestionId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/Suggestions/{suggestionId}/Dismiss";

        return httpClient is not null
            ? HttpTransport.PostAsync<object>(httpClient, url, null, cancellationToken)
            : HttpTransport.PostAsync<object>(url, null, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<List<BulkAcceptResultItemDto>>> BulkAcceptAsync(
        string baseUrl, BulkAcceptRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/BulkAccept";

        return httpClient is not null
            ? HttpTransport.PostAsync<List<BulkAcceptResultItemDto>>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<List<BulkAcceptResultItemDto>>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }


    public static Task<Response<List<BulkAcceptResultItemDto>>> BulkRejectAsync(
        string baseUrl, BulkRejectRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Review/BulkReject";

        return httpClient is not null
            ? HttpTransport.PostAsync<List<BulkAcceptResultItemDto>>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<List<BulkAcceptResultItemDto>>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    // ----------------------------------------------------- approval + history (M4)

    public static Task<Response<List<ApprovalQueueItemDto>>> GetApprovalQueueAsync(
        string baseUrl, Guid? layerKey = null,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Approval/Queue" + (layerKey is null ? string.Empty : $"?layerKey={layerKey}");

        return httpClient is not null
            ? HttpTransport.GetAsync<List<ApprovalQueueItemDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<ApprovalQueueItemDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<CompetitionCompareDto>> GetApprovalCompareAsync(
        string baseUrl, long competitionId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Approval/Competitions/{competitionId}";

        return httpClient is not null
            ? HttpTransport.GetAsync<CompetitionCompareDto>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<CompetitionCompareDto>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<CommitResultDto>> CommitAsync(
        string baseUrl, CommitRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Approval/Commit";

        return httpClient is not null
            ? HttpTransport.PostAsync<CommitResultDto>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<CommitResultDto>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<object>> ReturnCompetitionAsync(
        string baseUrl, ReturnRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Approval/Competitions/{request.CompetitionId}/Return";

        return httpClient is not null
            ? HttpTransport.PostAsync<object>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<object>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<FeatureTimelineDto>> GetFeatureTimelineAsync(
        string baseUrl, Guid layerKey, long featureId,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/History/{layerKey}/{featureId}";

        return httpClient is not null
            ? HttpTransport.GetAsync<FeatureTimelineDto>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<FeatureTimelineDto>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    // ------------------------------------------------------------------ inbox (M5)

    public static Task<Response<List<InboxItemDto>>> GetInboxAsync(
        string baseUrl, bool unreadOnly = false,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Inbox" + (unreadOnly ? "?unreadOnly=true" : string.Empty);

        return httpClient is not null
            ? HttpTransport.GetAsync<List<InboxItemDto>>(httpClient, url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken)
            : HttpTransport.GetAsync<List<InboxItemDto>>(url, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }

    public static Task<Response<InboxMarkReadResultDto>> MarkInboxReadAsync(
        string baseUrl, InboxMarkReadRequestDto request,
        string? bearerToken = null, Dictionary<string, string>? headers = null, HttpClient? httpClient = null,
        CancellationToken cancellationToken = default)
    {
        var url = $"{baseUrl.TrimEnd('/')}/Versioning/Inbox/MarkRead";

        return httpClient is not null
            ? HttpTransport.PostAsync<InboxMarkReadResultDto>(httpClient, url, request, cancellationToken)
            : HttpTransport.PostAsync<InboxMarkReadResultDto>(url, request, bearer: bearerToken, headers: headers, cancellationToken: cancellationToken);
    }
}
