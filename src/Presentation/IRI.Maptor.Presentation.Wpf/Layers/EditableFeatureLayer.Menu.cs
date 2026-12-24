using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Threading.Tasks;
using System.Collections.Generic;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;
using IRI.Maptor.Presentation.Wpf.Controls.MapMarkers;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using LineSegment = System.Windows.Media.LineSegment;
using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using IRI.Maptor.Presentation.Wpf.Views;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.Data;
using MahApps.Metro.IconPacks;
using Texts = IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Presentation.Wpf.Layers;

// The right-click menu of an edit: which actions it has at a vertex and beside an edge. This part only says what
// can be done at that place and how much each action matters (an EditMenu); the map shows it (RequestEditMenu) as a
// ring of round buttons around the place with a menu of names for the rest (RingMenuView), or as a list of named
// lines (EditMenuView, Options.EditMenuKind), and the actions call back into the edit.
public partial class EditableFeatureLayer
{
    /// <summary>Asks the map to show the menu where the right click was.</summary>
    public Action<EditMenu, MouseButtonEventArgs>? RequestEditMenu;

    private static string? Icon(PackIconMaterialKind kind) => MapOptionsIcon.FromMaterial(kind);

    // How much each action matters: the ring has few buttons and gives them to the highest (the rest are in the menu
    // of "More"). What removes, then what the place is for (continue line, add point; extend and trim when the map
    // offers them), the coordinates, the cuts, reshape, and last what GIS work uses least: move, rotate, the changes
    // to the parts, offset.
    private const int DeletePriority = 100;
    private const int PlacePriority = 90;
    private const int ToEdgePriority = 85;
    private const int CoordinatesPriority = 80;
    private const int CutPriority = 70;
    private const int ReshapePriority = 60;
    private const int MovePriority = 50;
    private const int RotatePriority = 40;
    private const int PartsPriority = 30;
    private const int OffsetPriority = 20;

    private bool IsRingMenu => Options.EditMenuKind == EditMenuKind.Ring;

    /// <summary>
    /// The menu of a vertex, in the order its actions are shown: delete, what an end of a line has ("continue line",
    /// "extend to edge" when the end, carried straight on, meets an edge), "split here" in an edit that may split or
    /// "cut polygon" at a polygon's corner, "join here" where two parts meet, "position on line" on a vertex that
    /// lies on the straight line between its neighbours, reshape, move and rotate, and the coordinates. This method
    /// only says what can be done at the vertex and how much each action matters (its priority): the ring gives its
    /// few buttons to the first ones and puts the rest in the menu of "More" (<see cref="RingMenuLayout.Arrange"/>).
    /// Finish and Cancel are not offered on the ring: the sketch bar and the keys end the edit.
    /// </summary>
    private void RegisterMapOptionsForVertices(MouseButtonEventArgs e, IPoint point, Locateable locateable)
    {
        var items = new List<EditMenuItem>();

        var isLineEnd = !Options.IsMeasureMode && LineEndOf(locateable) is not null;

        var extension = isLineEnd ? FindExtension(locateable) : null;

        // a vertex selected together with others: Delete is for all of them
        var deletesSelection = IsInSelection(locateable) && SelectedVertexCount > 1;

        var deleteText = deletesSelection
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Texts.mapPanel_selection_deleteCount, SelectedVertexCount)
            : Texts.mapPanel_currentPoint_delete;

        items.Add(new EditMenuItem(deleteText, Icon(PackIconMaterialKind.TrashCanOutline), () => { if (deletesSelection) DeleteSelectedVertices(); else TryDeleteVertex(locateable); })
        {
            IsDanger = true,
            Priority = DeletePriority,
        });

        if (isLineEnd && RequestContinueLine is { } continueLine)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_continueLine, Icon(PackIconMaterialKind.VectorPolylinePlus), () => continueLine(locateable)) { Priority = PlacePriority });

        if (extension is not null)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_extendToEdge, Icon(PackIconMaterialKind.RayStartArrow), () => TryExtendToEdge(locateable, extension)) { Priority = ToEdgePriority, IsAdvanced = true });

        if (!isLineEnd && CanSplitAt(locateable))
            items.Add(SplitItem(intoFeatures => SplitWhenSure(() => TrySplitAt(locateable, intoFeatures))));

        // a polygon's corner: a cut or a new stretch of its outline can start here, as from an edge; a line's inner
        // vertex: a new stretch (an end of a line has "continue line" for drawing on)
        var here = new Point(locateable.X, locateable.Y);

        if (HasArea && CanCutPolygons)
            items.Add(CutItem(here));

        // where two parts meet end to end: join them
        if (CanJoinAt(locateable))
            items.Add(new EditMenuItem(Texts.mapPanel_edit_joinHere, EditIcons.JoinHere, () => TryJoinAt(locateable)) { Id = "edit.join.here", Priority = PartsPriority, IsAdvanced = true });

        if (!isLineEnd && IsOnStraightLine(locateable) && RequestPositionOnLine is { } position)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_positionOnLine, Icon(PackIconMaterialKind.Ruler), () => position(locateable)) { Id = "edit.position.line", Priority = PartsPriority, IsAdvanced = true });

        if (CanReshape && (HasArea || !isLineEnd))
            items.Add(ReshapeItem(here));

        // the part taken at this vertex: moved, copied or turned (EditableFeatureLayer.Transform.cs)
        if (CanTransform)
        {
            items.Add(MoveItem(here));
            items.Add(RotateItem(here));
        }

        // the two have one priority, so the ring never shows one without the other
        items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_displayCoordinate, Icon(PackIconMaterialKind.AxisArrowInfo), () => ToggleCoordinateLabel(point, locateable)) { Id = "edit.coordinates.display", Priority = CoordinatesPriority, StartsGroup = true });
        items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_copyCoordinate, Icon(PackIconMaterialKind.ContentCopy), () => CopyCoordinate(point)) { Id = "edit.coordinates.copy", Priority = CoordinatesPriority });

        // a sketch is ended by its own keys and clicks, not from here; the ring is not for ending an edit either.
        // The ring stands around the vertex, which shows the place itself.
        ShowMenu(Offered(items), e, withFinish: !Options.IsNewDrawing && !IsRingMenu, anchor: new System.Windows.Point(point.X, point.Y), marksPlace: false);

        // after the menu: showing it takes away what was shown for the one before
        if (extension is not null)
            RequestPreviewChange?.Invoke(new[] { extension.From, extension.To }, false);
    }

    /// <summary>
    /// The menu of the edited geometry at <paramref name="mapPoint"/> (Web Mercator): when the point is on an edge
    /// (within reach of the edge handle), "delete hole" on the edge of a hole, "add point" there, "trim to edge" on a
    /// piece of a line that sticks out beyond an edge (<see cref="FindTrim"/>), "split here" in an edit that may
    /// split or "cut polygon", reshape, move and rotate, and the offsets. The list also has Finish and Cancel, and is
    /// shown away from an edge with only those; the ring has neither, so away from an edge it is not shown.
    /// </summary>
    /// <returns>Whether a menu was asked for: when not, the map's own right-click options are for this click.</returns>
    public bool ShowEditOptions(MouseButtonEventArgs e, Point mapPoint)
    {
        var hit = CanInsertVertices
            ? FindEdge(mapPoint, _screenToMap(EdgeHandleReach), _screenToMap(VertexReach))
            : null;

        var items = new List<EditMenuItem>();

        var trim = hit is { } found ? FindTrim(found) : null;

        if (hit is { } edge)
        {
            // on the edge of a hole: take it away (the polygon is filled there)
            if (CanDrawInEdit && IsHole(edge.Part))
            {
                items.Add(new EditMenuItem(Texts.mapPanel_edit_deleteHole, Icon(PackIconMaterialKind.VectorSquareRemove), () => TryDeleteHole(edge.Part))
                {
                    Id = "edit.hole.delete",
                    IsDanger = true,
                    Priority = DeletePriority,
                });
            }

            // on the edge at the place the menu was opened for; the new point can be placed by a distance along
            // the line straight away
            items.Add(new EditMenuItem(Texts.map_draw_addPoint, Icon(PackIconMaterialKind.VectorPointPlus), () =>
            {
                if (InsertVertex(edge, edge.Point) is { } added)
                    RequestPositionOnLine?.Invoke(added);
            }) { Priority = PlacePriority });

            if (trim is not null)
                items.Add(new EditMenuItem(Texts.mapPanel_edit_trimToEdge, Icon(PackIconMaterialKind.ContentCut), () => TryTrimToEdge(edge, trim)) { Priority = ToEdgePriority, IsAdvanced = true });

            if (CanSplitAt(edge))
                items.Add(SplitItem(intoFeatures => SplitWhenSure(() => TrySplitAt(edge, intoFeatures))));

            // a polygon is cut with a line drawn from here (EditableFeatureLayer.Shapes.cs), into parts or features
            if (CanCutPolygons)
                items.Add(CutItem(edge.Point));

            // a new stretch of the line or the outline, drawn from here
            if (CanReshape)
                items.Add(ReshapeItem(edge.Point));

            // the part taken at this place: moved, copied or turned (EditableFeatureLayer.Transform.cs)
            if (CanTransform)
            {
                items.Add(MoveItem(edge.Point));
                items.Add(RotateItem(edge.Point));
            }

            // a copy beside the line, or the part itself moved sideways (EditableFeatureLayer.Offset.cs)
            if (CanOffset)
            {
                var offsets = new List<EditMenuItem>();

                if (CanOffsetCopyIntoParts)
                    offsets.Add(new EditMenuItem(Texts.mapPanel_edit_offsetCopy, Icon(PackIconMaterialKind.ContentDuplicate), () => BeginEditSketch(EditSketchKind.OffsetCopy, edge.Point)) { Id = "edit.offset.copy", IsAdvanced = true, Priority = OffsetPriority });

                if (CanOffsetCopyIntoFeatures)
                    offsets.Add(new EditMenuItem(Texts.mapPanel_edit_offsetCopyIntoFeatures, EditIcons.SplitIntoFeatures, () => BeginEditSketch(EditSketchKind.OffsetCopyIntoFeatures, edge.Point)) { Id = "edit.offset.copyFeature", IsAdvanced = true, Priority = OffsetPriority });

                offsets.Add(new EditMenuItem(Texts.mapPanel_edit_offset, Icon(PackIconMaterialKind.ArrowExpandHorizontal), () => BeginEditSketch(EditSketchKind.OffsetMove, edge.Point)) { Id = "edit.offset.move", IsAdvanced = true, Priority = OffsetPriority });

                // one line that opens its ways, as move and rotate; a polygon has only the one way
                items.Add(offsets.Count == 1
                    ? offsets[0]
                    : new EditMenuItem(Texts.mapPanel_currentPart_offset, Icon(PackIconMaterialKind.ArrowExpandHorizontal), offsets) { Id = "edit.offset", IsAdvanced = true, Priority = OffsetPriority });
            }
        }

        items = Offered(items);

        if (IsRingMenu && items.Count == 0)
            return false;

        // the ring stands around the place on the edge the actions are for, marked with a thin circle
        var anchor = hit is { } at ? new System.Windows.Point(at.Point.X, at.Point.Y) : (System.Windows.Point?)null;

        ShowMenu(items, e, withFinish: !IsRingMenu, anchor, marksPlace: true);

        if (trim is not null)
            RequestPreviewChange?.Invoke(trim.Removed, true);

        return true;
    }

    /// <summary>
    /// Asked before a split from the right-click menu runs, as a split is not an everyday change: true to go on.
    /// None (a bare map): the split runs without asking.
    /// </summary>
    public Func<Task<bool>>? RequestConfirmSplit;

    private async void SplitWhenSure(Func<bool> split)
    {
        try
        {
            if (RequestConfirmSplit is { } ask && !await ask())
                return;

            split();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.Print($"EditableFeatureLayer; split failed: {ex}");
        }
    }

    // "split here" groups the two ways to cut: the line stays one feature and gains a part, or its two sides become
    // two features. On the ring a click runs the one used last (into parts at first).
    private static EditMenuItem SplitItem(Action<bool> split)
        => new(Texts.mapPanel_edit_split, EditIcons.SplitHere, new[]
        {
            new EditMenuItem(Texts.mapPanel_edit_splitIntoParts, EditIcons.SplitIntoParts, () => split(false)) { Id = "edit.split.parts" },
            new EditMenuItem(Texts.mapPanel_edit_splitIntoFeatures, EditIcons.SplitIntoFeatures, () => split(true)) { Id = "edit.split.features" },
        })
        {
            Id = "edit.split",
            Priority = CutPriority,
            IsAdvanced = true,
        };

    // "cut polygon" groups its two ways, as "split here" does: the pieces stay parts of one feature, or become features
    private EditMenuItem CutItem(Point start)
        => new(Texts.mapPanel_edit_cutPolygon, EditIcons.CutPolygon, new[]
        {
            new EditMenuItem(Texts.mapPanel_edit_cutIntoParts, EditIcons.SplitIntoParts, () => BeginEditSketch(EditSketchKind.Cut, start)) { Id = "edit.cut.parts" },
            new EditMenuItem(Texts.mapPanel_edit_cutIntoFeatures, EditIcons.SplitIntoFeatures, () => BeginEditSketch(EditSketchKind.CutIntoFeatures, start)) { Id = "edit.cut.features" },
        })
        {
            Id = "edit.cut",
            Priority = CutPriority,
            IsAdvanced = true,
        };

    // "move" groups the move and the two copies, as "split here" groups its two ways: a click on the ring runs the one
    // used last (the move at first)
    private EditMenuItem MoveItem(Point start)
    {
        var kinds = new List<EditMenuItem>
        {
            new(Texts.mapPanel_edit_move, Icon(PackIconMaterialKind.CursorMove), () => BeginEditSketch(EditSketchKind.Move, start)) { Id = "edit.move.move" },
            new(Texts.mapPanel_edit_copyAsPart, Icon(PackIconMaterialKind.ContentDuplicate), () => BeginEditSketch(EditSketchKind.Copy, start)) { Id = "edit.move.copyPart", IsAdvanced = true },
        };

        if (CanCopyIntoFeatures)
            kinds.Add(new EditMenuItem(Texts.mapPanel_edit_copyAsFeature, EditIcons.SplitIntoFeatures, () => BeginEditSketch(EditSketchKind.CopyIntoFeatures, start)) { Id = "edit.move.copyFeature", IsAdvanced = true });

        return new EditMenuItem(Texts.mapPanel_edit_move, Icon(PackIconMaterialKind.CursorMove), kinds)
        {
            Id = "edit.move",
            Priority = MovePriority,
            StartsGroup = true,
        };
    }

    // "rotate" groups its two pivots: the middle of the part, or this place
    private EditMenuItem RotateItem(Point start)
        => new(Texts.mapPanel_edit_rotate, Icon(PackIconMaterialKind.RotateRight), new[]
        {
            new EditMenuItem(Texts.mapPanel_edit_rotate, Icon(PackIconMaterialKind.RotateRight), () => BeginEditSketch(EditSketchKind.Rotate, start)) { Id = "edit.rotate.middle" },
            new EditMenuItem(Texts.mapPanel_edit_rotateAround, Icon(PackIconMaterialKind.Rotate3dVariant), () => BeginEditSketch(EditSketchKind.RotateAround, start)) { Id = "edit.rotate.here" },
        })
        {
            Id = "edit.rotate",
            Priority = RotatePriority,
            IsAdvanced = true,
        };

    // a new stretch of the line or the outline, drawn from here
    private EditMenuItem ReshapeItem(Point start)
        => new(Texts.mapPanel_edit_reshape, EditIcons.Reshape, () => BeginEditSketch(EditSketchKind.Reshape, start))
        {
            Id = "edit.reshape",
            Priority = ReshapePriority,
            IsAdvanced = true,
        };

    // the actions offered now: all of them, or without the advanced ones (the simple interface, the application's
    // rule). Each menu asks once, before it counts its actions.
    private List<EditMenuItem> Offered(List<EditMenuItem> items)
        => OffersAdvancedTools ? items : EditMenuFilter.WithoutAdvanced(items);

    private void ShowMenu(List<EditMenuItem> items, MouseButtonEventArgs e, bool withFinish, System.Windows.Point? anchor, bool marksPlace)
    {
        var menu = new EditMenu(items)
        {
            Kind = Options.EditMenuKind,
            Anchor = anchor,
            MarksPlace = marksPlace,
            FinishText = Texts.mapPanel_edit_finish,
            CancelText = Texts.mapPanel_edit_cancel,
            MoreText = Texts.mapPanel_edit_more,
            Finish = withFinish ? () => FinishEditing() : null,
            Cancel = withFinish ? () => CancelEditing() : null,
        };

        RequestEditMenu?.Invoke(menu, e);
    }

    // shows the coordinates of the vertex beside it, or takes them away
    private void ToggleCoordinateLabel(IPoint point, Locateable locateable)
    {
        if (_primaryVerticesLabelLayer.Items.Any(l => l.Id == locateable.Id))
        {
            _primaryVerticesLabelLayer.Remove(locateable.Id);

            return;
        }

        var displayMode = RequestGetCoordinateDisplayMode?.Invoke();

        var element = new CoordinateMarker(locateable, displayMode);

        _primaryVerticesLabelLayer.Items.Add(new Locateable(AnchorFunctionHandlers.CenterLeft) { Element = element, X = point.X, Y = point.Y, Id = locateable.Id });
    }

    private void CopyCoordinate(IPoint point)
    {
        var mode = RequestGetCoordinateDisplayMode?.Invoke() ?? CoordinateDisplayMode.GeodeticDecimal;

        var mapSettings = RequestGetMapSettings?.Invoke() ?? MapSettings.Default;

        var options = CopyCoordinateOptions.Create(mapSettings.Clipboard_LatLongPrecision, mapSettings.Clipboard_XyPrecision);

        ClipboardHelper.CopyToClipboard(new Point(point.X, point.Y), mode, options, mapSettings.Clipboard_IsLatitudeFirst);
    }
}
