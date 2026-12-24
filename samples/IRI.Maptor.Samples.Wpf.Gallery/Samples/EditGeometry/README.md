# Edit geometry

Draw and edit lines and polygons with everything that helps: snapping to layers and to other drawings, guide lines,
the cursor box with typed lengths and angles, length labels you can move, the geometry details under the map, and
the measure panel of the sketch bar. The scene is made up in code (two roads at a slant, a block of parcels, open
ground to draw on), so the page needs no base map, no network and no data file.

![Edit geometry](screenshot.png)

## What it shows

- Draw, measure and pan commands: `DrawPolylineCommand`, `DrawPolygonCommand`, `DrawRectangleCommand`,
  `MeasureLengthCommand`, `MeasureAreaCommand`, `PanCommand`.
- `MapLegendView` for the layers that are snapped to, and `MapDrawingLegendView` for the drawings: each drawing's
  menu has **Edit**. **Playground** is there to try it on.
- `GeometryDetailsPane` under the map, bound to `CurrentGeometryDetails`, with `MapViewer.ShowsGeometryDetailsWindow`
  set to false: the details button of the sketch bar opens the coordinates of the edit there instead of in a window.
- `SketchBarView`: finish and cancel, the snapping switch and its layers, guides, the cursor box and the measures.
- In an edit: drag a vertex (it snaps). Point at the line: a diamond handle shows under the pointer (a triangle at
  the middle of an edge when midpoint snapping is on); click to add a vertex there, or press and drag to add it and
  move it at once; a right click beside the line offers **Add point**. The right-click menu of a vertex or an edge
  is a ring of up to five round buttons over it, with the map seen between them; the name of the button under the pointer
  shows under the ring, a button with a chevron disc on its rim holds more than one way (click it or rest on it), **More**
  opens the actions used least as a menu of names, and Esc or a click on the map closes it. Finish and Cancel are on the
  sketch bar. While drawing, a right click opens the same ring with **Cancel**, **Remove last point**, **Finish part**
  and **Finish**. Click a vertex and press Delete to remove it;
  Ctrl+Z and Ctrl+Y undo and redo. Drag a length label where it reads best.
  Edit a line near the parcels or the road: a right click on its first or last vertex offers **Extend to edge**
  when the end, carried straight on, meets an edge in the view; a right click beside a piece that sticks out
  beyond an edge offers **Trim to edge**. The map shows what would change while the option is offered.
  Turn on **Trace** (the button beside the magnet, or T) and draw from a parcel's side: a click on another
  side places the corners between, along the parcel; Tab takes the other way round, Ctrl draws straight and
  Backspace takes the traced stretch back. It works in a cut, a reshape or a hole drawn in an edit too.
  **Add point** opens a small box beside the new point: type its distance in metres or a percentage, along the
  edge or the whole line, from either end, and press Enter. Edit a line from the drawings list: a right click on
  an inner vertex or beside an edge offers **Split here**: a click on it shows **Split into parts** and **Split into features**, and the second
  click cuts; the box has a
  button for each. Into parts, the drawing stays one drawing with one more
  part. Into features, each side gets its own colour and a tag ("kept" or "new"), a click on a "new" tag makes
  that side the one that keeps the name, and on accept each "new" side becomes a drawing of its own. In the
  geometry details, the parts list shows the same, and can make one part a drawing of its own or put it back.
  The **Multi part** tab of the edit bar counts the parts and has **Each part a feature** for a line of several
  parts. Where two parts meet end to end, a right click on that point offers **Join here** under **More**,
  and the tab has **Join touching parts** ("5 parts → 2"). After a split into features, **Merge with…** on a
  line drawing, then a click on each other piece, makes them one drawing again (Esc ends). A new drawing made by a split keeps the colour its side had on the map. The box can be dragged by its background, and the wheel over a field changes its number.
  Edit the playground (a polygon drawing): a right click on an edge or a corner offers **Cut polygon** (into parts or into
  features; click across it and end on the other side, the pieces are tinted while you draw) and **Reshape**
  (click a new way from that edge and end on the outline: green is added, red taken off). A line gets
  **Reshape** too. The **Multi part** tab has **Add hole** and **Add part**; a right click on the edge of a hole
  offers **Delete hole**. Backspace takes the last point back, Esc leaves with no change.
  Right-click an edge and choose **Offset** (a button of the ring, or a line of **More**) for **Offset copy** (a road gets a parallel copy), **Offset copy as a
  feature** and **Offset (move)** (a parcel grows or shrinks): move the pointer for the side and the distance, or
  type a distance in metres, then click or press Enter. **Offset** on the **Multi part** tab starts the same.
  Right-click a vertex or an edge for **Move** (with **Copy as part** and **Copy as feature**) and **Rotate** (also **Rotate around
  here**), buttons of the ring or lines of **More**: a parcel or a road is taken by the
  clicked place and put where the next click says, or turned by the pointer or a typed angle. **Move**, **Rotate**
  and **Copy** on the **Multi part** tab do it to the whole shape.
  Hold Ctrl and click vertices, or Ctrl+drag a box round them (or switch **Select points** on in the bar's Current
  point tab), then press Delete: they go together, and one Ctrl+Z brings them back.
  After a parcel was changed, select it in the attribute table and choose **Align neighbours**: click the parcels
  beside it (those that overlap it are picked already), each loses what it shares with it (red) and takes the
  space closed in between the two (green); Enter applies, Esc leaves. The selected parcel is not changed.
  While a point is placed or dragged, type `L` and a length in metres, `A` and a turn angle, or `B` and a bearing.
- **Long line** adds a drawing of 2,500 vertices, to see how editing behaves on a big geometry. With all of it
  in view no handles are drawn (more than 2,000 vertices in view) and the map asks to zoom in.

## The essential code

```xml
<Grid>
    <maptor:MapViewer x:Name="map" ShowsGeometryDetailsWindow="False" MapAction="{Binding MapAction, Mode=OneWay}" />
    <maptor:SketchBarView DataContext="{Binding}" />
</Grid>

<maptor:GeometryDetailsPane DataContext="{Binding CurrentGeometryDetails}" />

<maptor:MapLegendView LegendViewModel="{Binding LegendViewModel}" />
<maptor:MapDrawingLegendView />
```

```csharp
// layers in memory are snap targets like any other
presenter.AddLayer(new VectorLayer("Parcels", new MemoryDataSource(features), visual,
                                   LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual,
                                   ScaleInterval.All));

// a geometry added as a drawing can be edited from the drawings list
presenter.AddDrawingItem(line, "Long line");
```

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery
```

then pick **Edit geometry** in the list. Source: [`EditGeometrySample.xaml`](EditGeometrySample.xaml),
[`EditGeometrySample.xaml.cs`](EditGeometrySample.xaml.cs), [`EditGeometryScene.cs`](EditGeometryScene.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
