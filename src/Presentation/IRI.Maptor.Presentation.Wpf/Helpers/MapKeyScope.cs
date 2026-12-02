using System.Windows;
using System.Windows.Input;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>
/// Marks a panel whose keys are its own while the focus is in it: the map's sketch keys (Enter finishes, Delete
/// removes a vertex, Esc cancels, Backspace, Ctrl+Z, typed lengths and angles) leave them alone.
/// </summary>
/// <remarks>
/// <see cref="MapViewer"/> reads those keys on its window, before any control sees them, so that they work wherever
/// the focus is. A panel in the same window that has a grid or list of its own (the geometry details pane, whose
/// Enter and Delete belong to its grid) sets <c>helpers:MapKeyScope.IsOwnScope="True"</c> on its root. The value is
/// inherited, so everything in the panel, its pop-ups included, carries it. (2026-12-02)
/// </remarks>
public static class MapKeyScope
{
    public static readonly DependencyProperty IsOwnScopeProperty = DependencyProperty.RegisterAttached(
        "IsOwnScope", typeof(bool), typeof(MapKeyScope),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsOwnScope(DependencyObject element) => (bool)element.GetValue(IsOwnScopeProperty);

    public static void SetIsOwnScope(DependencyObject element, bool value) => element.SetValue(IsOwnScopeProperty, value);

    /// <summary>True while the keyboard focus is in a panel marked with <see cref="IsOwnScopeProperty"/>.</summary>
    public static bool IsFocusInOwnScope => Keyboard.FocusedElement is DependencyObject focused && GetIsOwnScope(focused);
}
