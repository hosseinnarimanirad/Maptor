using System;
using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// One line of the right-click menu of an edit: its name, its icon, and either what it does or the lines it opens.
/// It only describes the line; the menu on the map shows it and calls <see cref="Run"/>.
/// </summary>
public sealed class EditMenuItem
{
    public EditMenuItem(string text, string? icon, Action run)
    {
        Text = text;
        Icon = icon;
        Run = run;
    }

    /// <summary>A line that opens other lines beside it.</summary>
    public EditMenuItem(string text, string? icon, IReadOnlyList<EditMenuItem> children)
    {
        Text = text;
        Icon = icon;
        Children = children;
    }

    public string Text { get; }

    /// <summary>The icon as path markup (see <see cref="EditIcons"/> and <c>MapOptionsIcon</c>); null for none.</summary>
    public string? Icon { get; }

    /// <summary>What the line does; null for a line that opens others.</summary>
    public Action? Run { get; }

    public IReadOnlyList<EditMenuItem> Children { get; } = [];

    public bool HasChildren => Children.Count > 0;

    /// <summary>A line that removes something: shown in the colour of danger.</summary>
    public bool IsDanger { get; init; }

    /// <summary>A divider is drawn above this line.</summary>
    public bool StartsGroup { get; init; }
}

/// <summary>
/// The right-click menu of an edit, at a vertex or beside an edge: Finish and Cancel on top (when the edit can be
/// ended from here), then the lines for that place.
/// </summary>
public sealed class EditMenu
{
    public EditMenu(IReadOnlyList<EditMenuItem> items)
    {
        Items = items;
    }

    public IReadOnlyList<EditMenuItem> Items { get; }

    public string FinishText { get; init; } = string.Empty;

    public string CancelText { get; init; } = string.Empty;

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
    /// <summary>A line and the cut through it.</summary>
    public const string SplitHere =
        "F0 M1.5,7 H6.3 V9 H1.5 Z M9.7,7 H14.5 V9 H9.7 Z M7.4,2.5 H8.6 V4.5 H7.4 Z M7.4,7 H8.6 V9 H7.4 Z M7.4,11.5 H8.6 V13.5 H7.4 Z";

    /// <summary>Two pieces in one frame: cut, still one feature.</summary>
    public const string SplitIntoParts =
        "F0 M1,3.5 H15 V12.5 H1 Z M2.2,4.7 V11.3 H13.8 V4.7 Z M3.5,7 H6.8 V9 H3.5 Z M9.2,7 H12.5 V9 H9.2 Z";

    /// <summary>Each piece in a frame of its own: two features.</summary>
    public const string SplitIntoFeatures =
        "F0 M0.8,3.5 H7 V12.5 H0.8 Z M2,4.7 V11.3 H5.8 V4.7 Z M2.8,7 H5 V9 H2.8 Z " +
        "M9,3.5 H15.2 V12.5 H9 Z M10.2,4.7 V11.3 H14 V4.7 Z M11,7 H13.2 V9 H11 Z";
}
