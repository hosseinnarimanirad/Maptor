using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.Controls.Versioning;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;
using IRI.Maptor.Samples.Versioning;
using IRI.Maptor.Samples.Versioning.Model;
using IRI.Maptor.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>
/// The people and the windows of a versioning scenario. Each helper is one thing a person does in the
/// application: an editor saves, a reviewer opens the review window and presses a button, an approver
/// commits. The scenarios read as a sequence of those.
/// </summary>
[Collection(WpfCollection.Name)]
public abstract class VersioningScenarioTestBase
{
    protected static readonly SampleUser Erik = SampleUsers.Erik;
    protected static readonly SampleUser Mila = SampleUsers.Mila;
    protected static readonly SampleUser Jonas = SampleUsers.Jonas;
    protected static readonly SampleUser Rosa = SampleUsers.Rosa;
    protected static readonly SampleUser Clara = SampleUsers.Clara;
    protected static readonly SampleUser Anton = SampleUsers.Anton;

    protected const string Pipes = nameof(WaterPipe);
    protected const string Stations = nameof(PumpStation);

    /// <summary>Runs a scenario against a fresh sample database, on a WPF thread.</summary>
    internal static void Scenario(Func<VersioningSampleHost, Task> body)
    {
        VersioningUi.Run(async () =>
        {
            await using var host = await VersioningSampleHost.StartAsync();

            await body(host);
        });
    }

    // ------------------------------------------------------------------ editor

    /// <summary>An editor opens the pipe layer, changes one attribute of one pipe and saves.</summary>
    internal static async Task<ProposalSubmitResultDto> SubmitRenameAsync(
        VersioningSampleHost host, SampleUser editor, int pipeId, string newName, EditorLayer? layer = null)
    {
        layer ??= await host.OpenLayerAsync(editor, Pipes);

        layer.SetAttribute(layer.Feature(pipeId), "Name", newName);

        return (await layer.SubmitAsync($"{editor.Name}: rename {pipeId}")).Proposals.Single();
    }

    // ---------------------------------------------------------------- reviewer

    internal sealed record ReviewWindow(Window Window, ReviewQueueViewModel Queue)
    {
        public Func<bool> Busy => () => Queue.IsBusy || (Queue.CurrentCompare?.IsBusy ?? false);

        public IEnumerable<ReviewQueueRowViewModel> AllRows => Queue.Competitions.Concat(Queue.Singles);

        public ReviewQueueRowViewModel RowFor(long featureId) => AllRows.Single(r => r.Item.TargetFeatureId == featureId);
    }

    /// <summary>A reviewer opens the review window (it loads its queue when it opens).</summary>
    internal static async Task<ReviewWindow> OpenReviewAsync(VersioningSampleHost host, SampleUser reviewer)
    {
        var queue = new ReviewQueueViewModel(host.ReviewFunctions(reviewer));

        var window = await VersioningUi.ShowAsync(new ReviewQueueView(), queue);

        await queue.RefreshAsync();

        var review = new ReviewWindow(window, queue);

        await VersioningUi.SettleAsync(review.Busy);

        return review;
    }

    internal static Task RefreshAsync(ReviewWindow review)
        => VersioningUi.PressAsync(review.Window, review.Queue.RefreshCommand, null, review.Busy);

    /// <summary>The reviewer presses "compare" on a queue row; the window switches to the compare page.</summary>
    internal static async Task<CompetitionCompareViewModel> OpenCompareAsync(ReviewWindow review, ReviewQueueRowViewModel row)
    {
        await VersioningUi.PressAsync(review.Window, review.Queue.OpenCompareCommand, row, review.Busy);

        Assert.NotNull(review.Queue.CurrentCompare);

        return review.Queue.CurrentCompare!;
    }

    /// <summary>On the compare page: type the reason, tick the override when asked to, press "select" on one proposal.</summary>
    internal static async Task SelectWinnerAsync(
        ReviewWindow review, CompetitionCompareViewModel compare, SampleUser winner, string? reason = null, bool staleOverride = false)
    {
        if (reason is not null)
            await VersioningUi.TypeAsync(review.Window, compare, nameof(compare.ReasonForAll), reason);

        if (staleOverride)
            await VersioningUi.CheckAsync(review.Window, compare, nameof(compare.StaleOverride));

        var proposal = compare.Proposals.Single(p => p.Item.EditorUserId == winner.Id);

        await VersioningUi.PressAsync(review.Window, compare.SelectWinnerCommand, proposal, review.Busy);
    }

    /// <summary>The whole reviewer step for one feature: open the window, compare, select.</summary>
    internal static async Task ReviewAndSelectAsync(
        VersioningSampleHost host, SampleUser reviewer, long featureId, SampleUser winner, string? reason = null, bool staleOverride = false)
    {
        var review = await OpenReviewAsync(host, reviewer);

        var compare = await OpenCompareAsync(review, review.RowFor(featureId));

        await SelectWinnerAsync(review, compare, winner, reason, staleOverride);

        review.Window.Close();
    }

    // ---------------------------------------------------------------- approver

    internal sealed record ApprovalWindow(Window Window, ApprovalQueueViewModel Queue)
    {
        public Func<bool> Busy => () => Queue.IsBusy;

        public ApprovalQueueRowViewModel RowFor(long featureId) => Queue.Rows.Single(r => r.Item.TargetFeatureId == featureId);
    }

    internal static async Task<ApprovalWindow> OpenApprovalAsync(VersioningSampleHost host, SampleUser approver)
    {
        var queue = new ApprovalQueueViewModel(host.ApprovalFunctions(approver));

        var window = await VersioningUi.ShowAsync(new ApprovalQueueView(), queue);

        await queue.RefreshAsync();

        var approval = new ApprovalWindow(window, queue);

        await VersioningUi.SettleAsync(approval.Busy);

        return approval;
    }

    /// <summary>The approver ticks rows, ticks the override when asked to, and presses "commit selected".</summary>
    internal static async Task CommitAsync(ApprovalWindow approval, IEnumerable<ApprovalQueueRowViewModel> rows, bool staleOverride = false)
    {
        foreach (var row in rows)
            await VersioningUi.CheckAsync(approval.Window, row, nameof(row.IsSelected));

        if (staleOverride)
            await VersioningUi.CheckAsync(approval.Window, approval.Queue, nameof(approval.Queue.StaleOverride));

        await VersioningUi.PressAsync(approval.Window, approval.Queue.CommitSelectedCommand, null, approval.Busy);
    }

    /// <summary>The whole approver step: open the window and commit everything that waits.</summary>
    internal static async Task ApproveAllAsync(VersioningSampleHost host, SampleUser approver, bool staleOverride = false)
    {
        var approval = await OpenApprovalAsync(host, approver);

        await CommitAsync(approval, approval.Queue.Rows.ToList(), staleOverride);

        approval.Window.Close();
    }

    /// <summary>The approver presses "compare" on a row; the window switches to the read-only compare page.</summary>
    internal static async Task<CompetitionCompareViewModel> OpenCompareAsync(ApprovalWindow approval, ApprovalQueueRowViewModel row)
    {
        await VersioningUi.PressAsync(approval.Window, approval.Queue.OpenCompareCommand, row, approval.Busy);

        Assert.NotNull(approval.Queue.CurrentCompare);

        return approval.Queue.CurrentCompare!;
    }

    internal static async Task ReturnAsync(ApprovalWindow approval, ApprovalQueueRowViewModel row, string reason)
    {
        await VersioningUi.TypeAsync(approval.Window, approval.Queue, nameof(approval.Queue.ReturnReason), reason);

        await VersioningUi.PressAsync(approval.Window, approval.Queue.ReturnCommand, row, approval.Busy);
    }

    // -------------------------------------------------------- the other windows

    internal static async Task<MyPendingViewModel> OpenMyPendingAsync(VersioningSampleHost host, SampleUser editor)
    {
        var viewModel = new MyPendingViewModel(host.MyPendingFunctions(editor));

        var window = await VersioningUi.ShowAsync(new MyPendingView(), viewModel);

        await VersioningUi.PressAsync(window, viewModel.RefreshCommand, null, () => viewModel.IsBusy);

        return viewModel;
    }

    /// <summary>An editor opens "my sessions" (it loads the default period when it opens).</summary>
    internal static async Task<(Window Window, MySessionsViewModel Sessions)> OpenMySessionsAsync(VersioningSampleHost host, SampleUser editor)
    {
        var viewModel = new MySessionsViewModel(host.MySessionsFunctions(editor));

        var window = await VersioningUi.ShowAsync(new MySessionsView(), viewModel);

        await VersioningUi.PressAsync(window, viewModel.RefreshCommand, null, () => viewModel.IsBusy);

        return (window, viewModel);
    }

    /// <summary>Anyone with a versioning role opens the report; the server decides whose proposals it covers.</summary>
    internal static async Task<(Window Window, VersioningReportViewModel Report)> OpenReportAsync(VersioningSampleHost host, SampleUser user, string? savePath = null)
    {
        var viewModel = new VersioningReportViewModel(host.ReportFunctions(user, savePath));

        var window = await VersioningUi.ShowAsync(new VersioningReportView(), viewModel);

        await viewModel.InitializeAsync();

        await VersioningUi.SettleAsync(() => viewModel.IsBusy);

        return (window, viewModel);
    }

    internal static async Task<(Window Window, InboxViewModel Inbox)> OpenInboxAsync(VersioningSampleHost host, SampleUser user)
    {
        var viewModel = new InboxViewModel(host.InboxFunctions(user));

        var window = await VersioningUi.ShowAsync(new InboxView(), viewModel);

        await VersioningUi.PressAsync(window, viewModel.RefreshCommand, null, () => viewModel.IsBusy);

        return (window, viewModel);
    }

    internal static async Task<FeatureTimelineViewModel> OpenTimelineAsync(VersioningSampleHost host, SampleUser user, Guid layerKey, long featureId)
    {
        var viewModel = new FeatureTimelineViewModel(host.TimelineFunctions(user));

        var window = await VersioningUi.ShowAsync(new FeatureTimelineView(), viewModel);

        await viewModel.InitializeAsync();

        viewModel.SelectedLayer = viewModel.Layers.Single(l => l.LayerKey == layerKey);

        await VersioningUi.TypeAsync(window, viewModel, nameof(viewModel.FeatureIdText), featureId.ToString());

        await VersioningUi.PressAsync(window, viewModel.LoadCommand, null, () => viewModel.IsBusy);

        return viewModel;
    }

    /// <summary>The message key the server sends for a versioning error code.</summary>
    internal static string Error(string code) => VersioningException.ResourceKeyPrefix + code;

    /// <summary>What an administrator with database access could do behind the application's back.</summary>
    internal static async Task AdminSqlAsync(VersioningSampleHost host, string sql)
    {
        await using var db = host.Db();

        await db.Database.ExecuteSqlRawAsync(sql);
    }

    internal static async Task<List<VersionNotification>> NotificationsAsync(VersioningSampleHost host, SampleUser? recipient = null)
    {
        await using var db = host.Db();

        return await db.Set<VersionNotification>().AsNoTracking()
            .Where(n => recipient == null || n.RecipientUserId == recipient.Id)
            .OrderBy(n => n.Id)
            .ToListAsync();
    }

    // ---------------------------------------------------------------- database

    internal static async Task<WaterPipe?> LivePipeAsync(VersioningSampleHost host, long id)
    {
        await using var db = host.Db();

        return await db.WaterPipes.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id);
    }

    internal static async Task<List<Proposal>> ProposalsAsync(VersioningSampleHost host)
    {
        await using var db = host.Db();

        return await db.Set<Proposal>().AsNoTracking().Include(p => p.Competition).OrderBy(p => p.Id).ToListAsync();
    }

    internal static async Task<List<Competition>> CompetitionsAsync(VersioningSampleHost host)
    {
        await using var db = host.Db();

        return await db.Set<Competition>().AsNoTracking().OrderBy(c => c.Id).ToListAsync();
    }
}
