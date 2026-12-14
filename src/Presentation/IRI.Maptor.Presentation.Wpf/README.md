# IRI.Maptor.Presentation.Wpf

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Presentation.Wpf?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Presentation.Wpf/)
[![Target](https://img.shields.io/badge/net8.0--windows-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)

The WPF UI tier of the Maptor stack. It hosts the central `MapViewer` control together with the
MVVM infrastructure, layer model, cartography primitives, map-marker controls, and WPF resource
dictionaries that Maptor-based desktop applications build on. Targets .NET 8.0 on Windows with
both WPF and Windows Forms enabled.

## Installation

```bash
dotnet add package IRI.Maptor.Presentation.Wpf
```

Requires Windows (WPF). Alternatively, add `IRI.Maptor.Presentation.Wpf.csproj` to your solution and
reference it from your WPF app.

## Features

- `MapViewer` control (`IRI.Maptor.Presentation.Wpf.Controls` XAML namespace) with companion views: sketch bar,
  geometry editor, coordinate panel, go-to (geodetic/projected), map extent panel, legends, and
  scalebar.
- MVVM building blocks: `ViewModelBase`, `RelayCommand`, and the abstract `MapViewModelBase` that
  drives the map, plus the `IDialogService` dialog abstraction.
- Layer model: `BaseLayer` and concrete layers such as `FeatureLayer`, `VectorLayer`,
  `RasterLayer`, `TileServiceLayer`, `GridLayer`, `GroupLayer`, `DrawingLayer`,
  `EditableFeatureLayer`, and `ClusteredPointLayer`.
- Ready-made time-based overlays:
  - `DayNightLayers.Create(source)`: the night side with its twilight bands.
  - `SatelliteLayers.Create(source, style?)`: satellite positions, names, and for the selected one its track, the area that sees it and its imaging swath. It also draws the source's region for passes, and a highlighted pass in bold. `SatelliteLayerStyle` sets the colours and sizes. `SatelliteLayers.HitTest(map, source, mouseEvent)` finds the satellite under the mouse, within 10 pixels.
  - `MapClockBinding` keeps either layer in step with a `MapClock`. On each tick it sets the source's time and redraws the layer in place, so the legend row is kept. A burst of ticks gives one redraw.
- Snapping while drawing, measuring and editing: a new point, or a dragged vertex of the geometry being edited, jumps onto a nearby point of the map's vector layers or of the user's drawings. A marker shows the target and a small label beside it says what it is and which layer it belongs to (for example "Vertex — Towers"). It works with any `MapViewer` and needs no set-up:
  - Five kinds, tried in this order, the first one in range winning: line end (filled square), vertex (open square), intersection (X), midpoint (triangle), edge (circle).
  - The sketch bar has a magnet toggle (on by default) and a list to choose the kinds, the drawings (one entry for all of them) and the layers. Holding Ctrl places a point freely.
  - The snap distance and the kinds are map settings: `Snapping_TolerancePixels` (10; `MapSettingsModel` keeps it within 5 to 25) and `Snapping_ToEnds`, `Snapping_ToVertices`, `Snapping_ToIntersections`, `Snapping_ToMidpoints`, `Snapping_ToEdges`. An application saves them with its other map settings and can show the distance in its own settings window.
  - The layers left out are kept in the project file (`MapProject.SnapExcludedLayerNames`, by layer name), and so is the drawings entry (`SnapExcludesDrawings`).
  - The classes are in `Snapping/`: `SnapLayerChoice` (on/off, the drawings entry and the layers, at `SketchBarViewModel.Snapping`), `MapSnapCache` (the index for the current extent; nothing is indexed above 50,000 vertices in view), `MapSnapper` (the point to use for a map point, and where a snap came from) and `SnapMarker`. The engine itself is UI-free: `SnapIndex` and `SnapEngine` in IRI.Maptor.Core.Spatial.
  - Not snapped: rectangle drawing, identify, and markers such as text labels (which are not targets either).
- Guides while drawing a line or polygon and while measuring: near the extension of the segment just drawn, or the perpendicular at its end, the point goes onto a dashed guide; holding Shift locks the direction to 15° steps from that segment (from north for the first one). A line end or vertex still wins over a guide, and where a guide crosses an existing edge the point lands on the crossing. Guides are suspended together with snapping (the magnet toggle, or Ctrl). `MapDrawingAids` weighs snapping and guides for one pointer position and `GuideOverlay` draws the guide; the guide engine is in IRI.Maptor.Core.Spatial.
- A box beside the point being placed shows the segment's ground length (L), its turn from the previous segment (A) and its bearing (B), under what the point snapped to or the guide it is on. Pressing L, A or B and typing a number fixes that value (Tab moves between length and direction, Enter or a click places the point, Esc drops the typed values); a typed length alone is laid along the snapped direction or the guide, so a line can be extended by an exact distance. `SegmentInput` turns the typed characters into a `SegmentConstraint`, `CursorBox` shows the values, and `MapDrawingAids` puts typed values before snapping and guides.
- Guides from an existing edge: the fourth right-click option while drawing makes the edge under the pointer the reference (the same option removes it; nothing is picked by moving the pointer). It is highlighted, and its extension, the perpendicular to it and the parallel to it (through the last placed vertex) become guides; near the perpendicular's foot the point lands on the edge at 90°. Esc or the same option removes it. `ReferenceEdgePicker` holds and picks the edge, `MapSnapper.EdgeAt` finds the edge under a point, and `MapDrawingAids` adds its guides.
- The same aids apply while a vertex of the geometry being edited is dragged: the box, the typed values and the angle steps are for the segment from the vertex before it, and guides come from the segments on both sides (`EditableFeatureLayer.GetVertexNeighbours`). Releasing the mouse places the vertex.
- Two map settings switch the aids, both on by default and shown as check boxes in the snapping pop-up: `Snapping_ShowGuides` (guides, angle steps, the reference edge) and `Snapping_ShowCursorBox` (the box and typed values). An application that stores map settings by name adds these two names to what it saves.
- Drawing and editing keys: Enter, a double-click or a click on the last point finishes a drawing; Backspace takes back the last point; Esc clears a typed value, then removes the reference edge, then cancels; Ctrl+Z / Ctrl+Y undo and redo each point or change. While a geometry is edited, every vertex has a square handle (`VertexHandle`, the first one a little bigger); pointing at an edge shows a diamond (`EdgeHandleMarker`) where a click adds a vertex (or a press and drag adds and moves it), and Delete removes the selected vertex. Above 2,000 vertices in view no handles are drawn (`EditableFeatureLayer.MaxHandlesInView`). `PointerHint` shows a short note beside the pointer, for example why a drawing cannot be finished yet.
- Trim and extend to an edge, while a line is edited: a right click on its first or last vertex offers **Extend to edge** when that end, carried straight on, meets an edge inside the view (the end moves onto it); a right click beside a piece that sticks out beyond an edge offers **Trim to edge** (the piece from the crossing to the end is removed). While the option is offered the map shows the change: a dashed line for what is added, a red band for what is removed (`ChangePreview`). Each is one step of undo. The edges are those of the layers and drawings checked in the snapping list, whether snapping is switched on or not, and the other lines of the edited geometry; `MapSnapper.EdgesInView` hands them out once the view is fully loaded, `EditableFeatureLayer.FindExtension` / `FindTrim` offer the change and `TryExtendToEdge` / `TryTrimToEdge` apply it. The maths is UI-free: `LineTrimExtend` in IRI.Maptor.Core.Spatial. Not offered for polygons, for a piece between two crossings, or at a crossing of the line with itself.
- Trace, while drawing: with the map setting `Snapping_Trace` on (the button beside the magnet in `SketchBarView`, or the key T), a click on an edge after a point on an edge places the points along the edges between the two, in every draw phase that places points (a new drawing, a line being continued, a line drawn in an edit). The way is the shortest along the edges of `MapSnapper.EdgesInView` and the shape's own finished parts (never the stretch being drawn); Tab takes the other way round, Ctrl held draws straight, and Backspace or Ctrl+Z takes the stretch back whole (`EditableFeatureLayer.AsOneUndoStep`, `TracedStretches`). The way is shown broad with a small label (`TraceMarks`). With guides or typed values in force, before the edges of the view are loaded, or past 2,000 points, the click draws straight. `DrawingTracer` keeps the network while the edges stay the same; the wiring is in `Views/Map/MapViewer.Trace.cs`; the maths is UI-free: `EdgeTrace` in IRI.Maptor.Core.Spatial. An application that stores map settings by name adds `Snapping_Trace` to what it saves.
- A point at a distance along a line, while a line or polygon is edited: **Add point** in the right-click options of an edge puts the point where the click was and opens the position box beside it (`PositionBox`); a right click on a vertex that lies on the straight line between its neighbours offers **Position on line** (under **More** on the ring), which opens the same box. Type a distance in metres on the ground or a percentage, of the edge between the two neighbours or (for a line) of the whole line, measured from either end; the map shows the measured piece as a band with its length and a mark on the place (`MeasuredPiece`); the box can be dragged by its background, and the mouse wheel over a field changes its number (1 a notch, Ctrl 10, Shift 0.1), and Enter puts the point there as one step of undo. A digit typed while the box is open starts typing in it; a click on the map takes it away. The box only holds the values: `WebMercatorLinePosition` (IRI.Maptor.Core.Spatial) turns them into a place, `EditableFeatureLayer.TryPlaceBetweenNeighbours` / `TryPlaceOnLine` move the vertex.
- Split a line, in an edit that asked for it (`GeometryEditSubject.CanSplit`; the edit of a drawing does): a right click on an inner vertex or beside an edge offers **Split here**, and the position box has a **Split** button. The line becomes two lines that share the point of the cut (a single line comes back from the edit as a multi-line), each edited on like any part; one step of undo. A cut is made one of two ways (`TrySplitAt(…, intoFeatures)`): **Split into parts** (the line stays one feature and gains a part) or **Split into features** (its two sides become two features). "Split here" in the right-click menu groups these two; the position box has a button for each. The right-click menu of an edit, on a vertex or beside an edge, is a ring of up to six round buttons around the place, in the look of the older ring (flat, filled, a white rim; they fly out from the place when it opens), with the map seen between them and in the middle (`RingMenuView`; the actions are `EditMenu` / `EditMenuItem`, built in `EditableFeatureLayer.Menu.cs`; where the buttons go is `RingMenuLayout`). It has no Finish and Cancel (the sketch bar and the keys end an edit), so away from an edge a right click gets the map's own options. At a vertex the vertex shows the place; on an edge a thin circle marks it. The name of the button under the pointer shows under the ring. A group (Split here, Coordinates) runs its default on a click, the action of it used last while the application runs (`EditMenuDefaults`; never one that removes something), and shows its actions in place of the other buttons when the pointer rests on it for 0.5 s; a group carries a small white disc on its outer rim with a chevron pointing outwards; it closes when the pointer leaves the ring. An action can ask for a place (the buttons stand side by side on an arc over the point, with no gap between two; `EditMenuItem.Slot` Left puts Delete at its left end, Right puts Coordinates at its right end); with more than six actions the five of highest `Priority` keep a button and **More** opens the rest in the list (`EditMenuView`). Near the edge of the map the ring opens out as a fan. Esc steps back (the list, the group) and then closes it. The menus of an edit stand on a canvas of their own above the marks of the map (a trim or extend preview, the edge marker), so nothing covers them. A split from the menu or the position box is asked about first (`EditableFeatureLayer.RequestConfirmSplit`; the map asks with its dialog service, a bare map does not ask). An extension is previewed as a green dashed line. `EditableFeatureLayerOptions.EditMenuKind = List` brings back the list of named lines with Finish and Cancel on top. The other right-click options of the map are still the older ring of round buttons (`MapThreeOptions`, …). While the line is to become more than one feature, each feature is drawn in a colour of its own with a tag beside it (`EditableFeatureLayer.Pieces.cs`, `PieceTag`): "keeps ID 57" (or "kept" for a drawing) and "new", with the part count when a feature has several parts; a click on a "new" tag makes that feature the one that keeps the ID, and parts no cut into features has touched go with it. A line that stays one feature shows none of this. The parts list of the geometry details shows the same and can take one part out as a feature (**Make a feature**), move the ID (**Keep ID here**) or put a part back (**Back into the feature**). The **Multi part** tab of the edit bar counts the parts ("2 / 4", `PartPosition`) says what accepting will give ("1 kept, 2 new"), and has **Each part a feature** / **One feature** for the whole line at once, with no cut (`TrySeparateAllParts`, `TryJoinAllParts`). Parts that meet end to end at exactly one place are joined back by **Join here** on that point (under **More** on the ring) or **Join touching parts** in the tab (`EditableFeatureLayer.Join.cs`, `TryJoinAt`, `TryJoinTouchingParts`, built on `LineMerge`; one undo step; a "new" piece joins the feature that keeps the ID). In the attribute table, **Merge features** (`SelectedLayer.MergeCommand`, `MergeFeatures`) makes two or more chosen line rows one: the row chosen first keeps its ID, row and attributes and gets all the lines, joined where ends are at exactly the same place and parts of a multi-line where they are not; the others are deleted (one updated + n−1 deleted in the pending changes), after a yes/no question. A line drawing has **Merge with…** in its options: the user then clicks, one after another, the line drawings to merge into it (each lit in its colour under the pointer, `DrawingPickMarks`), until Esc or a right click (`MapViewModelBase.MergeDrawingItems`, `RequestPickDrawingsToMerge`; the geometry from `MergedLines`, shared with the table). A drawing split into features gives new drawings in the colour their side had on the map (`EditableFeatureLayerOptions.PartColors`, `SplitPieces.WithFirstParts`). The caller reads the outcome with `SplitPieces.Of(before, after, options.PartFeatures)`; undo and redo take the features with the geometry.
- A line drawn in an edit (`EditableFeatureLayer.Shapes.cs`; the map draws it when the edit's `RequestEditSketch` is set, as `MapViewer` does): on an edge of a polygon, in an edit that may split, the ring offers **Cut polygon** (top; **Cut into parts** / **Cut into features**), and on an edge of a polygon or a line **Reshape** (upper right); a polygon's corner offers both too, starting there, and an inner vertex of a line offers **Reshape** (an end of a line has **Continue line** instead). The user clicks across the polygon, or a new way, and a click back on the outline ends it (Enter or a double click too; Backspace and Ctrl+Z take the last point back; Esc or a right click leave with no change); points snap, also to the edited shape, and guides and typed values work as in a drawing. While it is drawn the map tints what it would make (`EditSketchMarks`): the pieces of a cut in their piece colours, what a reshape adds in green and takes off in red; a dark note at the top says what to do (`MapNote`, shared with merge-drawings' `DrawingPickMarks`). A cut (`TryCut`, maths in `PolygonCut`) gives a multipolygon: into parts, one feature; into features, the biggest piece of each polygon keeps the feature and the others are new, with the tags of a split line (all rings of a polygon are in one feature; `SplitPieces` gives polygons back per feature). A reshape (`TryReshape`; `PolygonReshape` keeps the bigger of the two shapes the new way can make, `LineReshape` replaces the stretch between its ends). The **Multi part** tab has **Add hole** (`AddHoleCommand`, a ring inside one polygon, crossing nothing) and **Add part** (`AddPartCommand`, a ring outside the polygons, or a new line); a click on the first point closes a ring. A right click on the edge of a hole offers **Delete hole** (`TryDeleteHole`). Each change is one step of undo; a line that makes nothing leaves a note why under the pointer and the drawing goes on.
- Offset, in an edit (`EditableFeatureLayer.Offset.cs`, `MapViewer.Offset.cs`; offered when the edit's `RequestEditSketch` is set): under **More** on the menu of an edge, **Offset copy** (a line's parallel copy, a new part), **Offset copy as a feature** (lines, in an edit that may split) and **Offset (move)** (the line itself moves; a polygon grows or shrinks with sharp corners, its holes the other way); `EditableFeatureLayer.OffsetCommand` (the **Offset** button of the sketch bar) starts the kind used last. The pointer gives the side and the distance through snapping; the distance shows in `MapValueBox` (the look of `PositionBox`: both are built on `MapNumberField` and `MapBoxChrome`), where a digit starts typing it in ground metres and **Other side** flips it; what is added is drawn green and what is taken away red (`ShapeChangeMarks`), as `ChangePreview` does; a click or Enter places it as one step of undo, Esc or a right click leaves. Only the part under the click is offset; a polygon with no room for the distance is not changed, and a polygon is never copied (a ring inside another is a hole in an edit). The shapes come from `ShapeOffset` in Core.Spatial.
- Move, copy and rotate, in an edit (`EditableFeatureLayer.Transform.cs`, `MapViewer.Transform.cs`; offered when the edit's `RequestEditSketch` is set): the menu of a vertex or an edge has **Move** at the bottom (with **Copy as part** and **Copy as feature**; a click runs the kind used last) and **Rotate** at the upper left (round the middle of the part, or **Rotate around here**); they change the part under the pointer, a polygon with its holes. **Move**, **Rotate** and **Copy** on the sketch bar's Multi part tab change the whole shape. A move or copy holds the shape at a place (the right-clicked one, or the first click) and the next click says where it goes: that place is the sketch's one point, so snapping, guides, the cursor box and typed `L`/`B` work as for a drawn segment. A turn shows its angle (clockwise) in a `MapValueBox`. Old place red, new place green (`ShapeChangeMarks`); one undo step; a polygon is never put on or in another polygon of the shape. The maths is `ShapeTransform` in `Core.Spatial` (plain map coordinates).
- Align neighbours, from the attribute table (`SelectedLayer.AlignNeighboursCommand`, `AlignSession`, `MapViewer.Align.cs`): for one selected polygon of an editable layer, the user clicks the polygons of the same layer that are its neighbours; each gives up what it shares with the selected polygon and takes the space closed in between the two (`PolygonAlign` in Core.Spatial). Polygons that overlap it are picked from the start, a click picks or unpicks, Enter applies, Esc or a right click leaves. The selected polygon is never changed, nothing is found automatically (parcels across an alley stay apart), and the new shapes are ordinary pending edits. An application's map view model can start it itself with `PickNeighboursToAlignAsync(layer, feature)`.
- Geometry details of the current edit (`GeometryDetailsViewModel`, at `MapViewModelBase.CurrentGeometryDetails`): an application can place a `GeometryDetailsPane` where it wants and set `MapViewer.ShowsGeometryDetailsWindow` to false; otherwise the map opens the same pane in a `GeometryDetailsWindow`.
- Map cursors: a cursor set for the map tools (pan and grabbing, zoom, draw point/line/polygon/rectangle/text, measure, add and move vertex) in `Assets/Cursors/MaptorCursorSet`, made by `tools/CursorGenerator`. `MapCursorHelper` picks them; `MapExtraCursor` names the states that are not a `MapAction`.
- Guides: `GuideButton` (a graduation-cap button for a tool's panel) opens a guide page, a compiled `FlowDocument`, in the modeless `GuideWindow`, with a contents list and paging by section (`GuideSections`, heading styles in `Assets/Styles/Guide.xaml`); a culture-specific page (e.g. `Drawing.fa.xaml`) is used when there is one. The library ships the guide to drawing, snapping and editing (`Guides/Drawing.xaml`, English and Persian), opened from the sketch bar.
- Topology tools on top of IRI.Maptor.Core.Topology (`Topology/`, views in `Views/Topology`): `TopologyWorkspace` holds a Topology session (the app's rule set, this session's changes to it, the last check and the one before); `TopologyCheckPanelViewModel`, `TopologyIssuesPanelViewModel` and `TopologyRulesPanelViewModel` drive the Check, Issues and Rules panels; `TopologyOverlay` draws the issues and a fix preview on the map; `TopologyFixSession` evaluates the fixes for an issue and applies one through an `ITopologyFixTarget` (by default `TopologyFixApplier`, which adds the edits as pending changes of the map layers). `MapLayerFeatureSource` exposes one or more map layers as a feature source for the checks.
- Attribute table and unsaved edits: each row is a `FeatureRow` over the data source's own feature, so the data source is the one holder of edits; an "unsaved only" toggle lists just the unsaved changes, and the Layer Settings **Track Changes** tab (`LayerSettings_TrackChangesViewModel`) lists the added, updated and deleted features of a layer, shows one on the map, and undoes or saves them. `FeatureTabStrip` shows the open tables' tabs in a card header.
- Opening files: `DrawingItemFileReader` reads any GeoJSON (not only what Maptor writes) as drawings; the file geodatabase picker (`FileGdbDatasetPickerDialogView`, `FileGdbDatasetPickerItem`) chooses the datasets of a `.gdb` folder to add, and `SrsChoiceView` asks for a coordinate system (WGS84, a UTM zone or Web Mercator) when the data gives none.
- Cartography primitives: `VisualParameters`, symbologies, and rendering helpers.
- Map markers: WPF user controls for location, label, photo, and textbox markers. The textbox marker is the text label of the map's Text tool: a hover formatting bar, Box / Plain text / Halo display modes, width and rotate handles, saving with the drawings as a GeoJSON point with a `TextSymbolizer` SLD, and printing in the PDF export as vector shapes.
- Localization: RTL-aware language switching (`LanguageCombo`, WPF binding extensions) on top of
  the `LocalizationManager` in IRI.Maptor.Presentation.Core.
- WPF assets: resource dictionaries for converters, colors, fonts, and animations, and attached
  helpers for the card styles: `CardHeader.IsCompact`, `CircleButton.IsFlat`, `GridSplitterReset`
  (a double-click on a splitter gives a panel its default size back) and `AccentTint` (accent-tinted
  header brushes). `PictureStyleFactory` turns a layer's simple symbology into the style of an SVG or
  EPS export.
- Office helpers: minimal Excel/Word export utilities built on OpenXML.

## Usage

Place a `MapViewer` in a window and initialize it with a presenter derived from
`MapViewModelBase`:

```xml
<Window xmlns:maptor="clr-namespace:IRI.Maptor.Presentation.Wpf.Controls;assembly=IRI.Maptor.Presentation.Wpf" ...>
    <maptor:MapViewer x:Name="map" />
</Window>
```

```csharp
var presenter = new AppViewModel(); // your class derived from MapViewModelBase

await MapInitializationHelper.InitializeMapAsync(this.map, this, presenter);

this.DataContext = presenter;
```

See the WPF gallery for a window per feature - measurement, drawing, snapping, editing, legends,
markers, identify, localization: https://github.com/hosseinnarimanirad/Maptor/blob/master/samples/IRI.Maptor.Samples.Wpf.Gallery/README.md

### Bring the resources into your app

Merge the built-in resource dictionaries to unlock the package's colors, fonts, converters, and
animations:

```xml
<!-- App.xaml -->
<Application x:Class="YourApp.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Application.Resources>
        <ResourceDictionary>
            <ResourceDictionary.MergedDictionaries>
                <ResourceDictionary Source="pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Converters.xaml"/>
                <ResourceDictionary Source="pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Fonts.xaml"/>
                <ResourceDictionary Source="pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Colors.xaml"/>
            </ResourceDictionary.MergedDictionaries>
        </ResourceDictionary>
    </Application.Resources>
</Application>
```

Converters are then available by key, e.g. `boolToVisibilityConverter` and
`stringToColorConverter`. An `IRI.Maptor.Animations.xaml` dictionary is also available.

## Dependencies

- Windows only: .NET 8.0 (`net8.0-windows`) with WPF and Windows Forms.
- Builds on the Maptor Core packages (Spatial, SpatialReferenceSystem, ShapefileFormat, Ogc, Topology, ...)
  and IRI.Maptor.Presentation.Core (tile providers, localization store).
- Third-party: MahApps.Metro (+ icon packs), WriteableBitmapEx, Microsoft.Xaml.Behaviors.Wpf,
  DocumentFormat.OpenXml, Stateless.

## See also

- [SLD symbology editor](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Presentation/IRI.Maptor.Presentation.Wpf/Views/Symbology/Sld/README.md)

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Presentation.Wpf/) ·
[Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) ·
[Back to IRI.Maptor.Presentation](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Presentation/README.md)
