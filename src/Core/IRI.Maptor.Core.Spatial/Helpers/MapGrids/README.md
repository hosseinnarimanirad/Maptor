# Map grids

Builds a cartographic grid over a map view: the lines, and the values written against the edges.
Four kinds — a geographic graticule, a UTM grid, an MGRS grid, and a grid of any projection — each
of which picks how fine to draw itself from how much ground is on screen.

Every grid line is a **polyline**. `MgrsGridHelper` still builds MGRS squares as polygons, for a
caller that needs to ask which square a position is in; a grid drawn on a map is lines.

## Features

- **Geodetic** — meridians and parallels, labelled in degrees/minutes/seconds
- **UTM** — constant easting and northing, walked per zone strip and hemisphere, cut at the zone
  boundary, with the seam meridian drawn where the grid restarts
- **MGRS** — the grid zone cells, their 100 km squares and the 10 km to 10 m lines inside them, cut
  at the grid zone cells (the widened ones off Norway and Svalbard included), with every square in
  view named
- **Projected** — constant x and y in any `SrsBase`: Web Mercator, Mercator, transverse Mercator,
  Lambert conformal conic, cylindrical equal-area
- Weights: principal lines at the chosen interval, round subdivisions between them, the edges of
  named blocks (MGRS 100 km squares), and the seams where a grid restarts
- For a grid drawn on a screen: values laid out in strips of fixed pixel size along the edges,
  written on the map itself or, as an option, in a drawn band with a tick where each numbered
  line meets it
- Metric values in two sizes: the zeros a value ends in at the grid's interval are marked as its
  small part (`MapGridLabel.PrincipalLength`)
- Values written against all four edges: metric grids write the whole number of metres on every
  line, a graticule spells out the first value on each edge and abbreviates the rest
- Intervals chosen from a ladder so they are always round numbers, and never coarsen as the view
  narrows

## Usage

```csharp
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;   // SrsBases

// A view over the Alps, from Lyon to Bern, in Web Mercator.
var extent = new BoundingBox(4.0, 44.0, 8.0, 48.0)
    .Transform(MapProjects.GeodeticWgs84ToWebMercator);

var grid = MapGridHelper.Create(extent, MapGridDefinition.Geodetic());

// grid.MajorInterval  -> 1        (degrees, chosen from the ladder)
// grid.MinorInterval  -> 0.25     (15 minutes)
// grid.Lines          -> polylines in Web Mercator, each Major or Minor
// grid.Labels         -> "5°E" on the first meridian met along an edge, then "30′" …
//                        (a UTM or projected grid instead writes "534,000" on every line)
```

A UTM grid over the same view splits at every zone boundary:

```csharp
var utm = MapGridHelper.Create(extent, MapGridDefinition.Utm());

// utm.Lines carry a Zone, and no vertex of a zone-31 line crosses longitude 6.
// utm.ZoneSeams holds the meridians where the grid restarts.
```

Any projection can carry a grid:

```csharp
var lambert = MapGridDefinition.Projected(SrsBases.LccNiocWithClarke1880Rgs, "lccNioc");

var grid = MapGridHelper.Create(extent, lambert);
```

An MGRS grid names its squares and numbers its lines with the digits of a reference:

```csharp
var mgrs = MapGridHelper.Create(extent, MapGridDefinition.Mgrs());

// mgrs.Captions -> "32T LR", "32T MR", … one per 100 km square in view, in the middle of its visible part
// Zoomed in to 1 km squares, mgrs.Labels -> "32T MT 59" on the first line of an edge, then "60", "61", …
```

Pin the interval, or choose which edges carry values:

```csharp
var definition = MapGridDefinition.Utm();

definition.MajorInterval = 10_000;                                  // metres; null follows the zoom
definition.LabelSides = MapGridSide.Bottom | MapGridSide.Left;      // default is all four
```

Several grids over one view are built together, so that they write in the same place without
printing on each other:

```csharp
var grids = MapGridHelper.CreateTogether(
    extent,
    new[] { MapGridDefinition.Geodetic(), MapGridDefinition.Utm(), MapGridDefinition.Mgrs() },
    null,
    pixelSize);

// A value is left out where another grid's is already written; every line is still drawn.
// Along the bottom and the left grids[0] keeps all its values, along the top and the right
// grids[2] does. grids[0] carries the collar.
```

A map that draws each grid as its own layer asks through one `MapGridComposer`, which builds the
grids of a view together once and hands each layer its part:

```csharp
var composer = new MapGridComposer();

composer.SetGrids(new[] { geodetic, utm });                         // in order of precedence

var grid = composer.Create(extent, utm, pixelSize);
```

For a screen, say how large a pixel is and the values are laid out in pixels, in strips along the
edges. Ask for a band and the strips are drawn as a collar:

```csharp
var pixelSize = extent.Width / 1200;     // Web Mercator units per pixel, for a view 1200 px wide

var plain = MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), null, pixelSize);

// plain.Lines run to the edge of the view; plain.Labels sit 10 px in from every edge;
// plain.Collar is null. A label whose Side is Left or Right is meant to be written turned.

var framed = MapGridHelper.Create(extent, MapGridDefinition.Geodetic(), new MapGridOptions { ShowBand = true }, pixelSize);

// framed.Collar.Bands -> four boxes, the band along each edge
// framed.Collar.Inner -> the inside edge of the band; no grid line runs past it
// framed.Lines        -> also the Tick of every numbered line, inside the band
```

## How it works

**Intervals** come from a ladder — degrees run `30° 20° 10° 5° 2° 1° 30′ 20′ 15′ … 1″`, metres run
1-2-5 through every decade from 1 000 km to 10 m. `MapGridLadders.ChooseMajor` takes the coarsest
step that still puts at least three lines across the view, stepping back one when that overshoots
six. `MinorOf` subdivides it into the finest ladder step that divides it evenly into no more than
five parts: 1 km → 200 m, 2 km → 500 m, 1° → 15′, 10′ → 2′.

**Labels** are placed where a line crosses an anchor just inside the edge of the view, interpolated
along the line so they stay in a straight row even where the lines themselves bow.

**The strips along the edges.** Without a pixel size the anchor is a fraction of the view in from
each edge and the lines run to the edge. With one, the values are laid out in strips of fixed size
on the screen, 20 px deep (`MapGridOptions.BandDepth`). Each value is centred in its strip, on its
own line. Up the sides the values are meant to be written turned, reading upwards along the edge as
the northings of a printed sheet do (`TurnSideValues`, the default): the strip is as narrow there as
along the top, and a value takes its length of the edge, not its height. The engine only lays them
out for it; the renderer turns every label whose `Side` is `Left` or `Right`. With `TurnSideValues`
off they stay level, in a strip 74 px wide (`SideBandWidth`).
Nothing is written in the corners, which belong to two edges. A view too small for the strips falls
back to the layout without them.

By default nothing else is drawn there: the lines run to the edge of the view and the values are
written on the map, which a renderer keeps readable with a halo. With `MapGridOptions.ShowBand` the
strips are a drawn collar instead (`MapGrid.Collar`): the lines stop at the inside of it and a short
tick carries each numbered line into it. The band covers the map under it, which is why it is not
the default.

**The graticule's subdivisions are ticks.** On a screen (with a pixel size) the graticule draws no
finer lines. Each of its lines carries a tick where a subdivision meets it, as an aeronautical chart
does: 9 px at the subdivisions, 5 px at the next finer step of the ladder where those are at least
5 px apart (`LongTickLength`, `ShortTickLength`, `MinTickSpacing`). They are lines of kind `Tick`
whose `Axis` and `Value` are the subdivision's. `GraticuleTicks = false`, or no pixel size, gives
minor lines instead. Metric grids keep their minor lines.

**Which values are spelled out is settled last.** Every value is placed in its short form. Once all
are placed, along each edge the first and the last are spelled out, and any whose high part differs
from the one before. A spelled-out end takes the room of the same grid's short values beside it; one
too near a corner, or hemmed in by another grid's value, passes the turn to the next value in.

**Subdivisions are numbered too** (`LabelMinorLines`, the default): a UTM grid's minor lines, and
the graticule's subdivisions even where they are only ticks. The values are then written to the
subdivision's interval. **The graticule also writes its values inside the map** on a screen
(`ShowInnerValues`, the default): each meridian's beside the parallel nearest the middle of the
view, each parallel's beside the meridian nearest the middle, as labels whose `Side` is `None`.

**Metric values are written as a chart's border writes them.** The pair of digits that tells one
line from the next is full size, the digits before it small, and the first and last value on each
edge are spelled out with their zeros and `m` small and the axis letter `E` or `N` full size again
(`TrailingPrincipalLength`; `IsSmallAt(index)` answers for any character): northing 4 150 000 on a 10 km grid is small
`4`, large `15`, and on the first line small `0000mN` after it. The last large digit is the one the
interval steps in, so the same value on a 1 km grid is small `41`, large `50`: the convention of a
fixed-scale chart follows any scale. A label says which part is large with `PrincipalStart` and
`PrincipalLength` (`MapGridLabelFormatter.FormatMetricReference`). No thousands separator: the two
sizes do the grouping. The letter names the axis, in either hemisphere.

**Several grids share the same strips.** They are the same size however many grids there are. What
keeps their values apart is the room they share (`MapGridLabelRoom`): grids built together are
placed one after the other, and a value is left out where another grid's already is. Who gives way
depends on the edge: along the bottom and up the left the grids take their room in the order given,
along the top and up the right in the opposite order. Of any two grids, then, each has two edges on
which it never gives way to the other. Grids whose lines fall on each other, as a UTM grid and an
MGRS grid at the same interval do, split the edges that way: UTM along the bottom and the left,
MGRS along the top and the right. With one order for all four edges the later grid wrote nothing.
Before any value is placed, every grid writes the captions of its zone seams (`32 | 33`): a value
can be read off its neighbours, that caption cannot, so no grid's value takes its place.
Only the first grid carries the collar, so a caller that draws each grid separately draws the band
once.

The two families read differently, deliberately. A **metric** value is the whole number of metres,
written out on every line and grouped in thousands — `534,000` — with no unit, because position already says which axis it
belongs to: eastings along the bottom and top, northings up the sides. A **geodetic** value follows
the convention a printed sheet uses: `51°10′E` on the first line met along each edge and again when
the degree rolls over, then `20′ 30′ 40′`. That works only because the short form keeps its own unit
mark. The degree a short value is read against is the *printed* one: west of Greenwich and south of
the equator the printed degrees grow as the signed value falls, so `105°W` is followed by a
spelled-out `104°40′W`, not by a bare `40′`. The metric grid was built the same way first — `⁵34⁰⁰⁰ mE` then `35 36 37`, with the digits a
sheet prints small as Unicode superscripts — and it was rejected on sight: two bare digits with no
unit and no anchor is a puzzle, not an abbreviation.

**Lines are sampled and re-projected.** A line of constant easting is straight in its own plane and
a curve on the map, so each is generated at 32 samples and every vertex converted. Meridians and
parallels are straight in Web Mercator and use two.

**UTM is the projected walk run per zone.** Each strip in view is walked in its own plane and its
lines are *cut* at the boundary — not clamped, which would draw a spurious segment along the
meridian. North and south of the equator are walked apart, being different origins. The nominal 6°
strips are used, not the widened Norway and Svalbard cells: those change which zone a position is
reported in, which is an MGRS concern. A view holding more than three zones
(`MapGridOptions.MaxUtmZonesWithLines`) gets the seams and their captions only: a metric grid over a
continent is noise, and the line budget would be spent on the western zones first.

**MGRS is the same walk, cut at the grid zone cells.** Each cell in view (a UTM zone by a latitude
band, with the widened cells where they apply) is walked in its own UTM plane at the square size the
view calls for. Lines on a multiple of 100 km are the edges of the named squares and are marked
`Block`; the cell edges are `ZoneSeam`. A line is known by its digits inside the 100 km square
(`59`, `60`, …), spelled out with the square's name on the first line met in each square
(`32T MT 59`). Every 100 km square in view is named in the middle of the part of it that can be
seen (`MapGrid.Captions`); from far out only the grid zone cells are drawn and named, and past
`MgrsMaxLabelPixelSize` nothing is written at all.

**Accuracy.** A sampled vertex sits on its line to within a few micrometres — double-precision noise.
Only a cut point carries error, because the crossing is interpolated along a sampled chord: at worst
about 2 m on a 4° view, which is a twentieth of a pixel at that zoom, and it falls away
quadratically as the samples shorten.

**Crowded margins thin out.** A value that would print on one already written is dropped — the cases
that forces are a UTM zone seam and the corners, both accidents of where the view sits rather than of
the interval. In a collar the test is in pixels, on the width the text will take; without a pixel
size it is a share of the view. Only numbers are dropped; every line is
still drawn. Two orderings matter: the collision test runs before the spelled-out/abbreviated state
is updated, so whichever value survives first on an edge carries the full reference; and zone seams
are placed before grid lines, so a crowded margin gives up a grid value rather than the caption
naming the two zones.

## Limits

- Labels are produced for principal lines only; `MapGridOptions.LabelMinorLines` turns the rest on.
- Views are clipped to ±180° and ±85.05°, beyond which Web Mercator is undefined. An MGRS grid is
  clipped to 80°S and 84°N; the polar caps need UPS.
- A definition built with `MapGridDefinition.Projected` rejects a geographic system — its
  coordinates are degrees, and every label would call them metres. Use `Geodetic()`.
- An unusable extent yields an empty grid rather than an exception: a grid layer is asked for one on
  every pan.

## See also

- [MGRS](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.SpatialReferenceSystem/MapProjections/README.md) — the military grid reference system and its converter
- [Spatial reference systems](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.SpatialReferenceSystem/README.md)

---
[Back to IRI.Maptor.Core.Spatial](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/README.md)
