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
// can be done at that place (an EditMenu); the map shows it (RequestEditMenu) as a ring of round buttons around the
// place (RingMenuView, 2026-12-13) or as a list of named lines (EditMenuView, Options.EditMenuKind), and the
// actions call back into the edit.
public partial class EditableFeatureLayer
{
    /// <summary>Asks the map to show the menu where the right click was.</summary>
    public Action<EditMenu, MouseButtonEventArgs>? RequestEditMenu;

    private static string? Icon(PackIconMaterialKind kind) => MapOptionsIcon.FromMaterial(kind);

    // the ring has room for six; these say which stay when there are more (the rest go under "More") and where the
    // ones that are offered everywhere stand
    private const int DeletePriority = 100;
    private const int ActionPriority = 50;
    private const int CoordinatesPriority = 10;
    private const int MorePriority = 5;

    private bool IsRingMenu => Options.EditMenuKind == EditMenuKind.Ring;

    /// <summary>
    /// The menu of a vertex: what an end of a line has ("continue line", "extend to edge" when the end, carried
    /// straight on, meets an edge), what a vertex between two others has ("position on line" when it lies on the
    /// straight line between them, "split here" in an edit that may split), "join here" where two parts meet, then
    /// delete and the coordinates. On the ring what is safe or undone by Ctrl+Z is one click (continue line, extend to
    /// edge, delete, show and copy coordinates, and on a polygon's corner cut and reshape, which change nothing until
    /// their line is finished); what changes the parts of a line and is used less is under "More", a group that
    /// opens on a click: the splits, join here and position on line. Finish and Cancel are not offered: the sketch bar
    /// and the keys end the edit.
    /// </summary>
    private void RegisterMapOptionsForVertices(MouseButtonEventArgs e, IPoint point, Locateable locateable)
    {
        var items = new List<EditMenuItem>();

        var isLineEnd = !Options.IsMeasureMode && LineEndOf(locateable) is not null;

        var extension = isLineEnd ? FindExtension(locateable) : null;

        if (isLineEnd && RequestContinueLine is { } continueLine)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_continueLine, Icon(PackIconMaterialKind.VectorPolylinePlus), () => continueLine(locateable)) { Priority = ActionPriority });

        // where two parts meet end to end: join them (on the ring, under "More")
        var join = CanJoinAt(locateable)
            ? new EditMenuItem(Texts.mapPanel_edit_joinHere, EditIcons.JoinHere, () => TryJoinAt(locateable)) { Id = "edit.join.here", Priority = ActionPriority + 1, IsAdvanced = true }
            : null;

        if (join is not null && !IsRingMenu)
            items.Add(join);

        if (extension is not null)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_extendToEdge, Icon(PackIconMaterialKind.RayStartArrow), () => TryExtendToEdge(locateable, extension)) { Priority = ActionPriority, IsAdvanced = true });

        var positionOnLine = !isLineEnd && IsOnStraightLine(locateable) && RequestPositionOnLine is { } position
            ? new EditMenuItem(Texts.mapPanel_currentPoint_positionOnLine, Icon(PackIconMaterialKind.Ruler), () => position(locateable)) { Id = "edit.position.line", Priority = ActionPriority, IsAdvanced = true }
            : null;

        if (positionOnLine is not null && !IsRingMenu)
            items.Add(positionOnLine);

        var canSplit = !isLineEnd && CanSplitAt(locateable);

        if (canSplit && !IsRingMenu)
            items.Add(SplitItem(intoFeatures => SplitWhenSure(() => TrySplitAt(locateable, intoFeatures))));

        // a vertex selected together with others: Delete is for all of them
        var deletesSelection = IsInSelection(locateable) && SelectedVertexCount > 1;

        var deleteText = deletesSelection
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture, Texts.mapPanel_selection_deleteCount, SelectedVertexCount)
            : Texts.mapPanel_currentPoint_delete;

        items.Add(new EditMenuItem(deleteText, Icon(PackIconMaterialKind.TrashCanOutline), () => { if (deletesSelection) DeleteSelectedVertices(); else TryDeleteVertex(locateable); })
        {
            IsDanger = true,
            Priority = DeletePriority,
            Slot = RingSlot.Left,
        });

        // a polygon's corner: a cut or a new stretch of its outline can start here, as from an edge; a line's inner
        // vertex: a new stretch (an end of a line has "continue line" for drawing on, and no room left)
        var here = new Point(locateable.X, locateable.Y);

        if (HasArea && CanCutPolygons)
            items.Add(CutItem(here));

        if (CanReshape && (HasArea || !isLineEnd))
            items.Add(ReshapeItem(here));

        // the part taken at this vertex: moved, copied or turned (EditableFeatureLayer.Transform.cs)
        if (CanTransform)
        {
            items.Add(MoveItem(here));
            items.Add(RotateItem(here));
        }

        items = Offered(items);

        var display = new EditMenuItem(Texts.mapPanel_currentPoint_displayCoordinate, Icon(PackIconMaterialKind.AxisArrowInfo), () => ToggleCoordinateLabel(point, locateable)) { Id = "edit.coordinates.display" };

        var copy = new EditMenuItem(Texts.mapPanel_currentPoint_copyCoordinate, Icon(PackIconMaterialKind.ContentCopy), () => CopyCoordinate(point)) { Id = "edit.coordinates.copy" };

        if (IsRingMenu)
        {
            var coordinates = new[]
            {
                new EditMenuItem(display.Text, display.Icon, display.Run!) { Id = display.Id, Priority = CoordinatesPriority },
                new EditMenuItem(copy.Text, copy.Icon, copy.Run!) { Id = copy.Id, Priority = CoordinatesPriority },
            };

            // two clicks for what changes the parts of the line and is used less: the splits, join, position on line
            var more = new List<EditMenuItem>();

            if (canSplit)
                more.AddRange(SplitItem(intoFeatures => SplitWhenSure(() => TrySplitAt(locateable, intoFeatures))).Children);

            if (join is not null)
                more.Add(join);

            if (positionOnLine is not null)
                more.Add(positionOnLine);

            // before the room is counted: what is not offered takes no place
            more = Offered(more);

            // The coordinates have buttons of their own while the ring has room for all. When it has not (move and
            // rotate took two places), they go under "More" with the rest, so the ring keeps one "More" and never
            // puts that group into a second list of what did not fit.
            if (items.Count + coordinates.Length + (more.Count > 0 ? 1 : 0) <= RingMenuLayout.SlotCount)
                items.AddRange(coordinates);
            else
                more.AddRange(coordinates);

            if (more.Count > 0)
            {
                items.Add(new EditMenuItem(Texts.mapPanel_edit_more, Icon(PackIconMaterialKind.DotsHorizontal), more)
                {
                    Id = "edit.vertex.more",
                    OpensOnClick = true,
                    Priority = MorePriority,
                    Slot = RingSlot.Right,
                });
            }
        }
        else
        {
            items.Add(new EditMenuItem(display.Text, display.Icon, display.Run!) { StartsGroup = true });
            items.Add(copy);
        }

        // a sketch is ended by its own keys and clicks, not from here; the ring is not for ending an edit either.
        // The ring stands around the vertex, which shows the place itself.
        ShowMenu(items, e, withFinish: !Options.IsNewDrawing && !IsRingMenu, anchor: new System.Windows.Point(point.X, point.Y), marksPlace: false);

        // after the menu: showing it takes away what was shown for the one before
        if (extension is not null)
            RequestPreviewChange?.Invoke(new[] { extension.From, extension.To }, false);
    }

    /// <summary>
    /// The menu of the edited geometry at <paramref name="mapPoint"/> (Web Mercator): when the point is on an edge
    /// (within reach of the edge handle), "add point" there, "split here" in an edit that may split, and "trim to
    /// edge" on a piece of a line that sticks out beyond an edge (<see cref="FindTrim"/>). The list also has Finish
    /// and Cancel, and is shown away from an edge with only those; the ring has neither, so away from an edge it is
    /// not shown.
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
            // on the edge at the place the menu was opened for; the new point can be placed by a distance along
            // the line straight away
            items.Add(new EditMenuItem(Texts.map_draw_addPoint, Icon(PackIconMaterialKind.VectorPointPlus), () =>
            {
                if (InsertVertex(edge, edge.Point) is { } added)
                    RequestPositionOnLine?.Invoke(added);
            }) { Priority = ActionPriority });

            if (CanSplitAt(edge))
                items.Add(SplitItem(intoFeatures => SplitWhenSure(() => TrySplitAt(edge, intoFeatures))));

            if (trim is not null)
                items.Add(new EditMenuItem(Texts.mapPanel_edit_trimToEdge, Icon(PackIconMaterialKind.ContentCut), () => TryTrimToEdge(edge, trim)) { Priority = ActionPriority, IsAdvanced = true });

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

            // a copy beside the line, or the part itself moved sideways (EditableFeatureLayer.Offset.cs): used less
            // and it changes the parts, so on the ring it is two clicks, under More
            if (CanOffset)
            {
                var offsets = new List<EditMenuItem>();

                if (CanOffsetCopyIntoParts)
                    offsets.Add(new EditMenuItem(Texts.mapPanel_edit_offsetCopy, Icon(PackIconMaterialKind.ContentDuplicate), () => BeginEditSketch(EditSketchKind.OffsetCopy, edge.Point)) { Id = "edit.offset.copy", IsAdvanced = true });

                if (CanOffsetCopyIntoFeatures)
                    offsets.Add(new EditMenuItem(Texts.mapPanel_edit_offsetCopyIntoFeatures, EditIcons.SplitIntoFeatures, () => BeginEditSketch(EditSketchKind.OffsetCopyIntoFeatures, edge.Point)) { Id = "edit.offset.copyFeature", IsAdvanced = true });

                offsets.Add(new EditMenuItem(Texts.mapPanel_edit_offset, Icon(PackIconMaterialKind.ArrowExpandHorizontal), () => BeginEditSketch(EditSketchKind.OffsetMove, edge.Point)) { Id = "edit.offset.move", IsAdvanced = true });

                if (IsRingMenu)
                {
                    items.Add(new EditMenuItem(Texts.mapPanel_edit_more, Icon(PackIconMaterialKind.DotsHorizontal), offsets)
                    {
                        Id = "edit.edge.more",
                        OpensOnClick = true,
                        Priority = MorePriority,
                        Slot = RingSlot.Right,
                    });
                }
                else
                {
                    items.AddRange(offsets);
                }
            }

            // on the edge of a hole: take it away (the polygon is filled there)
            if (CanDrawInEdit && IsHole(edge.Part))
            {
                items.Add(new EditMenuItem(Texts.mapPanel_edit_deleteHole, Icon(PackIconMaterialKind.VectorSquareRemove), () => TryDeleteHole(edge.Part))
                {
                    Id = "edit.hole.delete",
                    IsDanger = true,
                    Priority = DeletePriority,
                    Slot = RingSlot.Left,
                });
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
            Priority = ActionPriority,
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
            Priority = ActionPriority + 1,
            Slot = RingSlot.Top,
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
            Priority = ActionPriority - 1,
            Slot = RingSlot.Bottom,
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
            Priority = ActionPriority - 1,
            Slot = RingSlot.UpperLeft,
            IsAdvanced = true,
        };

    // a new stretch of the line or the outline, drawn from here
    private EditMenuItem ReshapeItem(Point start)
        => new(Texts.mapPanel_edit_reshape, EditIcons.Reshape, () => BeginEditSketch(EditSketchKind.Reshape, start))
        {
            Id = "edit.reshape",
            Priority = ActionPriority,
            Slot = RingSlot.UpperRight,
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
