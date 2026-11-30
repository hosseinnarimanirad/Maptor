# Format I/O: check with sample data, map wiring and gallery pages

Status: steps 1–5 done on 2026-11-30 (report: [`../spatial-formats/io-check-2026-11-30.md`](../spatial-formats/io-check-2026-11-30.md)).
Step 6, first round, also done that day: GML, the GeoJSON and Esri JSON export and the DXF export are fixed;
shapefile, KML, GeoParquet, GeoTIFF and Cesium terrain are left as they are and written up in
[`format-io-open-issues.md`](format-io-open-issues.md). Later rounds the same day fixed GeoParquet, Cesium
terrain, Esri JSON Z/M, KML/KMZ, DXF `POLYLINE` and GeoJSON with Z. **Steps 7–11 done 2026-11-30**, together
with TopoJSON with and without quantization; the map-level check is in the report. Related:
[`pmtiles-basemap.md`](pmtiles-basemap.md),
[`../spatial-formats/fact-sheet.md`](../spatial-formats/fact-sheet.md) (the list of known gaps).

## Goal

1. Find out, once and with real files, what each format reader and writer really does: with files
   written by Maptor **and** with files written by other software.
2. Make the formats usable from the map (add, export, save in a project), so an application built on
   `MapViewModelBase` gets them through the shared import and export commands.
3. Show them in the WPF gallery.

## Decisions

| Topic | Decision |
|---|---|
| SVG, EPS | Export only (no import on the map) |
| GPX | Import only (no export) |
| Sample data | Never in a repository. Kept in a local folder outside the repositories. |
| File tests | Run once from a throwaway project; the results go into a report. No test code for them is committed. |
| Cross-checks | Python packages may be installed and used (GDAL through `pyogrio`, `pyarrow`, `rasterio`, `ezdxf`, `pmtiles`) |
| Map export to add | GeoParquet, SVG, EPS |
| Map import to add | GeoParquet, GRD, GML |
| DXF polygons with holes | The reader rebuilds the holes |
| Fixing gaps | Not in this plan. The report lists them; each fix is a separate, small change. The failing tests below are the exception. |

## Where the formats stand today

From the code on 2026-11-30. Layer export goes through `FeatureSet.Export` (layer settings, export tab).

| Format | Library | Add to map | Export from map | Saved in project |
|---|---|---|---|---|
| Shapefile | R W | ✓ | ✓ | ✓ |
| GeoJSON | R W | ✓ | ✓ | ✓ |
| TopoJSON | R W | ✓ | ✓ | ✓ |
| KML / KMZ | R W | ✓ | ✓ | ✓ |
| DXF | R W | ✓ | ✓ | ✓ |
| Esri JSON | R W | ✓ | ✓ | ✓ |
| GPX | R W | ✓ | — (import only) | ✓ |
| CSV / TSV | R W | ✓ | drawing items only | ✓ |
| GML | R W (feature collections read) | ✓ (step 7) | ✗ | ✓ |
| GeoParquet | R W | ✓ (step 7) | ✓ (step 8) | ✓ |
| SVG, EPS | R W | — (export only) | ✓ (step 8) | — |
| GeoPackage | R | ✓ | ✗ (no writer) | ✓ |
| File Geodatabase | R | ✓ | — | ✓ |
| Personal Geodatabase | R W | own dialog | ✗ | ✗ |
| MBTiles | R | ✓ | ✗ (no writer) | ✓ |
| PMTiles | R W | ✗ (own plan) | ✗ | ✗ |
| Mapbox Vector Tiles | R | through MBTiles | — | — |
| Cesium terrain | R | ✗ | — | ✗ |
| GeoTIFF | R (narrow) W | ✓ | ✗ | ✓ |
| GRD | R W | ✓ (step 7, shaded picture) | ✗ | ✓ |
| World file | R W | ✓ | ✗ | ✓ |
| PRJ | R W | with shapefile | with shapefile | — |
| WKT, WKB/EWKB, SQL Server binary | R W | — | — | — |

## The tests that fail today

| Tests | What happens | Fix |
|---|---|---|
| `Geometry_DxfTest.RoundTrip_VariousGeometries_…` (`PolygonWithHole`, `PolygonWithTwoHole`) | The writer puts each ring in its own closed polyline (DXF polylines have no holes). The reader returns each ring as a separate polygon, so the first one has 4 points instead of 7 or 10. | On read, a closed polyline that lies inside another one on the same layer becomes its hole. |
| `EsriJson_AsWktTest.TestEsriJson_Wkt`, `EsriJson_SqlGeometryTest.TestEsriJson_SqlGeometryConversion` | Each test catches every exception and throws `NotImplementedException` instead, so the real error is hidden. It comes from one of twelve conversions (2D, 3D and empty point, multipoint, polyline, polygon). | Remove the catch, split into one case per geometry, then fix what the real error shows (most likely the 3D or the empty cases). |
| Four `MvtTileDecoderTest` cases (private test project) | `GZipStream` reports "unsupported compression method" on a sample tile. The tile starts with the gzip signature but is not valid gzip, or it is compressed another way (for example zlib). | Look at the first bytes of the tile (signature only) and make `MvtDecompressionHelper` handle that case. |

## Sample data

All of it lives in one local folder outside the repositories (path given to the scripts and the
throwaway project as an argument).

| Source | What it proves |
|---|---|
| **A. Synthetic set, written by Maptor** | Maptor write → Maptor read keeps the data |
| **B. The same synthetic set, written by other software** (GDAL and others, through Python) | Maptor reads what other tools write; and other tools read what Maptor writes |
| **C. Downloaded public files** (Natural Earth, the OGC GeoPackage samples, the GeoParquet specification examples, a Protomaps PMTiles sample) | Real-world size and odd cases |

The synthetic set, "Sample town", about 30 features:

- points, lines, polygons, a polygon with a hole, a multi-polygon, a multi-line, a multi-point;
- Z on some features, M on one line;
- attributes: integer, real, date, a long text, a null, and text in Latin and Persian script;
- the same features in WGS 84 and in one UTM zone;
- a small raster of the same area: an RGB image and an elevation grid, cut into tiles for levels 0–4.

The scripts that build B and download C are throwaway too; the report records the tool versions and
the download addresses, so the run can be repeated.

## The one-off check

For each format, where it applies:

1. **Read reference**: Maptor reads file B; feature count, geometry types, coordinates (with a
   tolerance), attributes and SRID are compared with the expected set.
2. **Round trip**: Maptor writes the set, reads it back, compares.
3. **Valid elsewhere**: GDAL (or the matching Python package) reads the Maptor-written file.
4. **Real files**: Maptor reads the files of source C; counts and timings only.

The result is one report, `docs/spatial-formats/io-check-<date>.md`: a table per family (pass, fail,
what was lost), the list of bugs found, and the corrections to the fact sheet. No file contents.

## Steps

| # | Step | Result |
|---|---|---|
| 1 | Fix the failing tests (table above) | 8 tests pass; committed |
| 2 | Sample data: install the Python packages, build the synthetic set and the reference files, download the public files | local folder only |
| 3 | One-off check, vector files (12 formats) | report section + bug list |
| 4 | One-off check, encodings and containers | report section + bug list |
| 5 | One-off check, tiles and raster | report section + bug list |
| 6 | Decide which of the bugs found are fixed now (each a small change with its own regular test built from in-code data) | fixes; committed |
| 7 | Map import: GeoParquet, GRD, GML (GML needs a feature reader first) | each a sub-step |
| 8 | Map export: GeoParquet, SVG, EPS in the layer export tab | each a sub-step |
| 9 | Map-level check with the samples: add every importable format, export and re-import, save and load a project; a few real-mouse checks (drag and drop, the import options dialog) with `MAPTOR_UI_TEST=1` | report section |
| 10 | Gallery pages | 3 pages |
| 11 | Fact sheet, images and READMEs updated from the report | docs |

Everything added to `ImportFormatDetector`, `AddDataFromFile` and `FeatureSet.Export` reaches every
application that uses the shared import and export commands; an application only needs a check.

### Step 10: gallery pages

The gallery cannot ship the sample files, so its pages build a small data set in code and write the
files to a temporary folder at run time.

| Page | Shows |
|---|---|
| **Open a file** | Writes the built-in set to each import format, then opens the chosen one (or a dropped file) on the map, with a panel of what was read: features, geometry type, SRS, fields |
| **Convert and export** | Exports the set to a chosen format, shows the size and what the format could not carry, and reopens the result beside the original where the format can be read |
| **Tiles and rasters** | MBTiles, PMTiles (file and `http://localhost`), GeoTIFF and GRD as layers; also the sample page of the PMTiles plan |

## Decisions of the second half

| Topic | Decision |
|---|---|
| CSV in the layer export | Not needed |
| TopoJSON | Read and write with and without quantization; the map export stays quantized (10 000) |
| SVG, EPS look | The layer's own fill, line colour and width; one picture fitted to a fixed width |
| GRD on the map | Colour ramp and hillshade, NoData transparent; CRS from the import options dialog |
| GeoParquet CRS | As the specification says: WGS 84 left out, other CRSs as PROJJSON |

## What was built in steps 7–11

| Step | Result |
|---|---|
| 7 | `GmlFeatureReader` and `GmlDataSource`; `GeoParquetDataSource` (saves edits back); GRD through `ElevationGridPicture` and `GeoRasterFileDataSource.CreateFromElevationGridAsync`; `ImportFormatDetector` knows `.gml`, `.parquet`, `.geoparquet`, `.asc`, `.grd` (GeoParquet and GML with a CRS need no dialog); the import options dialog previews GML and GRD; projects save and replay all three. |
| 8 | `FeatureSetExporter` (GeoParquet, SVG, EPS here; every other format through `FeatureSet.Export`), `PictureStyle` from the layer's symbology, three new choices in the export tab. |
| 9 | Throwaway run, 181 cases: see the report's "map-level check". |
| 10 | Gallery pages "Open a file", "Convert and export" and "Rasters", built on a made-up town written at run time (`Samples/FormatData`). PMTiles is not on the rasters page: opening a `.pmtiles` file as a layer is its own plan. |
| 11 | Fact sheet, the raster and summary images, the report, this plan and the READMEs. |

## Open questions

- Cesium terrain and Personal Geodatabase stay library-only (checked in steps 4 and 5, not wired).
- The export problems the map-level check found (E1–E5 in [`format-io-open-issues.md`](format-io-open-issues.md)).
