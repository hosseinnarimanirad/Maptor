# Map projections

Map projections convert geodetic coordinates (latitude φ, longitude λ on a reference ellipsoid) into planar x/y coordinates and back. Every projection in this folder derives from [`MapProjectionBase`](MapProjectionBase.cs) (which extends [`SrsBase`](SrsBase.cs)) and shares the same API:

```csharp
TPoint FromGeodetic<TPoint>(TPoint point);   // (lon, lat) -> (x, y)
TPoint ToGeodetic<TPoint>(TPoint point);     // (x, y) -> (lon, lat)
int    Srid          // EPSG identifier
var    Ellipsoid     // the underlying horizontal datum
```

The older projections (Mercator, Web Mercator, the Lambert conics, cylindrical equal-area) are thin, parameterized wrappers around the static [`MapProjects`](../MapProjects.cs) class. Transverse Mercator and UTM use Krüger's series to order n⁶ ([`KrugerSeries`](KrugerSeries.cs), Karney 2011), and the newer projections carry their own maths, built on the latitude functions they share in [`AuxiliaryLatitudes`](AuxiliaryLatitudes.cs) (Snyder's m, q and t and their inverses).

## What is a map projection?

<p align="center">
  <img src="../images/map-projections.png" alt="What is a map projection" width="800">
</p>

A sphere (or ellipsoid) cannot be flattened onto paper without distortion. Every projection therefore makes two choices:

1. **The surface** it projects onto — one that *can* be unrolled flat:
   - **Cylindrical** — a cylinder wrapped around the globe (Mercator, Cylindrical Equal-Area; *transverse* aspect wraps it around a meridian instead: Transverse Mercator, UTM)
   - **Cylindrical, oblique** — a cylinder tilted to follow a region that runs at an angle (Hotine Oblique Mercator)
   - **Conic** — a cone set over the globe (Lambert Conformal Conic, Albers)
   - **Azimuthal / planar** — a plane touching the globe (Lambert Azimuthal Equal-Area, Polar and Oblique Stereographic)

   The surface can touch the globe on one line (**tangent**) or cut through it on two (**secant** — UTM and 2-parallel LCC are secant, which spreads the low-distortion band wider).

2. **The property** it preserves — because it can't preserve everything at once:

   | Class | What survives | What lies | In this library |
   |-------|---------------|-----------|-----------------|
   | **Conformal** | Angles, local shapes | Areas/sizes | `Mercator`, `TransverseMercator`, `UTM`, `WebMercator`, `LambertConformalConic1P/2P`, `PolarStereographic`, `ObliqueStereographic`, `HotineObliqueMercator` |
   | **Equal-area** | Areas | Shapes (they shear) | `CylindricalEqualArea`, `AlbersEqualAreaConic`, `LambertAzimuthalEqualArea` |
   | **Equidistant** | Distances along chosen lines | The rest | — |
   | **Compromise** | Nothing exactly, everything approximately | A little of all | — (e.g. Robinson, Winkel Tripel) |

Pick the property your map needs — that picks your projection: navigation and local surveying want conformal; density and statistics maps want equal-area.

## Implemented projections

| Class | Kind | Notes |
|-------|------|-------|
| [`Mercator`](Mercator.cs) | Conformal, cylindrical | The classic 1569 navigation projection |
| [`TransverseMercator`](TransverseMercator.cs) | Conformal, cylindrical (transverse) | The general form UTM is built on |
| [`UTM`](UTM.cs) | Conformal, cylindrical (transverse, secant) | 60 six-degree zones, k₀ = 0.9996, EPSG 326xx/327xx |
| [`WebMercator`](WebMercator.cs) | Conformal, cylindrical (auxiliary sphere) | The web-tile-map projection, EPSG 3857 |
| [`LambertConformalConic1P`](LambertConformalConic1P.cs) / [`LambertConformalConic2P`](LambertConformalConic2P.cs) | Conformal, conic (1 or 2 standard parallels) | Mid-latitude, east–west regions |
| [`CylindricalEqualArea`](CylindricalEqualArea.cs) | Equal-area, cylindrical | Preserves areas instead of angles |
| [`AlbersEqualAreaConic`](AlbersEqualAreaConic.cs) | Equal-area, conic (1 or 2 standard parallels) | Area statistics of mid-latitude countries; EPSG 5070 (USA), 3577 (Australia) |
| [`LambertAzimuthalEqualArea`](LambertAzimuthalEqualArea.cs) | Equal-area, azimuthal (oblique or polar) | Europe's statistical grid EPSG 3035; North Pole LAEA 3571–3576 |
| [`PolarStereographic`](PolarStereographic.cs) | Conformal, azimuthal (polar), EPSG variants A and B | Sea ice and Antarctica (3413, 3995, 3031); UPS beyond the UTM band (32661, 32761) |
| [`ObliqueStereographic`](ObliqueStereographic.cs) | Conformal, azimuthal ("double" stereographic) | The Netherlands' RD New, EPSG 28992 |
| [`HotineObliqueMercator`](HotineObliqueMercator.cs) | Conformal, cylindrical (oblique), EPSG variants A and B | Switzerland (2056, 21781), Malaysia (3375, 3376), Alaska zone 1 (26931) |
| [`NoProjection`](NoProjection.cs) | — | Identity pass-through for unprojected geodetic data |

MGRS lives in [`Mgrs/`](Mgrs/) and is **not** in that table, because it is not a projection — see
[the section below](#mgrs--military-grid-reference-system).

The EPSG codes in the table are ready-made in [`SrsBases`](SrsBases.cs) and found by number with
`SridHelper.AsSrsBase(srid)`. They are defined on their own ellipsoid: a datum other than WGS 84 (Amersfoort,
CH1903+, NAD83, GDA94, ETRS89, GDM2000) is taken as is, with no datum shift.

### Accuracy

Every projection in the table is checked in both directions against [PROJ](https://proj.org), the library behind
GDAL and QGIS, to better than 1 mm (in practice a few nanometres), for synthetic points that reach well beyond each
projection's own area. The reference values are written by
[`tools/ProjReference`](../../../../tools/ProjReference/README.md) and checked by `ProjCrossCheckTest`.

---

## Mercator

<p align="center">
  <img src="../images/mercator.png" alt="Mercator" width="800">
</p>

The conformal cylindrical projection (Gerardus Mercator, 1569). Meridians stay equally spaced while parallels spread apart as `y = a·ln tan(45° + φ/2)`, exactly matching the E–W stretch — so angles survive everywhere. Its killer feature: a **rhumb line** (a course of constant compass bearing) maps to a straight line, which made it *the* navigation chart for four centuries. The price: scale inflates by 1/cos(φ) and the poles sit at infinity.

```csharp
var mercator = new Mercator(Ellipsoids.WGS84);

var xy  = mercator.FromGeodetic(new Point(2.352, 48.857));
var geo = mercator.ToGeodetic(xy);
```

---

## UTM — Universal Transverse Mercator

<p align="center">
  <img src="../images/utm.png" alt="UTM" width="800">
</p>

UTM slices the world into **60 zones of longitude, six degrees each** (`zone = floor(lon / 6) + 31`). Each zone gets its own Transverse Mercator projection centered on the zone's **central meridian**, scaled by **k₀ = 0.9996** so scale error balances across the zone, with a **false easting of 500 000 m** so every easting stays positive. The result: flat, metric coordinates with tiny distortion anywhere inside the zone.

```csharp
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

// Zone 31 covers 0°E–6°E (e.g. Paris); WGS84 by default
var utm = UTM.CreateForZone(31);

var projected = utm.FromGeodetic(new Point(2.352, 48.857));   // lon, lat -> easting, northing
var geodetic  = utm.ToGeodetic(projected);                     // and back

int srid = UTM.GetSrid(31, isNorthHemisphere: true);           // 32631 (EPSG)
```

Related helpers in `MapProjects`: `FindUtmZone(longitude)`, `CalculateCentralMeridian(zone)`, `GeodeticToUTM(...)` / `UTMToGeodetic(...)`, and `CalculateUTMScaleFactor(...)` for the point scale factor away from the central meridian.

---

## Web Mercator (EPSG:3857)

<p align="center">
  <img src="../images/web-mercator.png" alt="Web Mercator" width="800">
</p>

Web Mercator is the projection behind virtually all web tile maps (Google, OSM, Bing, …). It applies the **spherical** Mercator formulas to WGS84 geodetic coordinates ("auxiliary sphere") and **truncates the map at ±85.0511°** — precisely the latitude where the Mercator y equals π·a — so the whole world becomes a **square**.

That square is the point: at zoom 0 the world is **one 256 × 256 px tile**; every zoom level splits each tile into four, giving **4ᶻ tiles at zoom z** (1 → 4 → 16 → …, about 69 billion at z18) addressed by `(x, y, z)`. Resolution doubles per level while each tile stays 256 px — the pyramid every slippy map serves.

It is conformal but **not equal-area**: scale still grows by 1/cos(latitude), so never measure areas or distances directly in Web Mercator coordinates.

```csharp
var webMercator = new WebMercator();

var xy  = webMercator.FromGeodetic(new Point(2.352, 48.857)); // lon, lat -> meters (EPSG:3857)
var geo = webMercator.ToGeodetic(xy);

// or call the math directly:
var xy2 = MapProjects.GeodeticWgs84ToWebMercator(new Point(2.352, 48.857));
```

---

## Lambert Conformal Conic

<p align="center">
  <img src="../images/lambert-conformal-conic.png" alt="Lambert Conformal Conic" width="800">
</p>

Project onto a **cone** that cuts the globe at one or two **standard parallels**, then slit the cone and unroll it: parallels become concentric arcs, meridians straight lines converging on the apex. Scale is true (k = 1) on the standard parallels and grows away from them, so choosing φ₁ and φ₂ to bracket your region keeps distortion small — the classic conformal choice for **mid-latitude, east–west extents** (US state plane zones, and Iran's NIOC grid on the Clarke 1880 RGS datum).

```csharp
// two standard parallels bracketing the region of interest
var lcc = new LambertConformalConic2P(
    Ellipsoids.WGS84,
    standardParallel1: 44,
    standardParallel2: 49,
    centralMeridian: 3,
    latitudeOfOrigin: 46.5);

var xy  = lcc.FromGeodetic(new Point(2.352, 48.857));
var geo = lcc.ToGeodetic(xy);
```

`LambertConformalConic1P` is the single-parallel variant: the cone is tangent at `latitudeOfOrigin` (its cone constant is `n = sin(latitudeOfOrigin)`).

---

## Cylindrical Equal-Area

<p align="center">
  <img src="../images/cylindrical-equal-area.png" alt="Cylindrical Equal-Area" width="800">
</p>

Project each point **horizontally** out to the wrapping cylinder: `y = a·sin φ`. By Archimedes' hat-box theorem a sphere and its wrapping cylinder have equal area, so this preserves **areas exactly** — the anti-Mercator. Parallels compress toward the poles instead of spreading; shapes pay the price, stretching E–W and squashing N–S at high latitudes (a Tissot circle at 60° becomes twice as wide and half as tall — same area). Use it when areas must be honest: density, land-cover, and statistical maps.

```csharp
var cea = new CylindricalEqualArea();               // WGS84 by default

var xy  = cea.FromGeodetic(new Point(2.352, 48.857));
var geo = cea.ToGeodetic(xy);
```

---

## Equal-area projections: Albers and Lambert azimuthal

Use these when areas must be honest over a whole country or continent — land cover, population density, any
statistic per square kilometre. **Albers** is a cone cut at two standard parallels (one is allowed too); it suits
mid-latitude regions that run east–west. **Lambert azimuthal equal-area** is a plane touching the globe at a centre
point; it suits regions that are roughly round, and the poles.

```csharp
// NAD83 / Conus Albers (EPSG 5070), or build one: parallels 29.5° and 45.5°, origin 23°N 96°W
var albers = SrsBases.AlbersConusNad83;
var mine   = new AlbersEqualAreaConic(Ellipsoids.GRS80, 29.5, 45.5, centralMeridian: -96, latitudeOfOrigin: 23);

// ETRS89 / LAEA Europe (EPSG 3035): centre 52°N 10°E, false origin 4 321 000 / 3 210 000
var laea = SridHelper.AsSrsBase(3035);
var xy   = laea.FromGeodetic(new Point(2.352, 48.857));
```

---

## Stereographic projections: polar and oblique

The stereographic projects from the point opposite the centre onto a plane through it. It is **conformal**, and every
circle on the globe stays a circle.

- **Polar stereographic** is centred on a pole. EPSG has two variants of it. **Variant A** gives the scale at the
  pole: UPS, which takes over from UTM beyond 84°N and 80°S, uses k₀ = 0.994. **Variant B** gives the parallel where
  scale is true instead: the NSIDC sea-ice grid (EPSG 3413) has it at 70°N.
- **Oblique stereographic** (EPSG 9809, ESRI `Double_Stereographic`) is centred anywhere. It first maps the ellipsoid
  conformally onto a sphere (Gauss), then projects that sphere.

```csharp
var ups     = SrsBases.UpsNorth;                                                        // EPSG 32661
var seaIce  = PolarStereographic.VariantB(Ellipsoids.WGS84, standardParallel: 70, centralMeridian: -45);
var rdNew   = SrsBases.RdNew;                                                           // EPSG 28992
```

---

## Hotine Oblique Mercator

A Mercator projection on a cylinder tilted to follow a line at a chosen **azimuth** through a **projection centre**,
for regions that run obliquely: the Malay Peninsula, the Alaska panhandle, Switzerland. A **rectified grid angle**
turns the result back so grid north is close to true north. EPSG's **variant A** counts the false easting and
northing from the natural origin, where the central line crosses the equator of the aposphere. **Variant B** counts
them from the projection centre.

```csharp
var lv95 = SrsBases.SwissLv95;                                                          // EPSG 2056, variant B

var rso = new HotineObliqueMercator(Ellipsoids.GRS80, HotineObliqueMercatorVariant.A,
    latitudeOfCentre: 4, longitudeOfCentre: 102.25, azimuth: 323.0257964666666,
    rectifiedGridAngle: 323.1301023611111, scaleFactor: 0.99984, falseEasting: 804671); // EPSG 3375
```

`.prj` files under any of ESRI's four names are read (`Hotine_Oblique_Mercator_Azimuth_Natural_Origin` / `_Center`,
`Rectified_Skew_Orthomorphic_Natural_Origin` / `_Center`); the writer picks the name that fits.

---

## MGRS — Military Grid Reference System

MGRS is the odd one out in this folder: it is **not a projection**, it is a *text encoding of UTM
coordinates*. There is no continuous x/y plane to project onto — only a square on the ground named
by letters and digits — so [`MgrsConverter`](Mgrs/MgrsConverter.cs) is a static encoder/decoder
rather than a [`MapProjectionBase`](MapProjectionBase.cs) subclass, and it has no SRID of its own.

```
31U DQ 52468 11761
│  │  │     └───── northing digits inside the 100 km square
│  │  └─────────── easting digits (0–5 per axis; both axes always the same count)
│  └────────────── 100 km square identifier — column letter, row letter
└───────────────── grid zone designator — UTM zone number + latitude band letter
```

A reference names a **square, not a point**, and the square gets smaller as digits are added: no
digits is the 100 km square, five digits per axis is a 1 m square. `ToGeodetic` therefore returns
the square's south-west corner, or its centre when asked.

```csharp
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections.Mgrs;

// (longitude, latitude) -> reference
var reference = MgrsConverter.FromGeodetic(2.2945, 48.8584);            // "31U DQ 48252 11954"
var coarse    = MgrsConverter.FromGeodetic(2.2945, 48.8584, MgrsPrecision.Km1);    // "31U DQ 48 11"

// reference -> position (south-west corner of the named square)
var corner = MgrsConverter.ToGeodetic("31U DQ 48252 11954");
var centre = MgrsConverter.ToGeodetic("31U DQ", useSquareCentre: true);

// straight to and from UTM, with no projection in between
var (zone, isNorth, easting, northing) = MgrsConverter.ToUtm("18S UJ 23383 06479");
var again = MgrsConverter.FromUtm(zone, isNorth, easting, northing);

// tolerant parsing: spacing and case are presentation only
MgrsConverter.TryParse("31udq4825111932", out var parsed);
```

### How the letters are chosen

| Part | Rule |
|---|---|
| **Latitude band** | `C`–`X` skipping `I` and `O`, 8° each from 80°S — except `X`, which is 12° (72°–84°N) |
| **Column letter** | one of three 8-letter sets by `(zone - 1) mod 3`: `A`–`H`, `J`–`R`, `S`–`Z`; index is `floor(easting / 100000) - 1` |
| **Row letter** | the 20-letter alphabet `A`–`V` skipping `I` and `O`; index is `(floor(northing / 100000) + (zone even ? 5 : 0)) mod 20` |

`I` and `O` are omitted everywhere so they cannot be misread as 1 and 0. The five-letter row offset
on even zones is why the full column+row pattern repeats every **six** zones rather than three. And
because `10 000 000 / 100 000 = 100` is a whole number of 20-letter cycles, the southern
hemisphere's false northing does not disturb the sequence — the row lettering runs continuously
across the equator.

Decoding the northing is the only non-obvious direction: a row letter fixes it only modulo
2 000 km, so the latitude band supplies a minimum northing and the candidate is raised by 2 000 km
until it clears it.

### Two places the grid is not regular

`MgrsConverter` handles both, which is why it picks the zone itself rather than taking one:

- **Norway** — over band V (56°–64°N) zone 32 is widened west to 3°E, so Bergen is not split.
- **Svalbard** — over band X (72°–84°N) zones 31, 33, 35 and 37 are widened and 32, 34, 36 do
  not exist.

### Coverage

80°S to 84°N — the UTM band. Positions outside that range are rejected: the `Try*` methods return
`false`, the others throw. The polar caps (bands `A`/`B`/`Y`/`Z`) would be lettered on the UPS grid,
which the library has (`SrsBases.UpsNorth`/`UpsSouth`), but their MGRS lettering is not written yet.

---

[Back to IRI.Maptor.Core.SpatialReferenceSystem](../README.md) · datums and ellipsoids are documented in [Models](../Models/README.md).
