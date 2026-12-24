using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using IRI.Maptor.Presentation.Core.Models;
// WPF 9 added System.Windows.ThemeMode (its Fluent theme); this file means ours.
using ThemeMode = IRI.Maptor.Presentation.Core.Models.ThemeMode;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using MahApps.Metro.IconPacks;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.ThemeAndControls;

/// <summary>
/// Drives <see cref="ThemeHelper"/> from three controls and renders the whole token set underneath,
/// so a theme change is visible on every style at once.
/// </summary>
public partial class ThemeAndControlsSample : UserControl
{
    /// <summary>
    /// Set while the UI is being brought in line with <see cref="ThemeHelper.Current"/>, so the
    /// change handlers below do not call back into ThemeHelper and start a loop. The three controls
    /// are inputs *and* outputs: SetMode switches FollowWindowsMode off, and Windows can change the
    /// mode with nobody touching the UI at all.
    /// </summary>
    private bool _syncing;

    public ThemeAndControlsSample()
    {
        InitializeComponent();

        accentCombo.ItemsSource = ThemeHelper.AvailableThemes;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // subscribe here rather than in the constructor: ThemeChanged is a static event, so a view
        // that never unsubscribes keeps itself alive for the life of the process
        ThemeHelper.ThemeChanged += OnThemeChanged;
        Sync(ThemeHelper.Current);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ThemeHelper.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(AppliedTheme theme) => Dispatcher.Invoke(() => Sync(theme));

    private void Sync(AppliedTheme theme)
    {
        _syncing = true;

        try
        {
            accentCombo.SelectedItem = ThemeHelper.AvailableThemes.FirstOrDefault(t => t.Color == theme.Color);
            darkSwitch.IsOn = theme.Mode == ThemeMode.Dark;
            followWindows.IsChecked = ThemeHelper.FollowWindowsMode;

            currentTheme.Text = theme.ToString();
            windowsMode.Text = $"Windows is set to {ThemeHelper.WindowsMode}";
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnAccentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || accentCombo.SelectedItem is not ThemeInfoModel selected)
            return;

        // SetAccent, not ApplyTheme: the mode is none of this control's business, and a bare
        // ApplyTheme(colour) used to reset the whole application to light
        ThemeHelper.SetAccent(selected.Color);
    }

    private void OnDarkToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing)
            return;

        // this also switches FollowWindowsMode off, which is why Sync re-reads the checkbox
        ThemeHelper.SetMode(darkSwitch.IsOn ? ThemeMode.Dark : ThemeMode.Light);
    }

    private void OnFollowWindowsChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing)
            return;

        ThemeHelper.FollowWindowsMode = followWindows.IsChecked == true;

        // turning it ON applies the Windows mode and raises ThemeChanged, so Sync runs by itself;
        // turning it OFF changes nothing visible, so refresh the readout here
        if (followWindows.IsChecked != true)
            Sync(ThemeHelper.Current);
    }

    // ---------------------------------------------------------------- the ring menu, with made-up actions

    private RingMenuView? _ring;

    private void OnRingStageClick(object sender, MouseButtonEventArgs e) => RemoveRing();

    private void RemoveRing()
    {
        ringStage.Children.Clear();

        _ring = null;
    }

    private void OnRingStageRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        RemoveRing();

        var at = e.GetPosition(ringStage);

        // a vertex where the stage was clicked: the ring stands around it and leaves it in view
        var vertex = new Ellipse { Width = 9, Height = 9, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1 };

        Canvas.SetLeft(vertex, at.X - 4.5);
        Canvas.SetTop(vertex, at.Y - 4.5);

        ringStage.Children.Add(vertex);

        EditMenuItem Action(string text, string? icon, int priority = 0, bool danger = false) =>
            new(text, icon, () => ringStageStatus.Text = $"Ran: {text}") { Id = "demo." + text, Priority = priority, IsDanger = danger };

        static string? Icon(PackIconMaterialKind kind) => MapOptionsIcon.FromMaterial(kind);

        // eight, in the order they are shown: the four of highest priority get a button, the others are lines of
        // the menu of More
        var items = new List<EditMenuItem>
        {
            Action("Delete point", Icon(PackIconMaterialKind.TrashCanOutline), priority: 100, danger: true),
            Action("Continue line", Icon(PackIconMaterialKind.VectorPolylinePlus), priority: 90),

            new("Split here", EditIcons.SplitHere, new[]
            {
                Action("Split into parts", EditIcons.SplitIntoParts),
                Action("Split into features", EditIcons.SplitIntoFeatures),
            }) { Id = "demo.split", Priority = 70 },

            new("Move", Icon(PackIconMaterialKind.CursorMove), new[]
            {
                Action("Move by distance and angle", Icon(PackIconMaterialKind.ArrowExpandAll)),
                Action("Move to typed coordinates", Icon(PackIconMaterialKind.Crosshairs)),
                Action("Move onto a line", Icon(PackIconMaterialKind.VectorLine)),
            }) { Id = "demo.move", Priority = 50, StartsGroup = true },

            new("Coordinates", Icon(PackIconMaterialKind.AxisArrowInfo), new[]
            {
                Action("Display coordinates", Icon(PackIconMaterialKind.AxisArrowInfo)),
                Action("Copy coordinates", Icon(PackIconMaterialKind.ContentCopy)),
            }) { Id = "demo.coordinates", Priority = 80 },

            Action("Make right angle", Icon(PackIconMaterialKind.AngleRight)),
            Action("Fillet corner", Icon(PackIconMaterialKind.VectorCurve)),
            Action("Chamfer corner", Icon(PackIconMaterialKind.VectorPolyline)),
        };

        var menu = new EditMenu(items) { Kind = EditMenuKind.Ring, MoreText = "More" };

        var ring = new RingMenuView(menu, at, new Size(ringStage.ActualWidth, ringStage.ActualHeight))
        {
            RenderTransform = new TranslateTransform(at.X, at.Y),
        };

        ring.Closed = RemoveRing;

        _ring = ring;

        ringStage.Children.Add(ring);
    }
}
