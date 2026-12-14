using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Wpf.Controls.MapMarkers;
using IRI.Maptor.Presentation.Wpf.Models;

using Texts = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>What deleting the selected vertices came to.</summary>
public enum VertexDeleteOutcome
{
    /// <summary>No vertex is selected.</summary>
    NothingSelected,

    /// <summary>The selected vertices were deleted, as one step of undo.</summary>
    Deleted,

    /// <summary>Nothing was deleted: a line would be left with fewer than two points, or a ring with fewer than three.</summary>
    TooFewLeft,
}

// Multi-vertex select (step 9 of the edit tools, 2026-12-14): several vertices of the edit selected together, to
// delete them together as one step of undo. Which vertices are selected is VertexSelection's; here the selection is
// applied to the shape: its handles are shown selected, and the delete is made. The one current vertex (the
// selected one of the vertices list, of the geometry details) stays what it was and is not part of this. The
// selection is of the vertices as they are: whatever builds the shape again (undo, redo, a replace) ends it.
public partial class EditableFeatureLayer
{
    private readonly VertexSelection _selection = new();

    private bool _isSelectingVertices;

    /// <summary>
    /// "Select points" of the sketch bar: while it is on, the map takes a click on a vertex and a dragged box as
    /// selecting, with no Ctrl.
    /// </summary>
    public bool IsSelectingVertices
    {
        get => _isSelectingVertices;
        set
        {
            if (_isSelectingVertices == value)
                return;

            _isSelectingVertices = value;

            RaisePropertyChanged();
        }
    }

    /// <summary>Shows a short note beside the pointer (why a delete was not made). Set by the map.</summary>
    public Action<string>? RequestPointerNote;

    private RelayCommand? _deleteSelectedVerticesCommand;

    /// <summary>Deletes the vertices selected together (<see cref="DeleteSelectedVertices"/>).</summary>
    public RelayCommand DeleteSelectedVerticesCommand
        => _deleteSelectedVerticesCommand ??= new RelayCommand(param => DeleteSelectedVertices(), param => SelectedVertexCount > 0);

    /// <summary>
    /// What the user's Delete does with a selection: <see cref="TryDeleteSelectedVertices"/>, and a note beside the
    /// pointer when a part would be left with too few points.
    /// </summary>
    public VertexDeleteOutcome DeleteSelectedVertices()
    {
        var outcome = TryDeleteSelectedVertices();

        if (outcome == VertexDeleteOutcome.TooFewLeft)
            RequestPointerNote?.Invoke(Texts.map_select_tooFew);

        return outcome;
    }

    /// <summary>How many vertices are selected together.</summary>
    public int SelectedVertexCount => _selection.Count;

    /// <summary>The selected vertices as map points (Web Mercator), first selected first.</summary>
    public IReadOnlyList<Point> GetSelectedPoints() => _selection.Vertices.Select(v => new Point(v.X, v.Y)).ToList();

    public bool IsInSelection(Locateable vertex) => vertex is not null && _selection.Contains(vertex);

    /// <summary>The vertex nearest to <paramref name="mapPoint"/> within <paramref name="reach"/> (map units), or null.</summary>
    public Locateable? VertexNear(Point mapPoint, double reach)
    {
        Locateable? nearest = null;

        var best = reach * reach;

        foreach (var vertex in _addresses.Keys)
        {
            var dx = vertex.X - mapPoint.X;
            var dy = vertex.Y - mapPoint.Y;

            var distance = dx * dx + dy * dy;

            if (distance <= best)
            {
                best = distance;
                nearest = vertex;
            }
        }

        return nearest;
    }

    /// <summary>
    /// Adds a vertex of the shape to the selection, or takes it out when it was in. True when it is selected now;
    /// false also for what is not a vertex of the shape.
    /// </summary>
    public bool ToggleSelected(Locateable vertex)
    {
        if (vertex is null || !_addresses.ContainsKey(vertex))
            return false;

        var selected = _selection.Toggle(vertex);

        ShowInSelection(vertex, selected);

        RaisePropertyChanged(nameof(SelectedVertexCount));

        return selected;
    }

    /// <summary>Adds every vertex inside <paramref name="box"/> (Web Mercator) to the selection; returns how many were added.</summary>
    public int SelectVerticesWithin(BoundingBox box)
    {
        var added = 0;

        // in the order of the shape, part after part
        foreach (var vertex in _parts.SelectMany(p => p.Vertices))
        {
            if (!box.Covers(new Point(vertex.X, vertex.Y)) || !_selection.Add(vertex))
                continue;

            ShowInSelection(vertex, true);

            added++;
        }

        if (added > 0)
            RaisePropertyChanged(nameof(SelectedVertexCount));

        return added;
    }

    /// <summary>Selects no vertex.</summary>
    public void ClearVertexSelection()
    {
        if (_selection.Count == 0)
            return;

        foreach (var vertex in _selection.Vertices)
            ShowInSelection(vertex, false);

        _selection.Clear();

        RaisePropertyChanged(nameof(SelectedVertexCount));
    }

    /// <summary>
    /// Deletes the selected vertices, all or none, as one step of undo. None when a part would be left with too few
    /// points (a line with fewer than two, a ring with fewer than three): a part or a hole is not deleted this way.
    /// </summary>
    public VertexDeleteOutcome TryDeleteSelectedVertices()
    {
        if (_selection.Count == 0)
            return VertexDeleteOutcome.NothingSelected;

        var minimumPoints = _webMercatorGeometry.IsRingBase() ? 3 : 2;

        var chosen = _selection.Vertices.Where(_addresses.ContainsKey).Select(v => (Vertex: v, Address: _addresses[v])).ToList();

        if (chosen.GroupBy(c => c.Address.Part).Any(part => (part.Key.Geometry.Points?.Count ?? 0) - part.Count() < minimumPoints))
            return VertexDeleteOutcome.TooFewLeft;

        // from the end of each part, so the places of those still to go do not change
        AsOneUndoStep(() =>
        {
            foreach (var (vertex, _) in chosen.OrderByDescending(c => c.Address.Index))
                TryDeleteVertex(vertex);
        });

        ClearVertexSelection();

        return VertexDeleteOutcome.Deleted;
    }

    // the handle of a vertex in view; one made later asks IsInSelection (MakeVertexElement)
    private static void ShowInSelection(Locateable vertex, bool selected)
    {
        if (vertex.CreatedElement is VertexHandle handle)
            handle.IsInSelection = selected;
    }

    // the vertices are gone or made again: nothing of them is selected
    private void ForgetVertexSelection()
    {
        if (_selection.Count == 0)
            return;

        _selection.Clear();

        RaisePropertyChanged(nameof(SelectedVertexCount));
    }
}
