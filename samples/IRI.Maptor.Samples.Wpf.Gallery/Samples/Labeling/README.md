# Labeling

Labels of points, lines and polygons, placed by Maptor's labelling engine, over satellite imagery (it has no labels
of its own to compete with). Three layers are labelled from their `Name` attribute: European **cities** (points),
five made-up **rail routes** between them (lines), and a made-up grid of **survey sectors** (polygons).

![Labeling](screenshot.png)

## What it shows

- **Points** are labelled beside the point, on whichever side is free. **Lines** are labelled along the middle of
  their visible part, turned to follow the line. **Polygons** are labelled inside their visible part, as far from
  the edge as the label gets.
- Labels never overlap: one that has no free place is left out, and comes back when you zoom in. Layers share the
  space, so a city name and a sector name do not write over each other either.
- The buttons switch the choices off one at a time:
  - **Avoid overlaps**: off, every label is drawn, whatever is under it.
  - **Best position**: off, a city's label is always on the right of its point, and is left out when that place is taken.
  - **Big cities first**: on, the city with more people wins a contested place (`PriorityAttribute`); off, larger
    features go first.
  - **Along lines**: off, a route's name is level, centred on the middle of the line.
  - **Halo**: the dark outline around the letters that keeps them readable over the imagery.

## The essential code

A layer's labels are a `LabelSymbolizer` beside its geometry symbolizer: which attribute to write, the font, and the
placement.

```csharp
var label = VisualParameters.CreateLabel(ScaleInterval.All, 13, Brushes.White, new FontFamily("Segoe UI"),
    g => g.GetCentroidPlusPoint(), isRtl: false);

label.HaloRadius = 2;
label.LabelPlacement = new LabelPlacementOptions { PriorityAttribute = "Population" };

var layer = new VectorLayer("Cities", new MemoryDataSource(features),
    new List<ISymbolizer> { new SimpleSymbolizer(style), new LabelSymbolizer(label, "Name") },
    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);
```

`LabelPlacementOptions` (Core.Spatial) holds the placement: `AutoPosition`, the anchor and displacement of a fixed
position, `TryOtherPositions`, `AllowOverlap`, `Margin`, `FollowLine`, `PriorityAttribute`, `LineRepeatDistance` and
`WrapWidth`. The same options are read from and written to SLD, so a style made in the SLD editor places its labels
the same way. When the options change, the page draws its layers again (`ClearLayer(layer, remove: false)`, then
`AddLayer(layer)`).

## Notes

- The imagery needs the internet; the layers are made in code.
- The routes and the sectors are made up; the cities' populations are rounded.
- Opening the page: `--sample Labeling` on the gallery's command line.
