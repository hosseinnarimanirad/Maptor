using IRI.Maptor.Presentation.Wpf.Controls;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>Versioning workspace glyphs.</summary>
public static class VersioningPageIcons
{
    public static MaptorIconKind For(VersioningPageKind kind) => kind switch
    {
        VersioningPageKind.Inbox => MaptorIconKind.Notifications,
        VersioningPageKind.MyPending => MaptorIconKind.MyPendingProposals,
        VersioningPageKind.MySessions => MaptorIconKind.MySessions,
        VersioningPageKind.Review => MaptorIconKind.WorkspaceReview,
        VersioningPageKind.Approval => MaptorIconKind.ApproveAndCommit,
        VersioningPageKind.History => MaptorIconKind.History,
        VersioningPageKind.Reports => MaptorIconKind.VersioningReports,
        _ => MaptorIconKind.None,
    };
}
