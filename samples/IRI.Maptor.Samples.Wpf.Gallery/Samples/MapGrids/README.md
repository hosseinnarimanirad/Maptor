# Map grids

Grids for reading positions off the map: **lat/long** (meridians and parallels), **UTM** (metres, zone by zone),
**MGRS** (grid zones and lettered squares) and **Web Mercator** (the map's own metres). The page opens over the Alps,
where UTM zones 32 and 33 meet at 12° east, with lat/long and UTM switched on.

![Map grids](screenshot.png)

## What it shows

- **Grids** switches each grid on and off. The spacing follows the scale: zoom in and the lines get closer, with
  finer lines between the main ones.
- Every grid writes its values along the **edges** of the map. Two or more grids share the edges instead of
  writing over each other: the first switched on keeps its place, the next takes what is left.
- **UTM** draws every zone in view and marks the line where two zones meet with a dashed line and the two zone
  numbers.
- **MGRS** shows the grid zones (32T, 33U, …) and their 100 km squares at the region's scale, and finer squares
  (10 km, 1 km, …) as you zoom in.
- **Values** changes how the values are written: on the lines inside the map too (**Inside**), on the finer lines
  (**Finer**), ticks along the edges for lat/long (**Ticks**), and the left and right values turned along the edge
  (**Turn sides**).
- **Seam** goes back to the whole region; **Close up** goes to a few kilometres across the seam, where kilometre
  squares and both zones' grids show side by side.

The grids are the map's own: the same ones an application offers in its menu. The page switches them on and off
through `MapViewModelBase.MapGrids`, as such a menu does.

## The essential code

Switching a grid on and off:

```csharp
var grids = presenter.MapGrids;

grids.Items.First(g => g.Key == "geodetic").IsChecked = true;   // lat/long
grids.Items.First(g => g.Key == "utm").IsChecked = true;
grids.MgrsItem.IsChecked = true;                                 // MGRS has a toggle of its own
```

`IsChecked` reads whether the grid's layer is on the map, so it stays right when the layer is removed another way
(for example from the legend). The page binds each button's tint to it.

How values are written comes from the map settings, and the grids on the map are drawn again with them:

```csharp
settings.Grid_ShowInnerValues = false;
presenter.MapGrids.ApplySettings(settings);
```

## Notes

- The base map needs the internet. The grids do not: they are computed on the spot for the extent in view.
- Opening the page: `--sample MapGrids` on the gallery's command line.
