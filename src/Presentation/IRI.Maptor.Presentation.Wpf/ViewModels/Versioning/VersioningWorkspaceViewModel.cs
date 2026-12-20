using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>The pages the versioning window can hold. The application decides which ones (by permission) and their order.</summary>
public enum VersioningPageKind
{
    Inbox,
    MyPending,
    MySessions,
    Review,
    Approval,
    History,
    Reports,
}

/// <summary>
/// One page of the versioning window: its title, the page's own view model (the view comes from the window's data
/// templates) and how it loads. A page loads the first time it is shown; its refresh button reloads it after that.
/// </summary>
public class VersioningPageViewModel : Notifier
{
    private readonly Func<Task> _load;

    private bool _isLoaded;

    public VersioningPageViewModel(VersioningPageKind kind, string title, object content, Func<Task> load)
    {
        Kind = kind;
        Title = title;
        Content = content;
        _load = load;
    }

    public VersioningPageKind Kind { get; }

    /// <summary>The page's icon, the same as on the ribbon button that opens it.</summary>
    public MahApps.Metro.IconPacks.PackIconMaterialKind Icon => VersioningPageIcons.For(Kind);

    public string Title { get; }

    /// <summary>The page's view model, e.g. a <see cref="ReviewQueueViewModel"/>.</summary>
    public object Content { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        internal set
        {
            _isSelected = value;
            RaisePropertyChanged();
        }
    }

    internal Task EnsureLoadedAsync()
    {
        if (_isLoaded)
            return Task.CompletedTask;

        _isLoaded = true;

        return _load();
    }

    /// <summary>The page is about to be loaded another way (the history of one feature), so its own first load is skipped.</summary>
    internal void MarkLoaded() => _isLoaded = true;

    public static VersioningPageViewModel Inbox(string title, InboxFunctions functions)
    {
        var viewModel = new InboxViewModel(functions);
        return new(VersioningPageKind.Inbox, title, viewModel, viewModel.RefreshAsync);
    }

    public static VersioningPageViewModel MyPending(string title, MyPendingFunctions functions)
    {
        var viewModel = new MyPendingViewModel(functions);
        return new(VersioningPageKind.MyPending, title, viewModel, viewModel.RefreshAsync);
    }

    public static VersioningPageViewModel MySessions(string title, MySessionsFunctions functions)
    {
        var viewModel = new MySessionsViewModel(functions);
        return new(VersioningPageKind.MySessions, title, viewModel, viewModel.RefreshAsync);
    }

    public static VersioningPageViewModel Review(string title, ReviewFunctions functions)
    {
        var viewModel = new ReviewQueueViewModel(functions);
        return new(VersioningPageKind.Review, title, viewModel, viewModel.RefreshAsync);
    }

    public static VersioningPageViewModel Approval(string title, ApprovalFunctions functions)
    {
        var viewModel = new ApprovalQueueViewModel(functions);
        return new(VersioningPageKind.Approval, title, viewModel, viewModel.RefreshAsync);
    }

    public static VersioningPageViewModel History(string title, TimelineFunctions functions)
    {
        var viewModel = new FeatureTimelineViewModel(functions);
        return new(VersioningPageKind.History, title, viewModel, viewModel.InitializeAsync);
    }

    public static VersioningPageViewModel Reports(string title, VersioningReportFunctions functions)
    {
        var viewModel = new VersioningReportViewModel(functions);
        return new(VersioningPageKind.Reports, title, viewModel, viewModel.InitializeAsync);
    }
}

/// <summary>
/// The versioning window: every versioning page the user may open, one shown at a time, so moving between review,
/// history, reports and the rest is a click in the side list instead of closing one window and opening another.
/// </summary>
public class VersioningWorkspaceViewModel : Notifier
{
    public VersioningWorkspaceViewModel(IEnumerable<VersioningPageViewModel> pages)
    {
        Pages = pages.ToList();
    }

    public IReadOnlyList<VersioningPageViewModel> Pages { get; }

    private VersioningPageViewModel? _selectedPage;
    public VersioningPageViewModel? SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (value == _selectedPage)
                return;

            if (_selectedPage is not null)
                _selectedPage.IsSelected = false;

            _selectedPage = value;

            if (value is not null)
            {
                value.IsSelected = true;
                _ = value.EnsureLoadedAsync();
            }

            RaisePropertyChanged();
        }
    }

    /// <summary>Shows the page of this kind; false when the window has no such page (the user may not open it).</summary>
    public bool Show(VersioningPageKind kind)
    {
        if (Find(kind) is not { } page)
            return false;

        SelectedPage = page;

        return true;
    }

    /// <summary>Shows the history page with the history of one feature.</summary>
    public async Task ShowFeatureHistoryAsync(Guid layerKey, long featureId)
    {
        if (Find(VersioningPageKind.History) is not { } page || page.Content is not FeatureTimelineViewModel timeline)
            return;

        page.MarkLoaded();
        SelectedPage = page;

        await timeline.LoadForAsync(layerKey, featureId);
    }

    /// <summary>
    /// Shows "My edits" on its "All edits" view filtered to the edits that still wait (the application's My edits
    /// button). False when the window has no such page.
    /// </summary>
    public bool ShowMyWaitingEdits()
    {
        if (Find(VersioningPageKind.MySessions) is not { } page || page.Content is not MySessionsViewModel mySessions)
            return false;

        page.MarkLoaded();
        SelectedPage = page;

        _ = mySessions.ShowWaitingEditsAsync();

        return true;
    }

    private VersioningPageViewModel? Find(VersioningPageKind kind) => Pages.FirstOrDefault(p => p.Kind == kind);
}
