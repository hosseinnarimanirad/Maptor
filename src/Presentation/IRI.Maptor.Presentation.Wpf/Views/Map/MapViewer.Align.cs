using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;

namespace IRI.Maptor.Presentation.Wpf.Controls;

// Align neighbours (step 7 of the edit tools, 2026-12-14): after a polygon was edited, the user says which polygons
// of its layer are its neighbours by clicking them, and each is made to fit it. Which polygons are picked and what
// each becomes is the session's (AlignSession, PolygonAlign); writing them is the attribute table's
// (SelectedLayer.AlignNeighbours). Here the clicks are taken and the picks are shown: the chosen polygon outlined in
// the colour of an edit's line, a picked polygon outlined thick in its new shape, what it gives up red, the pockets
// it takes green. The polygon under the pointer is outlined dashed before any click, grey with the reason beside
// the pointer when it cannot be aligned. A click picks or unpicks, a drag still pans, Enter applies, Esc or a right
// click leaves with nothing changed; the bar at the top of the map (MapPickBar) says how many are picked and has
// Apply and Cancel for the same. It runs as the merge of drawings does (PickDrawingsToMerge).
public partial class MapViewer
{
    private static readonly Color PickedColour = Color.FromRgb(0x25, 0x63, 0xEB);

    private static readonly Color RefusedColour = Color.FromRgb(0x6B, 0x72, 0x80);

    // the pointer rests this long before the layer is asked what lies under it
    private static readonly TimeSpan AlignHoverRest = TimeSpan.FromMilliseconds(80);

    private AlignSession? _align;

    private TaskCompletionSource<bool>? _alignEnded;

    private Point? _alignPressedAt;

    private EditSketchMarks? _alignMarks;

    private MapPickBar? _alignBar;

    // the polygon under the pointer and what a click on it would do
    private (IRI.Maptor.Core.Spatial.Primitives.Feature<IRI.Maptor.Core.Common.Primitives.Point> Feature, AlignPick Click)? _alignLit;

    // where the pointer went since the last look, and whether a look is on its way
    private Point? _alignHoverAt;

    private bool _alignLooking;

    /// <summary>The polygon under the pointer while neighbours are picked, and what a click on it would do; for tests.</summary>
    public (IRI.Maptor.Core.Spatial.Primitives.Feature<IRI.Maptor.Core.Common.Primitives.Point> Feature, AlignPick Click)? AlignLitOnMap => _alignLit;

    /// <summary>The picks of the align the user is clicking polygons for, else null; for tests.</summary>
    public AlignSession? AlignOnMap => _align;

    /// <summary>The areas of the picked polygons, on the map; for tests.</summary>
    public EditSketchMarks? AlignMarksOnMap => _alignMarks;

    /// <summary>The bar of the align at the top of the map while neighbours are picked, else null; for tests.</summary>
    public MapPickBar? AlignBarOnMap => _alignBar;

    /// <summary>The note beside the pointer (why a click did nothing); for tests.</summary>
    public PointerHint? PointerHintOnMap => _pointerHint;

    private Task<bool> PickNeighboursToAlign(AlignSession session)
    {
        EndAlign(apply: false);

        _align = session;

        _alignEnded = new TaskCompletionSource<bool>();

        _alignMarks ??= new EditSketchMarks(mapOverlay);

        var localization = LocalizationManager.Instance;

        // on the menus' canvas: the marks' canvas takes no mouse input
        var bar = new MapPickBar(localization["featureTable_alignNeighbours"], localization["common_apply"], localization["common_cancel"])
        {
            Applied = () => EndAlign(apply: _align is { Picked.Count: > 0 }),
            Cancelled = () => EndAlign(apply: false),
        };

        bar.RenderTransform = bar.DragOffset;

        this.menuOverlay.Children.Add(bar);

        _alignBar = bar;

        PreviewMouseMove += Align_MouseMove;
        PreviewMouseLeftButtonDown += Align_LeftDown;
        PreviewMouseLeftButtonUp += Align_LeftUp;
        PreviewMouseRightButtonDown += Align_RightDown;
        PreviewMouseWheel += Align_Wheel;

        if (Window.GetWindow(this) is Window window)
            window.PreviewKeyDown += Align_KeyDown;

        OnExtentChanged += Align_ExtentChanged;
        OnMapStatusChanged += Align_StatusChanged;

        ShowAlign();

        return _alignEnded.Task;
    }

    private void EndAlign(bool apply)
    {
        if (_align is null)
            return;

        PreviewMouseMove -= Align_MouseMove;
        PreviewMouseLeftButtonDown -= Align_LeftDown;
        PreviewMouseLeftButtonUp -= Align_LeftUp;
        PreviewMouseRightButtonDown -= Align_RightDown;
        PreviewMouseWheel -= Align_Wheel;

        if (Window.GetWindow(this) is Window window)
            window.PreviewKeyDown -= Align_KeyDown;

        OnExtentChanged -= Align_ExtentChanged;
        OnMapStatusChanged -= Align_StatusChanged;

        _alignMarks?.Hide();
        _pointerHint?.Hide();

        if (_alignBar is { } bar)
        {
            _alignBar = null;

            this.menuOverlay.Children.Remove(bar);
        }

        _align = null;
        _alignPressedAt = null;
        _alignLit = null;
        _alignHoverAt = null;

        var ended = _alignEnded;

        _alignEnded = null;

        ended?.TrySetResult(apply);
    }

    // the bar with the number of picks, the chosen polygon, and every pick: its new outline, what it loses, what it gains
    private void ShowAlign()
    {
        if (_align is not { } session || this.viewTransform is null)
            return;

        var localization = LocalizationManager.Instance;

        if (_alignBar is { } bar)
        {
            bar.Show(
                string.Format(System.Globalization.CultureInfo.CurrentCulture, localization["map_align_note"], session.Picked.Count),
                canApply: session.Picked.Count > 0);

            // at the top middle, on whole pixels: its text stays sharp
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            Canvas.SetLeft(bar, Math.Round(Math.Max(4, (this.menuOverlay.ActualWidth - bar.DesiredSize.Width) / 2)));
            Canvas.SetTop(bar, 10);
        }

        var areas = new List<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, bool Outlined)>();

        // the polygon the others are made to fit, then every pick, then the polygon under the pointer
        var outlines = new List<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, double Thickness, bool Dashed)>
        {
            (ScreenRings(session.Reference.TheGeometry), EditSketchMarks.LineColour, 3, false),
        };

        foreach (var pick in session.Picked)
        {
            if (pick.Alignment.Result is { } shape)
            {
                var rings = ScreenRings(shape);

                areas.Add((rings, PickedColour, false));
                outlines.Add((rings, PickedColour, 3, false));
            }

            if (pick.Alignment.Lost is { } lost)
                areas.Add((ScreenRings(lost), RemovedColour, true));

            foreach (var pocket in pick.Alignment.Gained)
                areas.Add((ScreenRings(pocket), AddedColour, true));
        }

        if (_alignLit is { } lit)
            outlines.Add((ScreenRings(lit.Feature.TheGeometry), AlignRefusalKey(lit.Click) is null ? PickedColour : RefusedColour, 2, true));

        _alignMarks?.ShowAreas(areas);
        _alignMarks?.ShowOutlines(outlines);
    }

    // why a click on a polygon picks nothing, as the key of the note; null when it picks or unpicks
    private static string? AlignRefusalKey(AlignPick click) => click switch
    {
        AlignPick.NothingToAlign => "map_align_nothing",
        AlignPick.WouldVanish => "map_align_vanishes",
        AlignPick.WouldSplit => "map_align_splits",
        _ => null,
    };

    // Asks what lies under the pointer once it rests, one look at a time, the last place winning; the polygon is
    // then outlined and, when a click would pick nothing, the reason is said beside the pointer before the click.
    private async void LookUnderPointer(Point at)
    {
        _alignHoverAt = at;

        if (_alignLooking)
            return;

        _alignLooking = true;

        try
        {
            while (_alignHoverAt is { } place && _align is { } session && this.viewTransform is not null)
            {
                await Task.Delay(AlignHoverRest);

                // moved on meanwhile: wait for it to rest
                if (_alignHoverAt != place)
                    continue;

                _alignHoverAt = null;

                var (feature, click) = await session.PeekAtAsync(ScreenToMap(place).AsPoint());

                if (!ReferenceEquals(_align, session))
                    return;

                var before = _alignLit;

                _alignLit = feature is null ? null : (feature, click);

                ShowAlign();

                if (ReferenceEquals(before?.Feature, feature) && before?.Click == _alignLit?.Click)
                    continue;

                if (AlignRefusalKey(click) is { } key)
                    ShowAlignHint(key);
                else
                    _pointerHint?.Hide();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Align look failed: {ex}");
        }
        finally
        {
            _alignLooking = false;
        }
    }

    private void ShowAlignHint(string key)
    {
        var localization = LocalizationManager.Instance;

        _pointerHint?.Show(Mouse.GetPosition(this.mapOverlay), localization[key], localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    }

    // the marks are drawn in screen places: they follow a pan while it is dragged
    private void Align_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed)
            ShowAlign();
        else if (!IsOnAlignBar(e))
            LookUnderPointer(e.GetPosition(this.mapView));
    }

    // a press or a move on the bar is the bar's: it picks nothing on the map under it
    private bool IsOnAlignBar(RoutedEventArgs e)
        => _alignBar is { } bar && e.OriginalSource is Visual source && (ReferenceEquals(source, bar) || bar.IsAncestorOf(source));

    private void Align_LeftDown(object sender, MouseButtonEventArgs e) => _alignPressedAt = IsOnAlignBar(e) ? null : e.GetPosition(this.mapView);

    // a click, not the end of a pan: picks or unpicks the polygon under it. The button is left to the map, so a pan
    // ends as usual
    private async void Align_LeftUp(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(this.mapView);

        var wasClick = _alignPressedAt is { } pressed && (at - pressed).Length < 4;

        _alignPressedAt = null;

        if (!wasClick || _align is not { } session)
            return;

        try
        {
            var outcome = await session.ToggleAtAsync(ScreenToMap(at).AsPoint());

            // left meanwhile
            if (!ReferenceEquals(_align, session))
                return;

            if (AlignRefusalKey(outcome) is { } key)
                ShowAlignHint(key);
            else
                _pointerHint?.Hide();

            ShowAlign();

            // what a second click here would do has changed
            LookUnderPointer(at);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Align pick failed: {ex}");
        }
    }

    private void Align_RightDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        // the release of this right click leaves the picking only: it opens no right-click options
        MouseButtonEventHandler? once = null;

        once = (s, up) =>
        {
            up.Handled = true;

            PreviewMouseRightButtonUp -= once;
        };

        PreviewMouseRightButtonUp += once;

        EndAlign(apply: false);
    }

    // after the zoom has moved the map
    private void Align_Wheel(object sender, MouseWheelEventArgs e)
        => Dispatcher.BeginInvoke(new Action(ShowAlign), System.Windows.Threading.DispatcherPriority.Loaded);

    private void Align_ExtentChanged(object? sender, bool e) => ShowAlign();

    // a drawing or an edit that starts takes the map over
    private void Align_StatusChanged(object? sender, Events.MapStatusEventArgs e)
    {
        if (e.Status != MapStatus.Idle)
            EndAlign(apply: false);
    }

    private void Align_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter))
            return;

        e.Handled = true;

        EndAlign(apply: e.Key == Key.Enter && _align is { Picked.Count: > 0 });
    }
}
