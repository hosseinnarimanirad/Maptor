using MahApps.Metro.IconPacks;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>
/// One job: the icon of each versioning page, the same in the versioning window's side list and on an
/// application's ribbon button that opens the page (`{iconPacks:Material Kind={x:Static ...}}`).
/// </summary>
public static class VersioningPageIcons
{
    public static PackIconMaterialKind Inbox => PackIconMaterialKind.BellOutline;

    public static PackIconMaterialKind MyPending => PackIconMaterialKind.ClipboardListOutline;

    /// <summary>"My edits": the editor's sessions and all their edits.</summary>
    public static PackIconMaterialKind MySessions => PackIconMaterialKind.ClipboardTextClockOutline;

    public static PackIconMaterialKind Review => PackIconMaterialKind.ClipboardCheckOutline;

    public static PackIconMaterialKind Approval => PackIconMaterialKind.CheckDecagramOutline;

    public static PackIconMaterialKind History => PackIconMaterialKind.History;

    public static PackIconMaterialKind Reports => PackIconMaterialKind.ChartBoxOutline;

    public static PackIconMaterialKind For(VersioningPageKind kind) => kind switch
    {
        VersioningPageKind.Inbox => Inbox,
        VersioningPageKind.MyPending => MyPending,
        VersioningPageKind.MySessions => MySessions,
        VersioningPageKind.Review => Review,
        VersioningPageKind.Approval => Approval,
        VersioningPageKind.History => History,
        VersioningPageKind.Reports => Reports,
        _ => PackIconMaterialKind.FileOutline,
    };
}
