using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

using MahApps.Metro.IconPacks;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// A tool panel docked beside the map, replacing the MahApps flyouts that floated over it: the
/// map's extent ends where the panel starts, so zoom-to-extent and pan-to-centre frame the part of
/// the map the user can see.
/// <para>
/// Put it in a grid column after the map's column with <c>Width="Auto"</c> and let it span the
/// rows it should fill. It collapses while <see cref="IsOpen"/> is false, so the column takes no
/// room. Several panels can share the column; the host keeps at most one open.
/// </para>
/// <para>
/// The width starts at <see cref="PreferredWidth"/>; the user resizes it with the edge that faces
/// the map, and every panel keeps that width while the application runs (the dragged width is shared by all
/// panels; closing and reopening does not reset it; double-clicking an edge does). It is kept between <see cref="FrameworkElement.MinWidth"/> and
/// <see cref="MaxWidthRatio"/> of the host's width, so the map keeps a usable share.
/// </para>
/// </summary>
[ContentProperty(nameof(PanelContent))]
public partial class MapSidePanel : NotifiableUserControl
{
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
        nameof(IsOpen), typeof(bool), typeof(MapSidePanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((MapSidePanel)d).UpdateVisibility()));

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(MapSidePanel), new PropertyMetadata(string.Empty));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty IconKindProperty = DependencyProperty.Register(
        nameof(IconKind), typeof(PackIconMaterialKind), typeof(MapSidePanel),
        new PropertyMetadata(PackIconMaterialKind.None, (d, e) => ((MapSidePanel)d).UpdateIcon()));

    /// <summary>
    /// The icon before the title; none while <see cref="PackIconMaterialKind.None"/>. A Material icon, so it can be
    /// the same as on the ribbon command that opens the panel.
    /// </summary>
    public PackIconMaterialKind IconKind
    {
        get => (PackIconMaterialKind)GetValue(IconKindProperty);
        set => SetValue(IconKindProperty, value);
    }

    public static readonly DependencyProperty GuideSourceProperty = DependencyProperty.Register(
        nameof(GuideSource), typeof(string), typeof(MapSidePanel), new PropertyMetadata(null));

    /// <summary>
    /// The tool's guide page (base path, see <see cref="GuideWindow"/>). When set, a graduation-cap button next to
    /// close opens it, titled with <see cref="Title"/>. Set it only for tools that need a guide.
    /// </summary>
    public string? GuideSource
    {
        get => (string?)GetValue(GuideSourceProperty);
        set => SetValue(GuideSourceProperty, value);
    }

    public static readonly DependencyProperty PanelContentProperty = DependencyProperty.Register(
        nameof(PanelContent), typeof(object), typeof(MapSidePanel), new PropertyMetadata(null, OnPanelContentChanged));

    /// <summary>
    /// The hosted view (what used to be the flyout's content). It is this panel's logical child (2026-11-11), so it
    /// inherits the panel's DataContext from the moment it is set, as the content of a ContentControl does. Before,
    /// it had no logical parent and got the DataContext only through the visual tree once the panel was first
    /// laid out; an app's map extent panel showed no data (NaN) while every code-built test worked.
    /// </summary>
    public object PanelContent
    {
        get => GetValue(PanelContentProperty);
        set => SetValue(PanelContentProperty, value);
    }

    private static void OnPanelContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var panel = (MapSidePanel)d;

        if (e.OldValue is not null)
            panel.RemoveLogicalChild(e.OldValue);

        if (e.NewValue is not null)
            panel.AddLogicalChild(e.NewValue);
    }

    /// <summary>
    /// A language switch flips the window's flow direction, but WPF does not pass the new value on to the hosted view
    /// (a logical child here and a visual child of the content presenter): it kept the old direction and was drawn
    /// mirrored, text included (2026-12-06). So the view reads it again.
    /// </summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.Property == FlowDirectionProperty && PanelContent is DependencyObject content)
            content.InvalidateProperty(FlowDirectionProperty);
    }

    protected override IEnumerator LogicalChildren
    {
        get
        {
            var children = new List<object>();

            var baseChildren = base.LogicalChildren;

            if (baseChildren is not null)
                while (baseChildren.MoveNext())
                    children.Add(baseChildren.Current);

            if (PanelContent is not null)
                children.Add(PanelContent);

            return children.GetEnumerator();
        }
    }

    /// <summary>
    /// The default width of every tool panel: 480 since 2026-11-11, one width for all of them. They used to carry their
    /// old flyout widths (350 to 900), so each panel opened at a different, sometimes very large, width. Set it per
    /// panel only for a real reason; the user can still drag a panel wider.
    /// </summary>
    public const double DefaultPreferredWidth = 480;

    public static readonly DependencyProperty PreferredWidthProperty = DependencyProperty.Register(
        nameof(PreferredWidth), typeof(double), typeof(MapSidePanel), new PropertyMetadata(DefaultPreferredWidth, (d, e) => ((MapSidePanel)d).ApplyWidth()));

    /// <summary>The width the panel opens at until the user resizes it.</summary>
    public double PreferredWidth
    {
        get => (double)GetValue(PreferredWidthProperty);
        set => SetValue(PreferredWidthProperty, value);
    }

    public static readonly DependencyProperty MaxWidthRatioProperty = DependencyProperty.Register(
        nameof(MaxWidthRatio), typeof(double), typeof(MapSidePanel), new PropertyMetadata(0.5, (d, e) => ((MapSidePanel)d).ApplyWidth()));

    /// <summary>
    /// The largest share of the host's width the panel may take (0 to 1). The host usually holds a
    /// legend as well, so the map gets less than the rest: with a 400 px legend on a 1366 px window,
    /// the default 0.5 leaves the map about 280 px.
    /// </summary>
    public double MaxWidthRatio
    {
        get => (double)GetValue(MaxWidthRatioProperty);
        set => SetValue(MaxWidthRatioProperty, value);
    }

    // the width the user chose by dragging; NaN until then, which means PreferredWidth. Shared by every panel
    // (2026-11-11): the tool panels open at one width, and dragging one sets it for all of them while the
    // application runs; double-clicking an edge clears it.
    private static double _userWidth = double.NaN;

    private FrameworkElement? _host;

    public MapSidePanel()
    {
        InitializeComponent();

        this.MinWidth = 280;

        this.HorizontalAlignment = HorizontalAlignment.Stretch;

        UpdateVisibility();

        UpdateIcon();

        UpdateScrolling();

        this.Loaded += (s, e) => AttachHost();
        this.Unloaded += (s, e) => DetachHost();
    }

    private void AttachHost()
    {
        DetachHost();

        _host = VisualTreeHelper.GetParent(this) as FrameworkElement;

        if (_host != null)
            _host.SizeChanged += Host_SizeChanged;

        ApplyWidth();
    }

    private void DetachHost()
    {
        if (_host != null)
            _host.SizeChanged -= Host_SizeChanged;

        _host = null;
    }

    // a smaller window must not leave the map squeezed behind a panel that kept its old width
    private void Host_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyWidth();

    private void UpdateVisibility()
    {
        this.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;

        if (IsOpen)
            ApplyWidth();
    }

    private double GetMaxWidth()
    {
        var hostWidth = _host?.ActualWidth ?? 0;

        if (hostWidth <= 0 || MaxWidthRatio <= 0)
            return double.PositiveInfinity;

        // MinWidth wins over the ratio: a panel narrower than its minimum is unusable
        return Math.Max(this.MinWidth, hostWidth * Math.Min(MaxWidthRatio, 1.0));
    }

    private double Clamp(double width) => Math.Max(this.MinWidth, Math.Min(width, GetMaxWidth()));

    private void ApplyWidth()
    {
        var wanted = double.IsNaN(_userWidth) ? PreferredWidth : _userWidth;

        if (double.IsNaN(wanted) || wanted <= 0)
            return;

        this.Width = Clamp(wanted);
    }

    // HorizontalChange is in the panel's own (mirrored in RTL) coordinates, where the grip is on
    // the leading edge in both layouts: dragging it towards the map (negative) widens the panel.
    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var current = double.IsNaN(this.Width) ? this.ActualWidth : this.Width;

        _userWidth = Clamp(current - e.HorizontalChange);

        this.Width = _userWidth;
    }

    // double-click on the edge: forget the dragged width, back to PreferredWidth
    private void ResizeThumb_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _userWidth = double.NaN;

        ApplyWidth();

        e.Handled = true;
    }

    private void UpdateIcon()
    {
        // called from the constructor before InitializeComponent has run only if a style sets IconKind
        if (headerIcon is null)
            return;

        if (IconKind != PackIconMaterialKind.None)
        {
            headerIcon.Kind = IconKind;
            headerIcon.Visibility = Visibility.Visible;
        }
        else
        {
            headerIcon.Visibility = Visibility.Collapsed;
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => this.IsOpen = false;

    public static readonly DependencyProperty ScrollsContentProperty = DependencyProperty.Register(
        nameof(ScrollsContent), typeof(bool), typeof(MapSidePanel), new PropertyMetadata(true, (d, e) => ((MapSidePanel)d).UpdateScrolling()));

    /// <summary>
    /// Whether the panel scrolls its view (the default). Set it to false for a view that fills the panel and scrolls
    /// itself, such as a long virtualized list: the view then gets the panel's height. Inside a scrolling panel a list
    /// is given all the height it asks for, so it neither scrolls nor virtualizes.
    /// </summary>
    public bool ScrollsContent
    {
        get => (bool)GetValue(ScrollsContentProperty);
        set => SetValue(ScrollsContentProperty, value);
    }

    private void UpdateScrolling()
    {
        if (scrollViewer is null)
            return;

        scrollViewer.VerticalScrollBarVisibility = ScrollsContent ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }

    // The wheel over a list, grid, text box or scroll viewer inside the view scrolls that element only while it can still
    // move that way; otherwise the panel scrolls (2026-12-05). A ScrollViewer marks every wheel turn handled, also one it
    // cannot scroll, so the panel used to stop scrolling wherever the pointer was over a short grid, a grid at its end,
    // or a view's own (never scrolling) scroll viewer, e.g. the topology Rules panel.
    private void ScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0 || !ScrollsContent)
            return;

        if (!ShouldPanelScroll(e.OriginalSource as DependencyObject, scrollViewer, e.Delta))
            return;

        var lines = SystemParameters.WheelScrollLines > 0 ? SystemParameters.WheelScrollLines : 3;
        var step = WheelLineHeight * lines * Math.Abs(e.Delta) / Mouse.MouseWheelDeltaForOneLine;

        scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - Math.Sign(e.Delta) * step);

        e.Handled = true;
    }

    // what a ScrollViewer scrolls for one wheel line, in pixels
    private const double WheelLineHeight = 16;

    /// <summary>
    /// Whether a wheel turn that starts at <paramref name="source"/> should scroll the panel's <paramref name="outer"/>
    /// viewer: no element between them can take it (a scroll viewer that can still move that way, or a focused
    /// NumericUpDown, which turns its value), and the source is inside the panel (not in a drop-down's pop-up).
    /// </summary>
    internal static bool ShouldPanelScroll(DependencyObject? source, ScrollViewer outer, int delta)
    {
        for (var node = source; node is not null; node = ParentOf(node))
        {
            if (ReferenceEquals(node, outer))
                return true;

            if (node is ScrollViewer inner && CanScroll(inner, delta))
                return false;

            if (node is MahApps.Metro.Controls.NumericUpDown numeric && numeric.InterceptMouseWheel && numeric.IsKeyboardFocusWithin)
                return false;
        }

        return false;
    }

    private static bool CanScroll(ScrollViewer viewer, int delta)
    {
        const double tolerance = 0.01;

        if (viewer.ScrollableHeight <= tolerance)
            return false;

        return delta > 0 ? viewer.VerticalOffset > tolerance : viewer.VerticalOffset < viewer.ScrollableHeight - tolerance;
    }

    // visual parent for visuals; logical parent for content elements such as a Run in a TextBlock
    private static DependencyObject? ParentOf(DependencyObject node)
        => node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
}
