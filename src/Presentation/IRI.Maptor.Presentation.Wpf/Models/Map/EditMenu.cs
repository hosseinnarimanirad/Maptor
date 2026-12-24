using System;
using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// One action of the right-click menu of an edit: its name, its icon, and either what it does or the actions it
/// groups. It only describes the action; the menu on the map shows it and calls <see cref="Run"/>.
/// </summary>
public sealed class EditMenuItem
{
    public EditMenuItem(string text, string? icon, Action run)
    {
        Text = text;
        Icon = icon;
        Run = run;
        Id = text;
    }

    /// <summary>
    /// An action that groups others. In the ring its button runs the group's default (<see cref="EditMenuDefaults"/>:
    /// the one used last, else the first that removes nothing) and resting the pointer on it shows the others; in the
    /// list it opens them beside it.
    /// </summary>
    public EditMenuItem(string text, string? icon, IReadOnlyList<EditMenuItem> children)
    {
        Text = text;
        Icon = icon;
        Children = children;
        Id = text;
    }

    public string Text { get; }

    /// <summary>
    /// What the action is known by while the application runs, whatever its name in the current language: the last
    /// used action of a group is remembered by it. The name when not set.
    /// </summary>
    public string Id { get; init; }

    /// <summary>The icon as path markup (see <see cref="EditIcons"/> and <c>MapOptionsIcon</c>); null for none.</summary>
    public string? Icon { get; }

    /// <summary>What the action does; null for a group.</summary>
    public Action? Run { get; }

    public IReadOnlyList<EditMenuItem> Children { get; } = [];

    public bool HasChildren => Children.Count > 0;

    /// <summary>An action that removes something: shown in the colour of danger, and never a group's default.</summary>
    public bool IsDanger { get; init; }

    /// <summary>A divider is drawn above this line (in the list).</summary>
    public bool StartsGroup { get; init; }

    /// <summary>
    /// Which actions keep a button when the ring has more than it can show: the higher first, equal ones in the order
    /// given; the others go under "More".
    /// </summary>
    public int Priority { get; init; }

    /// <summary>The place of the action on the ring wherever it is offered, so the hand learns it; null for the next free one.</summary>
    public RingSlot? Slot { get; init; }

    /// <summary>
    /// A group that only opens (as "More"): a click shows its actions instead of running one, so it has no default.
    /// </summary>
    public bool OpensOnClick { get; init; }

    /// <summary>
    /// An action beyond the everyday ones (split, cut, reshape, trim and extend, join, offset, rotate, copy): left
    /// out where the advanced edit tools are not offered (<see cref="EditMenuFilter"/>).
    /// </summary>
    public bool IsAdvanced { get; init; }

    /// <summary>
    /// On the ring the action is two clicks away, in the group "More" (a group so marked gives its actions to it);
    /// the list shows it as any other. For what is used less and changes the parts of the geometry.
    /// </summary>
    public bool IsUnderMore { get; init; }

    /// <summary>The same group with other actions in it.</summary>
    public EditMenuItem WithChildren(IReadOnlyList<EditMenuItem> children)
        => new(Text, Icon, children)
        {
            Id = Id,
            IsDanger = IsDanger,
            StartsGroup = StartsGroup,
            Priority = Priority,
            Slot = Slot,
            OpensOnClick = OpensOnClick,
            IsAdvanced = IsAdvanced,
            IsUnderMore = IsUnderMore,
        };
}

/// <summary>
/// The six places of a button around the clicked place: an arc over it, as the older ring had (left, upper left,
/// top, upper right, right), and one under it for a sixth action. Mirrored in a right-to-left language.
/// </summary>
public enum RingSlot
{
    Top,
    UpperRight,
    Right,
    Bottom,
    Left,
    UpperLeft,
}

/// <summary>How the right-click menu of an edit is shown.</summary>
public enum EditMenuKind
{
    /// <summary>Round buttons around the clicked place, with the map seen between them (<c>RingMenuView</c>).</summary>
    Ring,

    /// <summary>A list of named lines beside the pointer, with Finish and Cancel on top (<c>EditMenuView</c>).</summary>
    List,
}

/// <summary>
/// The right-click menu of an edit, at a vertex or beside an edge: the actions for that place, and in the list
/// Finish and Cancel on top (when the edit can be ended from there).
/// </summary>
public sealed class EditMenu
{
    public EditMenu(IReadOnlyList<EditMenuItem> items)
    {
        Items = items;
    }

    public IReadOnlyList<EditMenuItem> Items { get; }

    public EditMenuKind Kind { get; init; } = EditMenuKind.List;

    /// <summary>
    /// The place the menu is for, in map coordinates (a vertex, or the point on an edge): the ring stands around it.
    /// Null for where the pointer was.
    /// </summary>
    public System.Windows.Point? Anchor { get; init; }

    /// <summary>
    /// The place is marked with a thin circle: on an edge, where nothing else shows it. Not at a vertex, whose handle
    /// shows it.
    /// </summary>
    public bool MarksPlace { get; init; }

    public string FinishText { get; init; } = string.Empty;

    public string CancelText { get; init; } = string.Empty;

    /// <summary>The name of the button that shows what did not fit on the ring.</summary>
    public string MoreText { get; init; } = string.Empty;

    /// <summary>Ends the edit and keeps it; null when the menu has no Finish and Cancel.</summary>
    public Action? Finish { get; init; }

    /// <summary>Ends the edit and drops it.</summary>
    public Action? Cancel { get; init; }
}

/// <summary>
/// The icons drawn for splitting a line, as path markup in a 16 by 16 box (filled, even-odd): no icon of the icon
/// packs says "into parts" and "into features".
/// </summary>
public static class EditIcons
{
    /// <summary>Two pieces pointing at each other: parts joined into one.</summary>
    public const string JoinHere =
        "F0 M0,7 H5 V9 H0 Z M4.5,4.5 L7.6,8 L4.5,11.5 Z M11,7 H16 V9 H11 Z M11.5,4.5 L8.4,8 L11.5,11.5 Z";

    /// <summary>A line and the cut through it.</summary>
    public const string SplitHere =
        "F0 M1.5,7 H6.3 V9 H1.5 Z M9.7,7 H14.5 V9 H9.7 Z M7.4,2.5 H8.6 V4.5 H7.4 Z M7.4,7 H8.6 V9 H7.4 Z M7.4,11.5 H8.6 V13.5 H7.4 Z";

    /// <summary>Two pieces in one frame: cut, still one feature.</summary>
    public const string SplitIntoParts =
        "F0 M1,3.5 H15 V12.5 H1 Z M2.2,4.7 V11.3 H13.8 V4.7 Z M3.5,7 H6.8 V9 H3.5 Z M9.2,7 H12.5 V9 H9.2 Z";

    /// <summary>A shape in two halves and the dashed cut between them: a polygon cut with a line.</summary>
    public const string CutPolygon =
        "F0 M1,2 H6.6 V14 H1 Z M2.2,3.2 V12.8 H5.4 V3.2 Z M9.4,2 H15 V14 H9.4 Z M10.6,3.2 V12.8 H13.8 V3.2 Z " +
        "M7.4,0.5 H8.6 V3.5 H7.4 Z M7.4,6.5 H8.6 V9.5 H7.4 Z M7.4,12.5 H8.6 V15.5 H7.4 Z";

    /// <summary>A dashed stretch and the new way over it: a line or an outline reshaped.</summary>
    public const string Reshape =
        "F0 M2,12.4 C2,4 14,4 14,12.4 H12.6 C12.6,5.8 3.4,5.8 3.4,12.4 Z " +
        "M0.5,12.6 H2.5 V13.8 H0.5 Z M5,12.6 H7 V13.8 H5 Z M9,12.6 H11 V13.8 H9 Z M13.5,12.6 H15.5 V13.8 H13.5 Z";

    /// <summary>Each piece in a frame of its own: two features.</summary>
    public const string SplitIntoFeatures =
        "F0 M0.8,3.5 H7 V12.5 H0.8 Z M2,4.7 V11.3 H5.8 V4.7 Z M2.8,7 H5 V9 H2.8 Z " +
        "M9,3.5 H15.2 V12.5 H9 Z M10.2,4.7 V11.3 H14 V4.7 Z M11,7 H13.2 V9 H11 Z";
}
