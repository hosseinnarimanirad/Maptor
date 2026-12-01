# Spatial formats in Maptor — fact sheet

Working source for the format-comparison images: one table per group, plus a summary that compares
the groups. Each table has two parts: **what the format allows** (the specification) and **what
Maptor does with it** (checked against the code on 2026-11-29, and against sample files
from other software on 2026-11-30: see the [I/O check](io-check-2026-11-30.md), whose problem numbers
A1–A14 and B1–B11 are used below). GML, Esri JSON, GeoJSON, DXF, KML and KMZ, GeoParquet and
Cesium terrain were fixed the same day; the open issues of shapefile and GeoTIFF, and what is left in the
others, are described in
[`../future-improvements/format-io-open-issues.md`](../future-improvements/format-io-open-issues.md). Images:
[`images/formats-summary.png`](images/formats-summary.png),
[`images/formats-vector.png`](images/formats-vector.png).

Legend: ✓ yes · ✗ no · ◐ partly · — does not apply

## Summary: the groups compared

| | Vector files | Containers | Tiles | Raster / grid | Encodings |
|---|---|---|---|---|---|
| Members | Shapefile, GeoJSON, TopoJSON, KML/KMZ, GPX, GML, DXF, ESRI JSON, GeoParquet, CSV, SVG, EPS | GeoPackage, File Geodatabase, Personal Geodatabase | MBTiles, PMTiles, Mapbox Vector Tiles, Cesium terrain | GeoTIFF, GRD, World file, PRJ | WKT, WKB/EWKB, SQL Server binary |
| Holds | features of one layer (a few: several) | many layers, tables, rules | pre-cut map images or vector tiles | a grid of cells | one geometry, no attributes |
| Layers per file | usually 1 | many | 1 tile set | 1 grid (bands) | — |
| Can be updated in place | rewrite the file | ✓ (database) | MBTiles ✓, PMTiles ✗ | rewrite | — |
| Served over the web | download whole | ✗ (desktop) | ✓ built for it | GeoTIFF as COG | inside other formats |
| Typical use | exchange, small data sets | a whole project or data model | basemaps | elevation, imagery | databases, APIs |

## 1. Vector files

### What the format allows

| | Shapefile | GeoJSON | TopoJSON | KML / KMZ | GPX | GML | DXF | Esri JSON | GeoParquet | CSV | SVG | EPS |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Encoding | binary (+ dBASE) | text JSON | text JSON | text XML / ZIP | text XML | text XML | text or binary | text JSON | columnar binary (Parquet) | text | text XML | text PostScript |
| Owner | Esri (open spec) | IETF RFC 7946 | community | OGC | Topografix | OGC / ISO 19136 | Autodesk | Esri | OGC | RFC 4180 | W3C | Adobe |
| Files | 3+ (`.shp .shx .dbf .prj …`) | 1 | 1 | 1 | 1 | 1 (+ XSD) | 1 | 1 | 1 | 1 | 1 | 1 |
| Geometry types in one layer | one | mixed | mixed | mixed | points + lines | mixed | mixed (CAD entities) | one | mixed | points (x, y columns) | shapes | shapes |
| Multi-geometries | ✓ (parts) | ✓ | ✓ | ✓ MultiGeometry | ✗ | ✓ | ◐ (blocks) | ✓ (parts) | ✓ | ✗ | — | — |
| Geometry collection | ✗ | ✓ | ✓ | ✓ | ✗ | ✓ | — | ✗ | ✓ | ✗ | — | — |
| Z | ✓ | ✓ | ◐ allowed (extra position elements), rarely used | ✓ altitude | ✓ `ele` | ✓ | ✓ | ✓ | ✓ (" Z" types) | ◐ a column | ✗ | ✗ |
| M | ✓ | ✗ | ✗ | ✗ | time per point | ✗ | ✗ | ✓ | ✗ (not in 1.x) | ✗ | ✗ | ✗ |
| True curves | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ | ✓ arcs, splines | ✓ (newer) | ✗ | ✗ | ✓ Bézier, arcs | ✓ Bézier |
| Outer ring order | clockwise | counter-clockwise | clockwise recommended | not specified | — | any | — | clockwise | any (`orientation` may declare counter-clockwise) | — | — | — |
| Attributes | typed (dBASE), 10-char names, no null | JSON values | JSON values | strings (typed via Schema) | fixed set + extensions | typed (XSD) | layer, colour, XDATA | typed fields | typed columns | untyped text | ✗ | ✗ |
| SRS | any (`.prj`) | WGS 84 only | any (unstated) | WGS 84 only | WGS 84 only | any (`srsName`) | none | any (wkid / WKT) | any (PROJJSON) | none | none | none |
| Several layers | ✗ | ✗ | ✓ named objects | ✓ folders | ◐ waypoints, routes, tracks | ✓ | ✓ CAD layers | ✗ | ✗ | ✗ | ◐ groups | ✗ |
| Styling | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ (SLD apart) | ✓ | ◐ renderer in service JSON | ✗ | ✗ | ✓ | ✓ |
| Size limit | 2 GB per `.shp` / `.dbf` | none | none | none | none | none | none | none | none | none | none | none |

MVT (tiles section): outer rings are clockwise with the y axis pointing down (specification 2.1, 4.3.4.4).

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| Shapefile | ✓ | ✓ | PointZ records without M are not read (A6); exported UTF-8 text is cut (B2). Reads 2D/Z/M/ZM into the Esri shape classes; converting to Maptor geometry drops Z/M; writes 2D only, one type per file; MultiPatch not supported; `.cpg` read, feature writers use code page 1256 |
| GeoJSON | ✓ | ✓ | Z is read but features are 2D; `crs` member ignored (SRID given by caller); no GeometryCollection |
| TopoJSON | ✓ | ✓ | Topologies with and without quantization are read and written (without it, decimal coordinates are kept as they are); the map export quantizes to 10 000 steps; 2D; writer shares only whole arcs (no split at junctions), matched by their two ends and point count |
| KML / KMZ | ✓ | ✓ | Attributes written with a `Schema` (all text) and read from `SimpleData` and `Data`; a KMZ with linked documents inside it is read. Styles read and written; feature read drops Z and flattens folders; only `SimpleData` attributes |
| GPX | ✓ | ✓ | Model keeps `ele` and time; the map import keeps only waypoint elevation; writer: points and multi-points (waypoints), lines and multi-part lines (one track segment per part), no time; elevation only for waypoints, from an `elevation` attribute |
| GML 2 / 3 | ✓ | ✓ | Feature collections are read (`featureMember`, `featureMembers`, WFS 2.0 `member`) with their simple properties as text attributes, and can be added to the map; single geometries read and written with Z; GML 2, 3.1 and 3.2, also latitude-first files; GML 3 output is the same as SQL Server's; no writer for feature collections; no curves or surfaces |
| DXF | ✓ | ✓ | Layer and colour per feature; curves densified; reader 2D, old-style `POLYLINE`/`VERTEX` included; writer: one closed polyline per ring, Z = 0, one layer "0", no attributes |
| Esri JSON | ✓ | ✓ | Z and M read and written at the geometry level (features are 2D); rings written closed, outer ring clockwise; no curves |
| SVG | ✓ | ✓ | All path commands; Béziers and arcs flattened into segments; no SRS. A whole layer is written as one picture fitted to 1000 px, north up, in the layer's own colours (layer export) |
| EPS | ✓ | ✓ | A whole layer is written as one picture fitted to 540 pt (layer export), see-through colours mixed with white; polygons filled and outlined, holes cut, points drawn as circles; the single-geometry writer still writes coordinates as they are; Béziers become 10 segments |
| GeoParquet | ✓ | ✓ | WKB encoding only (a GeoArrow-encoded file gets a clear error); files that use the new native geometry type of Parquet are not read. Z/M dropped; one row group, all in memory; CRS other than WGS 84 written as PROJJSON with its EPSG code (`"EPSG:n"` text only for an SRS Maptor cannot describe); added to and exported from the map |
| CSV / TSV | ✓ | ✓ | Points from x/y columns, with a source SRID; quoted fields are not unquoted (A11); layer export not implemented (drawing items only) |

## 2. Containers

### What the format allows

| | GeoPackage | File Geodatabase | Personal Geodatabase |
|---|---|---|---|
| Encoding | SQLite database | folder of binary files | MS Access `.mdb` |
| Owner | OGC | Esri (closed; documented by GDAL) | Esri (legacy) |
| Content | vector, tiles, plain tables | feature classes, tables, domains, subtypes, relationships, rasters | feature classes, tables, domains |
| Z / M | ✓ / ✓ | ✓ / ✓ | ✓ / ✓ |
| True curves | extension | ✓ | ✓ |
| Attributes | typed (SQL) | typed, with domains | typed, with domains |
| SRS | any (EPSG or WKT table) | any (WKT + wkid) | any (Esri WKT) |
| Spatial index | ✓ R-tree | ✓ | ✓ |
| Styling | extension only | ✗ | ✗ |
| Size limit | ~140 TB | 1 TB per table (default) | 2 GB |
| Platform | any | any | Windows |

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| GeoPackage | ✓ vector + tiles | ✗ | Several layers, R-tree bbox queries; Z/M dropped; no curves or collections |
| File Geodatabase | ✓ | ✗ (by design) | Domains, subtypes, relationships, new field types; Z/M dropped; curves become straight chords; MultiPatch not supported; no rasters |
| Personal Geodatabase | ✓ | ✓ | Windows only; 2D; point, multipoint, line and polygon |

## 3. Tiles

### What the format allows

| | MBTiles | PMTiles | Mapbox Vector Tiles | Cesium terrain |
|---|---|---|---|---|
| Encoding | SQLite database | one binary file | Protocol Buffers (one tile) | binary (quantized-mesh) or heightmap |
| Owner | Mapbox | Protomaps | Mapbox | Cesium |
| Holds | raster or vector tiles | raster or vector tiles | vector features of one tile | elevation |
| Tile grid | Web Mercator (TMS rows) | Web Mercator (z/x/y) | tile coordinates | geographic (EPSG:4326) |
| Can add tiles | ✓ | ✗ write-once | — | — |
| Served from plain file hosting | ✗ needs a server | ✓ HTTP Range | ✓ | ✓ |
| Repeated tiles stored once | ◐ (by schema) | ✓ | — | — |
| Attributes | — | — | typed values per layer | — |
| Z / M | — | — | ✗ | elevation is the data |
| Outer ring order | — | — | clockwise (y down) | — |

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| MBTiles | ✓ raster + vector | ✗ | TMS rows converted to z/x/y |
| PMTiles | ✓ | ◐ | Reader and writer handle leaf directories (root stays within 16 KB). Writer keeps everything in memory and does not de-duplicate, so it suits tile sets that fit in RAM. **No map layer uses PMTiles yet.** |
| Mapbox Vector Tiles | ✓ | ✗ | Several layers per tile, typed values |
| Cesium terrain | ✓ | ✗ | quantized-mesh-1.0 (with extensions) and heightmap-1.0, gzip-compressed or plain |

## 4. Raster / grid

### What the format allows

| | GeoTIFF | GRD (Esri ASCII grid) | World file | PRJ |
|---|---|---|---|---|
| Encoding | binary TIFF | text | text, 6 numbers | text (Esri WKT) |
| Owner | OGC | Esri | Esri | Esri |
| Holds | bands of cells, many data types | one band of numbers | position of an image | coordinate system only |
| SRS | ✓ GeoKeys (EPSG) | ✗ (`.prj` beside it) | ✗ (`.prj` beside it) | is the SRS |
| Compression | ✓ (LZW, Deflate, JPEG …) | ✗ | — | — |
| Web streaming | ✓ as Cloud Optimized GeoTIFF | ✗ | — | — |

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| GeoTIFF | ◐ | ✗ | Reads only 32-bit float, uncompressed, one band, and only when the file names its datum `GCS_WGS_1984` (Esri style): no GDAL file is read (A5). A low-level `TiffWriter` exists, but GDAL cannot open its files and Maptor cannot read them back (B6), so writing counts as not supported |
| GRD | ✓ | ✓ | Esri ASCII grid only (Golden Software `.grd` is a different format); header keywords in any order, `NODATA_value` optional, `xllcenter`/`yllcenter`, `dx`/`dy` when equal; numbers read the same in every Windows language; no SRS in the file. Added to the map as a shaded picture (colour ramp and hillshade, resampled to Web Mercator) |
| World file | ✓ | ✗ | No writer; `.wld` is not found by the map (A13) |
| PRJ | ◐ | ◐ | Geographic, UTM, Web Mercator, Mercator and Lambert conformal conic (2SP) agree with PROJ; others throw or are wrong (A14); a southern UTM zone is written as the northern one (B8) |

## 5. Encodings

### What the format allows

| | WKT | WKB / EWKB | SQL Server binary |
|---|---|---|---|
| Encoding | text | binary | binary |
| Owner | OGC / ISO 19125 (curves: ISO 13249) | OGC / ISO 19125; EWKB: PostGIS | Microsoft |
| Geometry collection | ✓ | ✓ | ✓ |
| Z / M | ✓ / ✓ | ✓ / ✓ | ✓ / ✓ |
| True curves | ✓ | ✓ | ✓ (version 2) |
| SRID inside | ✗ (EWKT ✓) | ✗ (EWKB ✓) | ✓ |
| Used by | APIs, SQL | GeoPackage, PostGIS, GeoParquet | SQL Server |

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| WKT | ✓ | ✓ | Six simple types with Z/M/ZM; no collection, no curves, no `EMPTY`, no `SRID=` prefix |
| WKB / EWKB | ✓ | ✓ | ISO and EWKB flags; no collection, no curves |
| SQL Server binary | ✓ | ✓ | Version 1 only (no curves); geometry and geography; geometry collections are read; agrees with `SqlGeometry` both ways |

## Not in the images

- **WMS, WFS, SLD** are services and styling, not file formats.
