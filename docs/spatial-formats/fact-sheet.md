# Spatial formats in Maptor — fact sheet

Working source for the format-comparison images: one table per group, plus a summary that compares
the groups. Each table has two parts: **what the format allows** (the specification) and **what
Maptor does with it** (checked against the code on 2026-11-29). Cells marked *(check)* still need a
look at the specification before they go into an image.

Legend: ✓ yes · ✗ no · ◐ partly · — does not apply

## Summary: the groups compared

| | Vector files | Containers | Tiles | Raster / grid | Encodings |
|---|---|---|---|---|---|
| Members | Shapefile, GeoJSON, TopoJSON, KML/KMZ, GPX, GML, DXF, ESRI JSON, SVG, EPS | GeoPackage, File Geodatabase, Personal Geodatabase | MBTiles, PMTiles, Mapbox Vector Tiles, Cesium terrain | GeoTIFF, GRD, World file, PRJ | WKT, WKB/EWKB, SQL Server binary |
| Holds | features of one layer (a few: several) | many layers, tables, rules | pre-cut map images or vector tiles | a grid of cells | one geometry, no attributes |
| Layers per file | usually 1 | many | 1 tile set | 1 grid (bands) | — |
| Can be updated in place | rewrite the file | ✓ (database) | MBTiles ✓, PMTiles ✗ | rewrite | — |
| Served over the web | download whole | ✗ (desktop) | ✓ built for it | GeoTIFF as COG | inside other formats |
| Typical use | exchange, small data sets | a whole project or data model | basemaps | elevation, imagery | databases, APIs |

## 1. Vector files

### What the format allows

| | Shapefile | GeoJSON | TopoJSON | KML / KMZ | GPX | GML | DXF | ESRI JSON | SVG | EPS |
|---|---|---|---|---|---|---|---|---|---|---|
| Encoding | binary (+ dBASE) | text JSON | text JSON | text XML / ZIP | text XML | text XML | text or binary | text JSON | text XML | text PostScript |
| Owner | Esri (open spec) | IETF RFC 7946 | community | OGC | Topografix | OGC / ISO 19136 | Autodesk | Esri | W3C | Adobe |
| Files | 3+ (`.shp .shx .dbf .prj …`) | 1 | 1 | 1 | 1 | 1 (+ XSD) | 1 | 1 | 1 | 1 |
| Geometry types in one layer | one | mixed | mixed | mixed | points + lines | mixed | mixed (CAD entities) | one | shapes | shapes |
| Multi-geometries | ✓ (parts) | ✓ | ✓ | ✓ MultiGeometry | ✗ | ✓ | ◐ (blocks) | ✓ (parts) | — | — |
| Geometry collection | ✗ | ✓ | ✓ | ✓ | ✗ | ✓ | — | ✗ | — | — |
| Z | ✓ | ✓ | *(check)* | ✓ altitude | ✓ `ele` | ✓ | ✓ | ✓ | ✗ | ✗ |
| M | ✓ | ✗ | ✗ | ✗ | time per point | ✗ | ✗ | ✓ | ✗ | ✗ |
| True curves | ✗ | ✗ | ✗ | ✗ | ✗ | ✓ | ✓ arcs, splines | ✓ (newer) | ✓ Bézier, arcs | ✓ Bézier |
| Outer ring order | clockwise | counter-clockwise | *(check)* | *(check)* | — | any | — | clockwise | — | — |
| Attributes | typed (dBASE), 10-char names, no null | JSON values | JSON values | strings (typed via Schema) | fixed set + extensions | typed (XSD) | layer, colour, XDATA | typed fields | ✗ | ✗ |
| SRS | any (`.prj`) | WGS 84 only | any (unstated) | WGS 84 only | WGS 84 only | any (`srsName`) | none | any (wkid / WKT) | none | none |
| Several layers | ✗ | ✗ | ✓ named objects | ✓ folders | — | ✓ | ✓ CAD layers | ✗ | ◐ groups | ✗ |
| Styling | ✗ | ✗ | ✗ | ✓ | ✗ | ✗ (SLD apart) | ✓ | ◐ renderer in service JSON | ✓ | ✓ |
| Size limit | 2 GB per `.shp` / `.dbf` | none | none | none | none | none | none | none | none | none |

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| Shapefile | ✓ | ✓ | Reads 2D/Z/M/ZM into the Esri shape classes; converting to Maptor geometry drops Z/M; writes 2D only, one type per file; MultiPatch not supported; `.cpg` read, feature writers use code page 1256 |
| GeoJSON | ✓ | ✓ | Z read; `crs` member ignored (SRID given by caller); no GeometryCollection |
| TopoJSON | ✓ | ✓ | 2D; quantization; writer shares only identical whole arcs (no split at junctions) |
| KML / KMZ | ✓ | ✓ | Styles read and written; feature read drops Z and flattens folders; only `SimpleData` attributes |
| GPX | ✓ | ✓ | Model keeps `ele` and time; the map import keeps only waypoint elevation; writer: points and lines, no elevation or time |
| GML 2 / 3 | ✓ | ✓ | Single geometries only (no features, no attributes); GML 3 without curves or surfaces |
| DXF | ✓ | ✓ | Layer and colour per feature; curves densified; reader 2D; writer Z = 0, one layer "0", no attributes |
| ESRI JSON | ✓ | ✓ | Z/M read into geometry, dropped when converted to features; no curves |
| SVG | ✓ | ✓ | One geometry per file; curve commands not approximated (wrong for arcs) |
| EPS | ✓ | ✓ | One geometry per file; Béziers become 10 segments |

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
| GeoPackage | ✓ vector + tiles | ✗ | Several layers, R-tree bbox queries; **geometries with Z or M come back empty**; no curves or collections |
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
| Outer ring order | — | — | clockwise (y down) *(check)* | — |

### What Maptor does

| | Read | Write | Notes and gaps |
|---|---|---|---|
| MBTiles | ✓ raster + vector | ✗ | TMS rows converted to z/x/y |
| PMTiles | ✓ | ◐ | Reader handles leaf directories. Writer keeps everything in memory, does not de-duplicate, writes no leaf directories and does not check the 16 KB root-directory limit, so it suits small tile sets only. **No map layer uses PMTiles yet.** |
| Mapbox Vector Tiles | ✓ | ✗ | Several layers per tile, typed values |
| Cesium terrain | ✓ | ✗ | Quantized-mesh with extensions, heightmap |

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
| GeoTIFF | ◐ | ✓ | Reads only 32-bit float, uncompressed, one band (elevation); writes uncompressed with GeoKeys |
| GRD | ✓ | ✓ | No SRS |
| World file | ✓ | ✓ | |
| PRJ | ✓ | ✓ | Common projections (LCC, TM, Mercator, Web Mercator, …) |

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
| WKT | ✓ | ✓ | Six simple types with Z/M/ZM; no collection, no curves |
| WKB / EWKB | ✓ | ✓ | ISO and EWKB flags; no collection, no curves |
| SQL Server binary | ✓ | ✓ | Version 1 only (no curves); geometry and geography |

## Not in the images

- **GeoParquet** (read and write, not wired to the map) and **CSV/TSV** (points) are also supported.
  Should they join the vector group?
- **WMS, WFS, SLD** are services and styling, not file formats.
