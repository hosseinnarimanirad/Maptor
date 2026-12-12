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

// The right-click menu of an edit: which lines it has at a vertex and beside an edge. This part only says what
// can be done at that place (an EditMenu); the map shows it (RequestEditMenu) and the lines call back into the
// edit. It took the place of the ring of round buttons, which had five places and no names (2026-12-12).
public partial class EditableFeatureLayer
{
    /// <summary>Asks the map to show the menu where the right click was.</summary>
    public Action<EditMenu, MouseButtonEventArgs>? RequestEditMenu;

    private static string? Icon(PackIconMaterialKind kind) => MapOptionsIcon.FromMaterial(kind);

    /// <summary>
    /// The menu of a vertex: what an end of a line has ("continue line", "extend to edge" when the end, carried
    /// straight on, meets an edge), what a vertex between two others has ("position on line" when it lies on the
    /// straight line between them, "split here" in an edit that may split), then delete and the coordinates.
    /// </summary>
    private void RegisterMapOptionsForVertices(MouseButtonEventArgs e, IPoint point, Locateable locateable)
    {
        var items = new List<EditMenuItem>();

        var isLineEnd = !Options.IsMeasureMode && LineEndOf(locateable) is not null;

        var extension = isLineEnd ? FindExtension(locateable) : null;

        if (isLineEnd && RequestContinueLine is { } continueLine)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_continueLine, Icon(PackIconMaterialKind.VectorPolylinePlus), () => continueLine(locateable)));

        if (extension is not null)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_extendToEdge, Icon(PackIconMaterialKind.RayStartArrow), () => TryExtendToEdge(locateable, extension)));

        if (!isLineEnd && IsOnStraightLine(locateable) && RequestPositionOnLine is { } position)
            items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_positionOnLine, Icon(PackIconMaterialKind.Ruler), () => position(locateable)));

        if (!isLineEnd && CanSplitAt(locateable))
            items.Add(SplitItem(intoFeatures => TrySplitAt(locateable, intoFeatures)));

        items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_delete, Icon(PackIconMaterialKind.TrashCanOutline), () => TryDeleteVertex(locateable)) { IsDanger = true });

        items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_displayCoordinate, Icon(PackIconMaterialKind.AxisArrowInfo), () => ToggleCoordinateLabel(point, locateable)) { StartsGroup = true });

        items.Add(new EditMenuItem(Texts.mapPanel_currentPoint_copyCoordinate, Icon(PackIconMaterialKind.ContentCopy), () => CopyCoordinate(point)));

        // a sketch is ended by its own keys and clicks, not from here
        ShowMenu(items, e, withFinish: !Options.IsNewDrawing);

        // after the menu: showing it takes away what was shown for the one before
        if (extension is not null)
            RequestPreviewChange?.Invoke(new[] { extension.From, extension.To }, false);
    }

    /// <summary>
    /// The menu of the edited geometry at <paramref name="mapPoint"/> (Web Mercator): Finish and Cancel, and, when
    /// the point is on an edge (within reach of the edge handle), "add point" there, "split here" in an edit that
    /// may split, and "trim to edge" on a piece of a line that sticks out beyond an edge (<see cref="FindTrim"/>).
    /// </summary>
    public void ShowEditOptions(MouseButtonEventArgs e, Point mapPoint)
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
            items.Add(new EditMenuItem(Texts.map_draw_addPoint, Icon(PackIconMaterialKind.VectorPolylinePlus), () =>
            {
                if (InsertVertex(edge, edge.Point) is { } added)
                    RequestPositionOnLine?.Invoke(added);
            }));

            if (CanSplitAt(edge))
                items.Add(SplitItem(intoFeatures => TrySplitAt(edge, intoFeatures)));

            if (trim is not null)
                items.Add(new EditMenuItem(Texts.mapPanel_edit_trimToEdge, Icon(PackIconMaterialKind.ContentCut), () => TryTrimToEdge(edge, trim)));
        }

        ShowMenu(items, e, withFinish: true);

        if (trim is not null)
            RequestPreviewChange?.Invoke(trim.Removed, true);
    }

    // "split here" opens the two ways to cut: the line stays one feature and gains a part, or its two sides become
    // two features
    private static EditMenuItem SplitItem(Action<bool> split)
        => new(Texts.mapPanel_edit_split, EditIcons.SplitHere, new[]
        {
            new EditMenuItem(Texts.mapPanel_edit_splitIntoParts, EditIcons.SplitIntoParts, () => split(false)),
            new EditMenuItem(Texts.mapPanel_edit_splitIntoFeatures, EditIcons.SplitIntoFeatures, () => split(true)),
        });

    private void ShowMenu(List<EditMenuItem> items, MouseButtonEventArgs e, bool withFinish)
    {
        var menu = new EditMenu(items)
        {
            FinishText = Texts.mapPanel_edit_finish,
            CancelText = Texts.mapPanel_edit_cancel,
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
