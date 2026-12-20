using System;
using System.Threading.Tasks;

using MahApps.Metro.Controls;

using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

namespace IRI.Maptor.Presentation.Wpf.Controls.Versioning;

/// <summary>
/// The one versioning window of an application: hosts a <see cref="VersioningWorkspaceViewModel"/>. Show it with
/// <c>Show()</c>, keep one per application, and call <see cref="ShowPage"/> / <see cref="ShowFeatureHistoryAsync"/>
/// to bring it to a page.
/// </summary>
public partial class VersioningWorkspaceWindow : MetroWindow
{
    public VersioningWorkspaceWindow(VersioningWorkspaceViewModel viewModel, string title)
    {
        InitializeComponent();

        Title = title;
        DataContext = viewModel;
    }

    public VersioningWorkspaceViewModel ViewModel => (VersioningWorkspaceViewModel)DataContext;

    /// <summary>Brings the window to the front on this page; false when it has no such page.</summary>
    public bool ShowPage(VersioningPageKind kind)
    {
        var shown = ViewModel.Show(kind);
        BringToFront();
        return shown;
    }

    /// <summary>Brings the window to the front on "My edits", showing the edits that still wait; false when it has no such page.</summary>
    public bool ShowMyWaitingEdits()
    {
        var shown = ViewModel.ShowMyWaitingEdits();
        BringToFront();
        return shown;
    }

    public Task ShowFeatureHistoryAsync(Guid layerKey, long featureId)
    {
        BringToFront();
        return ViewModel.ShowFeatureHistoryAsync(layerKey, featureId);
    }

    private void BringToFront()
    {
        if (!IsVisible)
            Show();

        if (WindowState == System.Windows.WindowState.Minimized)
            WindowState = System.Windows.WindowState.Normal;

        Activate();
    }
}
