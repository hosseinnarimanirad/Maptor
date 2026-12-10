# Projections

What a projection does to sizes and shapes, shown on the normal map. Circles 240 km across on the ground stand on a
lattice over Europe. Each is drawn twice: its **outline** is the circle as this map (Web Mercator) draws it, and the
**filled shape** is the same circle as the chosen projection draws it, at the map's scale at that place. Where the two
agree, the projection keeps the true size and shape there.

![Projections](screenshot.png)

## What it shows

- **Projection** chooses one of Maptor's projections:

  | Button | Projection | What it keeps |
  |---|---|---|
  | Web Mercator | EPSG:3857, the map's own | Shapes (conformal); sizes grow towards the poles, twice as large at 60° N |
  | UTM | Transverse Mercator, each place in its own 6° zone | Shapes; within 0.1% of true scale inside a zone |
  | LAEA Europe | Lambert azimuthal equal-area, EPSG:3035 | Areas; shapes squeezed away from 52° N 10° E |
  | Polar stereographic | EPSG:3413 | Shapes; true scale at 70° N |
  | RD New | Oblique stereographic of the Netherlands, EPSG:28992 | Shapes; near true scale around Amersfoort |
  | Swiss LV95 | Oblique Mercator of Switzerland, EPSG:2056 | Shapes; true scale along a line through Bern |

- **Click** the map to measure the chosen projection there: its x and y, its scale north–south and east–west, how much
  it enlarges areas, and whether meridians still cross parallels at right angles. An equal-area projection reads
  `Area 1.0000`; a conformal one reads the same scale both ways and square angles.

The measures are taken from the projections themselves, by a small step north and a small step east, each compared
with its length on the WGS 84 ellipsoid. Nothing on the page is a formula of a particular projection, so it works the
same for any `SrsBase`.

## The essential code

A projection turns longitude and latitude (WGS 84) into its own x and y:

```csharp
SrsBase laea = SrsBases.LaeaEuropeEtrs89;

Point xy = laea.FromWgs84Geodetic(new Point(10.0, 52.0));    // X = longitude, Y = latitude
Point back = laea.ToWgs84Geodetic(xy);
```

`SrsBases` holds the named projections (`WebMercator`, `LaeaEuropeEtrs89`, `PolarStereographicNsidcNorth`, `RdNew`,
`SwissLv95`, …); `UTM.CreateForZone(zone)` makes a UTM zone, and `SridHelper` finds a projection by its EPSG code.

## Notes

- The base map needs the internet; the circles and the measures do not.
- RD New and Swiss LV95 are meant for their own countries. Far from them the numbers are still right, and show how
  quickly such a projection stops being true.
- Opening the page: `--sample Projections` on the gallery's command line.
