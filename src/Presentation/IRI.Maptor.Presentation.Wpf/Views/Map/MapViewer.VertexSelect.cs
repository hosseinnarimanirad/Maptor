using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;

using sb = IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Controls;

// Multi-vertex select on the map (step 9 of the edit tools, 2026-12-14): in an edit, with Ctrl held or with "Select
// points" of the sketch bar on, a click on a vertex adds it to the selection or takes it out, and a drag draws a box
// that adds every vertex inside it. Delete removes the selected vertices together, Esc clears the selection (and
// switches "Select points" off), a plain press on the map ends it. What is selected and the delete itself are the
// edit's (EditableFeatureLayer.Selection.cs); here are the gestures, the box and the note at the top of the map.
// A line drawn in the edit (a cut, a move, an offset) ends the selection: the note is then that line's.
public partial class MapViewer
{
    // a press that moved less than this is a click
    private const double SelectClickSlack = 4;

    private Rectangle? _selectBox;

    private Point? _selectPressedAt;

    private bool _selectNoteIsShown;

    /// <summary>The box being dragged to select vertices, while it shows; for tests.</summary>
    public Rectangle? VertexSelectBoxOnMap => _selectBox is { Visibility: Visibility.Visible } box ? box : null;

    // an edit of a shape, with no line being drawn in it
    private EditableFeatureLayer? VertexSelectLayer
        => CurrentEditingLayer is { } layer && this.Status != MapStatus.Drawing && !IsEditSketching && !IsContinuingLine && !layer.Options.IsMeasureMode
            ? layer
            : null;

    private void MapView_PreviewMouseDownForVertexSelect(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || VertexSelectLayer is not { } layer)
            return;

        var selects = layer.IsSelectingVertices || (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        // a plain press (a vertex taken to drag, a pan, a click on the map) ends the selection and goes on as usual
        if (!selects)
        {
            layer.ClearVertexSelection();

            return;
        }

        e.Handled = true;

        HideEdgeHandle();

        RemoveRightClickOptions();

        _selectPressedAt = e.GetPosition(this.mapView);

        this.mapView.CaptureMouse();
    }

    private void MapView_PreviewMouseMoveForVertexSelect(object sender, MouseEventArgs e)
    {
        if (_selectPressedAt is not { } pressed)
            return;

        e.Handled = true;

        var at = e.GetPosition(this.mapView);

        if (_selectBox is null or { Visibility: not Visibility.Visible } && (at - pressed).Length < SelectClickSlack)
            return;

        if (_selectBox is null)
        {
            _selectBox = new Rectangle { StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 5, 3 }, IsHitTestVisible = false, Opacity = .9 };

            _selectBox.SetResourceReference(Shape.StrokeProperty, "MahApps.Brushes.Highlight");
            _selectBox.Fill = new SolidColorBrush(Color.FromArgb(0x18, 0x25, 0x63, 0xEB));

            this.mapOverlay.Children.Add(_selectBox);
        }

        Canvas.SetLeft(_selectBox, Math.Min(pressed.X, at.X));
        Canvas.SetTop(_selectBox, Math.Min(pressed.Y, at.Y));

        _selectBox.Width = Math.Abs(at.X - pressed.X);
        _selectBox.Height = Math.Abs(at.Y - pressed.Y);

        _selectBox.Visibility = Visibility.Visible;
    }

    private void MapView_PreviewMouseUpForVertexSelect(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _selectPressedAt is not { } pressed)
            return;

        e.Handled = true;

        var at = e.GetPosition(this.mapView);

        var wasBox = VertexSelectBoxOnMap is not null;

        EndVertexSelectPress();

        if (VertexSelectLayer is not { } layer)
            return;

        if (wasBox)
        {
            var first = ScreenToMap(pressed);
            var second = ScreenToMap(at);

            layer.SelectVerticesWithin(new sb.BoundingBox(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)));
        }
        else if (layer.VertexNear(ScreenToMap(at).AsPoint(), ScreenToMap(EditableFeatureLayer.VertexReach)) is { } vertex)
        {
            layer.ToggleSelected(vertex);
        }
    }

    // the mouse was taken away (Alt+Tab, a dialog): no box, nothing selected by it
    private void MapView_LostMouseCaptureForVertexSelect(object sender, MouseEventArgs e)
    {
        if (_selectPressedAt is not null)
            EndVertexSelectPress();
    }

    private void EndVertexSelectPress()
    {
        _selectPressedAt = null;

        if (_selectBox is not null)
            _selectBox.Visibility = Visibility.Collapsed;

        if (this.mapView.IsMouseCaptured)
            this.mapView.ReleaseMouseCapture();
    }

    /// <summary>Clears the selection and switches "Select points" off; true when there was either.</summary>
    private bool EndVertexSelect()
    {
        if (CurrentEditingLayer is not { } layer || (layer.SelectedVertexCount == 0 && !layer.IsSelectingVertices))
            return false;

        EndVertexSelectPress();

        layer.ClearVertexSelection();

        layer.IsSelectingVertices = false;

        return true;
    }

    // the edit's selection or its "Select points" changed: the note at the top follows
    private void EditingLayer_VertexSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditableFeatureLayer.SelectedVertexCount) or nameof(EditableFeatureLayer.IsSelectingVertices))
            ShowVertexSelectNote();
    }

    private void ShowVertexSelectNote()
    {
        // a line drawn in the edit has the note
        if (IsEditSketching)
            return;

        var layer = CurrentEditingLayer;

        if (layer is null || (layer.SelectedVertexCount == 0 && !layer.IsSelectingVertices))
        {
            if (_selectNoteIsShown)
                _editSketchNote?.Hide();

            _selectNoteIsShown = false;

            return;
        }

        var localization = LocalizationManager.Instance;

        var count = LocalizationManager.GetLocalizedNumberString(layer.SelectedVertexCount);

        _editSketchNote?.Show(
            string.Format(localization[layer.IsSelectingVertices ? "map_select_modeNote" : "map_select_note"], count),
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        _selectNoteIsShown = true;
    }

    // why the edit did not do what was asked (a delete that would leave a part too few points), beside the pointer
    private void ShowEditPointerNote(string text)
    {
        var localization = LocalizationManager.Instance;

        _pointerHint?.Show(Mouse.GetPosition(this.mapOverlay), text, localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    }
}
