# Format I/O: open issues in shapefile, KML, GeoParquet, GeoTIFF and Cesium terrain

Status: written 2026-11-30. **No code of these five formats was changed.** Some of them work well in
daily use and some are not used by any application yet, so each issue is described here with
enough detail to fix it later, on its own.

Source: the one-off check in [`../spatial-formats/io-check-2026-11-30.md`](../spatial-formats/io-check-2026-11-30.md)
(problem numbers A… and B… are from that report). Every issue below was seen with a file: either a
file written by other software that Maptor could not read, or a file written by Maptor that other
software read wrongly. Where a cause was read from the code and not proved by a second test, it says so.

The four formats fixed on the same day (GML, GeoJSON export, Esri JSON export, DXF export) are listed
at the end.

How to read the tables: **Size** is the work to fix (S: a few lines; M: one class; L: a redesign).
**Risk** is the chance of breaking something that works today.

## 1. Shapefile

In daily use; reading works for everything the applications have met. Reading was correct for 2D
points, lines, polygons and multipoints, for PolyLineZ, PolygonZ and measured lines, for a UTM
`.prj`, and for the Natural Earth files (177 features and 168 fields in 42 ms).

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| S1 (B2) | **Exported text in UTF-8 is cut.** A text field's width is the longest value's length in *characters*; the width must be in *bytes*. Persian text takes two bytes a letter, so every value longer than half the widest one loses its end. | `Dbf/DbfFile.cs`, the write path that computes `maxLength` from `val.Length` (about line 772) | `مدرسه` is written as `مدرس`; GDAL and Maptor both read the cut value. Latin text is not affected. | Use `encoding.GetByteCount(value)` for the width, capped at 254. | S | Low: only widens fields |
| S2 (A6) | **A PointZ file without M values cannot be read.** The M value of a PointZ record is optional (record length 28 bytes instead of 36). GDAL leaves it out. The reader always reads it. | `ShpReader/PointZReader.cs`, `ReadElement` | `EndOfStreamException` on the last record; no layer is added. PolyLineZ and PolygonZ read fine. | Read M only when the record's content length says it is there. | S | Low |
| S3 | **Z and M are dropped** when shapes become geometries: `AsGeometry()` returns `Geometry<Point>`. | the Esri shape classes | Elevations of a 3D shapefile are lost on the map and in every export. | A `Geometry<PointZ>` path; larger than it looks because data sources are `Point`-typed. | L | Medium |
| S4 | **Writing is 2D and one geometry type per file**; a mixed set throws `ArgumentException` (a clear message). MultiPatch is not supported. | `Shapefile.SaveAsShapefile` | Known limits, not bugs. | — | — | — |
| S5 | **dBASE needs the code pages registered by the host.** `DbfFile`'s type initializer asks for code page 1256. | `Dbf/DbfFile.cs` static fields | Without `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` the first read throws `TypeInitializationException`. The applications register it; a new host (a console tool, a test) does not know it must. | Register the provider inside the library, or say so in the README. | S | Low |

Not Maptor's fault, but worth knowing: dBASE has no null (a null comes back as empty text) and no
text longer than 254 bytes; Windows-1256 has no Persian ye (U+06CC), so a file in that code page
cannot hold it.

## 2. KML and KMZ

In daily use. Reading the GDAL files was correct: 38 features in 7 folders, names, `SimpleData`
attributes and Persian text. Round trips through Maptor's own writer and reader keep everything.

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| K1 (B4) | **Written attributes are invisible to other software.** They go into `<ExtendedData><SchemaData><SimpleData name="…">`, but the file has no `<Schema>` declaring those fields and the `SchemaData` has no `schemaUrl`. | `KML/KmlWriter.cs` (about line 420), `KML/KmlDecorator.cs` | GDAL (LIBKML) lists no attribute columns (Google Earth was not tried). Geometry, names and styles are fine, and Maptor reads its own files back completely. | Either add a `<Schema id="…">` with one `SimpleField` per attribute and `schemaUrl="#…"`, or write untyped `<Data name="…"><value>` elements, which need no schema. The second is smaller. | M | Medium: the reader must keep reading files written before the change |
| K2 (A9) | **A KMZ whose `doc.kml` links to other files inside the archive gives nothing.** GDAL's LIBKML driver writes one KML per layer and a `doc.kml` of `NetworkLink`s. | `KMZ/KmzReader.cs`: only `doc.kml` (or the first `.kml`) is read | 0 features, then "empty file". | Follow `NetworkLink/Link/href` to entries inside the same archive. | M | Low |
| K3 | **Altitude is dropped** on reading: the reader returns `Geometry<Point>`. | `KML/KmlReader.cs` | 3D tracks become 2D. | As S3. | L | Medium |
| K4 | **Folders are flattened**: the map groups features by geometry type, not by folder. | `MapViewModelBase.AddKmlfile` | A file with many folders becomes three sub-layers. | A design decision, not a bug. | — | — |

## 3. GeoParquet

Not used by an application yet (no import or export on the map). Maptor writes valid files: geopandas
read all of them, including mixed geometry types and a UTM file.

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| P1 (A2) | **Files written by current pyarrow cannot be read.** 8 of 9 files from geopandas 1.2 with pyarrow 26, and the GeoParquet specification's own example file, fail while the file footer is read. | The `Parquet.Net` package, version 4.15.0 (`Directory.Packages.props`). Not Maptor's code: the footer has fields this version does not know. | `InvalidOperationException: don't know how to skip type 14` (or `Set`, `Stop`). One small points file happened to read. | Upgrade `Parquet.Net` (5.x changed parts of its API, so the reader and writer need a pass) and rerun the reference files. | M | Medium: a package upgrade |
| P2 (B11) | **A CRS other than WGS 84 is written as the text `EPSG:n`.** The specification wants a PROJJSON object, or `null` for unknown. | `GeoParquetMetadata.CrsFor` | geopandas and GDAL accept the text; a strict reader may not. | Write PROJJSON; needs a PROJJSON writer for the supported projections. Until then the choice is `EPSG:n` (works in practice) or `null` (loses the CRS). | M | Low |
| P3 | **Z and M are dropped**, on reading and writing. | reader and writer use `Geometry<Point>` | 3D files become 2D. | As S3. | L | Medium |
| P4 | **GeoArrow geometry encoding** (GeoParquet 1.1) is not read; only WKB. Not confirmed separately: the test file failed earlier, at P1. | `GeoParquetReader` | — | Check again after P1. | — | — |
| P5 | **Everything is read into memory, one row group.** | reader and writer | Fine for small files; a large file needs paging. | Later. | M | Low |

## 4. GeoTIFF

The reader is used for elevation files and the writer for the map's image export. **No file that GDAL
wrote could be read, and GDAL could not open any file that Maptor wrote**, so this format needs a
check with the files the applications really use before anything is concluded: those files evidently
work. The likely reason is in G1: they come from Esri software.

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| G1 (A5a) | **Only files that name their datum the Esri way are accepted.** The bounding box is computed only if the file's text parameters contain `GCS_WGS_1984`. GDAL writes `WGS 84`. | `GeoTiff/GeoTiffMetadata.cs`, `GetGeodeticWgs84BoundingBox` | `NotImplementedException` for a valid WGS 84 file from GDAL or QGIS. | Read the coordinate system from the GeoKeys (the EPSG code in key 2048 or 3072) and not from the text. | M | Medium |
| G2 (A5b) | **Small files fail before that.** A TIFF tag whose values fit in four bytes stores them in the tag itself; the reader takes those bytes as a file offset. | `GeoTiff/GeoTiffReader.cs`, `ReadTagUIntArray` and `ReadTagUShortArray` | `ArgumentOutOfRangeException` for a 64 × 48 image (two strips). A 600 × 400 image gets past this point. | When `count × size ≤ 4`, read the values from the tag. | S | Low |
| G3 (A5c) | **Only 32-bit float, uncompressed, little-endian, in strips.** | `ReadRaster` | "Unsupported TIFF format" for LZW, Deflate, tiled, int16, float64 and big-endian files. Most elevation files on the web are compressed. | Deflate and LZW for strips and tiles, and int16, cover nearly all DEMs. | L | Low: new code paths |
| G4 (B6) | **Files from `TiffWriter` are not valid for GDAL.** Both a float32 grid and an 8-bit RGB image: "failed to read directory at offset …". Maptor's own reader cannot read them back either. Other viewers were not tried, so it is not known whether they tolerate these files. | `GeoTiff/TiffWriter.cs` | GDAL refuses the file, and QGIS reads rasters through GDAL. | Compare the written directory (offset, entry count, tag order: tags must be in ascending order) with the TIFF 6.0 layout. The cause was not looked for. | M | Medium: the map's image export uses it |
| G5 | **A GeoTIFF is placed on the map only with a world file beside it.** The map's data source asks for a world file even for kind `GeoTiff`. | `GeoRasterFileDataSource.LoadAsync` | An RGB GeoTIFF with only its internal georeferencing is not loaded (the data source is null). | Use `GeoTiffMetadata` when no world file exists. Depends on G1. | S | Low |

## 5. Cesium terrain

Not used by an application yet. **Neither reader follows the published format**; a real tile from a
public test set fails.

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| C1 (A3) | **quantized-mesh-1.0 is decoded with the wrong layout.** The format stores the `u`, `v` and `height` arrays as plain unsigned 16-bit values (zig-zag encoded differences), then padding to a 2-byte (or 4-byte) boundary, then the triangle indices as 16-bit values (32-bit when there are more than 65,536 vertices), then four edge lists with 16-bit (or 32-bit) indices. The reader reads variable-length integers for all of them, no padding, and 32-bit edge indices. | `CesiumTerrain/QuantizedMesh/QuantizedMeshReader.cs`: `ReadQuantizedVertexData`, `ReadIndices`, `ReadEdgeIndices`, `DecodeVariableLengthUInt` | `EndOfStreamException`. Checked with a hand-written tile (9 vertices, 8 triangles) and with a real one (103 vertices, 127 triangles, whose size agrees with the layout above). | Rewrite the three read methods to the layout above; the header and the extension reading can stay. | M | None: nothing reads terrain today |
| C2 (A4) | **heightmap-1.0 tiles are refused.** A tile is 65 × 65 16-bit heights followed by a child-mask byte and a water mask (1 byte, or 256 × 256): 8,452 bytes or more. The reader accepts only a length that is exactly a square of heights. | `CesiumTerrain/Heightmap/HeightmapReader.cs`, `DetectGridSize` | "Invalid heightmap file size: 8452 bytes". | Take the first 65 × 65 values and read the two masks. | S | None |
| C3 | **Gzip is not undone.** Terrain servers and tile sets on disk usually hold gzip-compressed tiles. | both readers | The compressed bytes are parsed as a tile. | Check for the gzip signature first, as `MvtDecompressionHelper` does for vector tiles. | S | None |
| C4 | **`TerrainReader.DetectFormat` answers `Unknown`** for valid tiles of both kinds. | `CesiumTerrain/Common/TerrainReader.cs` | `ReadAuto` cannot be used. | Follows from C1–C3. | S | None |

The README of this folder says both formats are read. Until C1–C3 are fixed that is not true; the
fact sheet already says so.

## Fixed on 2026-11-30 (for reference)

| Format | What was wrong | Fix |
|---|---|---|
| GML 2 and 3 | The readers threw for every geometry, even the writers' own output; the writers gave invalid polygons and multi-geometries. Nothing in the library used them and their tests were commented out. | The four classes keep their public methods and are rebuilt on plain XML handling (`GmlGeometryReader`, `GmlGeometryWriter`, `GmlCoordinateText`, `GmlShape`). GML 3 output is identical to SQL Server's `AsGml()`. Reads GML 2, 3.1 and 3.2 from GDAL, including latitude-first files; GDAL reads all output. 124 tests re-enabled. |
| GeoJSON and Esri JSON export | Every space inside text values was removed. | "Remove spaces" now means compact JSON; values are untouched. |
| Esri JSON export | Rings were open; a multi-polygon lost its rings; `wkid` was 0. | Rings are closed, the outer ring clockwise and holes counter-clockwise whatever the input direction; every ring of every part is written; `wkid` is set. GDAL reads all of it. |
| DXF export | `OBJECTS` was written before `ENTITIES`, which GDAL (and so QGIS) refuses; holes were not written. | Standard section order; one closed polyline per ring. Confirmed by moving only that section in an exported file: GDAL then read it. |

## Still open in other formats

Listed in the report, not described here: TopoJSON without quantization (A7), DXF release 12
`POLYLINE` files (A8), Esri JSON with Z or M (A10), CSV quoted fields (A11), GRD headers (A12), `.wld`
world files (A13), PRJ projections (A14, B8), PMTiles de-duplication (B9), SVG and EPS scale (B10),
a GeoJSON polygon with Z, and geometry collections and `EMPTY` in WKT and WKB.
