using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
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
// (SelectedLayer.AlignNeighbours). Here the clicks are taken and the picks are shown: a picked polygon outlined in
// its new shape, what it gives up red, the pockets it takes green. A click picks or unpicks, a drag still pans,
// Enter applies, Esc or a right click leaves with nothing changed. It runs as the merge of drawings does
// (PickDrawingsToMerge).
public partial class MapViewer
{
    private static readonly Color PickedColour = Color.FromRgb(0x1F, 0x29, 0x37);

    private AlignSession? _align;

    private TaskCompletionSource<bool>? _alignEnded;

    private Point? _alignPressedAt;

    private EditSketchMarks? _alignMarks;

    private MapNote? _alignNote;

    /// <summary>The picks of the align the user is clicking polygons for, else null; for tests.</summary>
    public AlignSession? AlignOnMap => _align;

    /// <summary>The areas of the picked polygons, on the map; for tests.</summary>
    public EditSketchMarks? AlignMarksOnMap => _alignMarks;

    /// <summary>The note of the align at the top of the map; for tests.</summary>
    public MapNote? AlignNoteOnMap => _alignNote;

    /// <summary>The note beside the pointer (why a click did nothing); for tests.</summary>
    public PointerHint? PointerHintOnMap => _pointerHint;

    private Task<bool> PickNeighboursToAlign(AlignSession session)
    {
        EndAlign(apply: false);

        _align = session;

        _alignEnded = new TaskCompletionSource<bool>();

        _alignMarks ??= new EditSketchMarks(mapOverlay);
        _alignNote ??= new MapNote(mapOverlay);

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
        _alignNote?.Hide();
        _pointerHint?.Hide();

        _align = null;
        _alignPressedAt = null;

        var ended = _alignEnded;

        _alignEnded = null;

        ended?.TrySetResult(apply);
    }

    // the note with the number of picks, and every pick: its new outline, what it loses, what it gains
    private void ShowAlign()
    {
        if (_align is not { } session || this.viewTransform is null)
            return;

        var localization = LocalizationManager.Instance;

        _alignNote?.Show(
            string.Format(System.Globalization.CultureInfo.CurrentCulture, localization["map_align_note"], session.Picked.Count),
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        var areas = new List<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, bool Outlined)>();

        foreach (var pick in session.Picked)
        {
            if (pick.Alignment.Result is { } shape)
                areas.Add((ScreenRings(shape), PickedColour, true));

            if (pick.Alignment.Lost is { } lost)
                areas.Add((ScreenRings(lost), RemovedColour, true));

            foreach (var pocket in pick.Alignment.Gained)
                areas.Add((ScreenRings(pocket), AddedColour, true));
        }

        _alignMarks?.ShowAreas(areas);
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
    }

    private void Align_LeftDown(object sender, MouseButtonEventArgs e) => _alignPressedAt = e.GetPosition(this.mapView);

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

            switch (outcome)
            {
                case AlignPick.NothingToAlign:
                    ShowAlignHint("map_align_nothing");
                    break;

                case AlignPick.WouldVanish:
                    ShowAlignHint("map_align_vanishes");
                    break;

                case AlignPick.WouldSplit:
                    ShowAlignHint("map_align_splits");
                    break;

                default:
                    _pointerHint?.Hide();
                    break;
            }

            ShowAlign();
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
