# Format I/O: open issues in shapefile and GeoTIFF, and what was fixed in the other formats

Status: written 2026-11-30, updated the same day. **Shapefile and GeoTIFF code was not changed**: shapefile
works well in daily use and GeoTIFF needs a look at the files the applications really use first, so
their issues are described here with enough detail to fix them later, one at a time. KML and KMZ,
GeoParquet, Cesium terrain, and the two reading problems of DXF and GeoJSON were fixed afterwards; their
sections say what was done and what is left.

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

## 2. KML and KMZ (K1 and K2 fixed on 2026-11-30)

In daily use. Reading the GDAL files was correct before the fix: 36 features in 7 folders, names,
`SimpleData` attributes and Persian text. Round trips through Maptor's own writer and reader keep everything.

**Fixed**

| # | Issue | What was done |
|---|---|---|
| K1 (B4) | Written attributes were invisible to other software: they went into `<SchemaData><SimpleData>` with no `<Schema>` declaring the fields. GDAL listed none of them. | The writer adds one `<Schema id="attributes">` with a `SimpleField` (type string) for every attribute name, and each `SchemaData` points at it with `schemaUrl="#attributes"`. Nothing else in the output changed, so a file from the new writer is still read by older versions of Maptor, and files written before still read (there is a test for each). GDAL now shows every attribute. Tried first on a copy of an exported file with only this change. Google Earth was not tried. |
| — | The reader did not read untyped attributes, `<Data name="…"><value>…</value></Data>`, the form Google Earth writes. Found while reading the code for K1. | The reader reads them as well as `SimpleData`. Nothing it read before changes. |
| K2 (A9) | A KMZ whose `doc.kml` only links to other files inside the archive (`NetworkLink`, as GDAL's LIBKML driver writes) gave nothing. | `KmzDocuments` finds the documents linked from the main one, directly or through another linked document, each once; `KmzReader` adds their features to those of the main document. A link to the web, to a missing entry or out of the archive is ignored, and a linked document that cannot be parsed is skipped, so an archive that read before reads the same. |

**Still open**

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| K3 | **Altitude is dropped** on reading: the reader returns `Geometry<Point>`. | `KML/KmlReader.cs` | 3D tracks become 2D. | As S3. | L | Medium |
| K4 | **Folders are flattened**: the map groups features by geometry type, not by folder. | `MapViewModelBase.AddKmlfile` | A file with many folders becomes three sub-layers. | A design decision, not a bug. | — | — |
| K5 | **Saving a multi-file KMZ writes one `doc.kml`.** The map saves a KMZ layer by rewriting the archive from its features; an archive that came as several linked documents becomes a single document. | `KmzDataSource` | The data is kept; the file's inner layout is not. | Only matters if the layout must survive; then write the documents back one by one. | M | Low |
| K6 | **Attribute types are all text** in the written `Schema`. | `KmlWriter.CreateAttributeSchema` | Other software reads numbers as text. | Declare `int` / `float` when every value of a field parses as one. Left out so that a value such as `007` is never changed. | S | Low |

## 3. GeoParquet

Not used by an application yet (no import or export on the map). Maptor writes valid files: geopandas
reads all of them, including mixed geometry types and a UTM file.

**Fixed on 2026-11-30**

| # | Issue | What was done |
|---|---|---|
| P1 (A2) | Files written by current pyarrow could not be read: 8 of 9 files from geopandas 1.2 with pyarrow 26 failed inside the `Parquet.Net` package, while the file metadata was read (`don't know how to skip type 14`). | `Parquet.Net` 4.15.0 → **5.1.1** in `Directory.Packages.props`. No code change was needed and all 9 files now read, with the right values and CRS. 4.25.0 still failed. 5.1.1 is the newest version that fits: 5.2 and later need a newer `System.Text.Json` than the repository pins (9.0.7), 5.4 and later need version 10, and 5.6 and 6.x no longer support .NET Standard. Only the test project references this library, so no application is affected. |
| P4 | A file with a GeoArrow geometry encoding (GeoParquet 1.1: `point`, `polygon`, …) failed with "geometry column not found". | Still not read, but the reader now says so: `NotSupportedException: Geometry encoding 'multipolygon' … Only WKB is read.` |

**Still open**

| # | Issue | Where | How it shows | Suggested fix | Size | Risk |
|---|---|---|---|---|---|---|
| P2 (B11) | **A CRS other than WGS 84 is written as the text `EPSG:n`.** The specification wants a PROJJSON object, or `null` for unknown. | `GeoParquetMetadata.CrsFor` | geopandas reads the file with the right CRS; a strict reader may not. | Write PROJJSON; needs a PROJJSON writer for the supported projections. Until then the choice is `EPSG:n` (works in practice) or `null` (loses the CRS). | M | Low |
| P3 | **Z and M are dropped**, on reading and writing. | reader and writer use `Geometry<Point>` | 3D files become 2D. | As S3. | L | Medium |
| P5 | **Everything is read into memory, one row group.** | reader and writer | Fine for small files; a large file needs paging. | Later. | M | Low |
| P6 | **Files that use the new native geometry type of Parquet are not read.** The current example file of the GeoParquet repository (it calls itself version 2.0.0) is one: `Parquet.Net` 5.1.1 returns no file metadata for it, so the reader reports that the `geo` key is missing. Why the package returns none was not looked into; the native type is the likely reason. | the package | "GeoParquet metadata ('geo' key) not found". | Needs a `Parquet.Net` version that knows the type, which means leaving .NET Standard 2.1 for this library. | L | — |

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

## 5. Cesium terrain (fixed on 2026-11-30)

Not used by an application yet. Before the fix neither reader followed the published format and a
real tile failed. Now a real quantized-mesh tile (103 vertices, 127 triangles) and hand-built tiles of
both formats read correctly, zipped or not.

| # | Issue | What was done |
|---|---|---|
| C1 (A3) | quantized-mesh-1.0 was decoded as variable-length integers. | `QuantizedMeshReader` now reads the layout of the format: the `u`, `v` and `height` arrays as unsigned 16-bit zig-zag differences, padding to the index size, 16-bit triangle and edge indices (32-bit when the tile has more than 65,536 vertices). The JSON of the metadata extension is read without its length prefix. |
| C2 (A4) | heightmap-1.0 tiles (8,452 bytes or more) were refused. | `HeightmapReader` reads the 65 × 65 heights as the format defines them (unsigned 16-bit, 1/5 m units above -1000 m), then the child-tile mask and the water mask, which `HeightmapData` now exposes. A file that is only a square grid of 16-bit values is read as before (signed metres). |
| C3 | Gzip was not undone. | `TerrainTileBytes` unzips a tile that starts with the gzip signature, reusing the check vector tiles use. |
| C4 | `TerrainReader.DetectFormat` answered `Unknown`. | Heightmap by size; otherwise quantized mesh if the file reads into a consistent mesh. |

Left: no writer (by design); the 32-bit index path has no test tile (it needs more than 65,536
vertices); no real heightmap-1.0 tile was available, so that format is checked only against tiles
built from its description.

## 6. Two reading problems (fixed on 2026-11-30)

### DXF: old-style `POLYLINE` entities lost vertices, and the entity after them

This was not about release 12 as such. It is about the `POLYLINE` entity with `VERTEX` entities after
it and a `SEQEND` at the end, which every DXF version can contain. Release 12 has no `LWPOLYLINE`, so
there every polyline is of this kind; in newer files AutoCAD still uses it for **3D polylines**,
polylines with fitted curves and meshes.

There were two faults in `DxfReader`, both from the same cause: the reader looks for the next line
that says `0`, and the name of the default layer is also `0`.

1. **The first vertex.** `ParsePolyline` read the header of the `POLYLINE` and stopped with the position
   on the word `VERTEX`; the vertex loop expected to start on the `0` before it and skipped ahead to
   the next line saying `0`. Normally that was the start of the second vertex, so the first vertex was
   silently lost (100, 101, 102, 103 read as 101, 102, 103). On layer `0` the layer name of the first
   vertex was taken for the marker and the polyline lost every point.
2. **The entity after `SEQEND`.** The data of `SEQEND` itself was not read. Its last pair is usually its
   layer, so on layer `0` that value was taken for a marker, the real marker after it was taken for an
   entity type, and the next entity was lost. In the release 12 test file this left 1 polyline of 8.

Fixed: the header loop steps back to the marker before leaving, and `SEQEND` is skipped as code/value
pairs (`SkipToNextEntity`), in the polyline parser and where it ends the attributes of an `INSERT`. The
release 12 file now gives 8 polylines with all 29 points; tests cover open and closed polylines on
layer `0` and on another layer, with the entities that follow them.

Not changed, because it is the same weakness in a place where no failure was shown: an entity type the
reader does not know is still skipped by looking for the next line that says `0`. If such an entity
ends with a pair whose value is `0`, the entity after it can be lost in the same way.

### GeoJSON: a polygon with Z threw

`GeoJsonFeature.AsFeature` (and `TransformToWeMercator`) turned a geometry with Z into a 2D one from its
`Points` list. Only a point or a line string keeps its positions there; a polygon keeps its rings in
`Geometries`, and so does every multi-part type, so `Points` was null and the code threw
`ArgumentNullException`. Both now call `Geometry<Point>.ConvertFrom(geometry)`, which walks rings and
parts. Polygons and multi-geometries with Z are read as 2D features, like points and lines with Z.

## Fixed on 2026-11-30 (for reference)

| Format | What was wrong | Fix |
|---|---|---|
| GML 2 and 3 | The readers threw for every geometry, even the writers' own output; the writers gave invalid polygons and multi-geometries. Nothing in the library used them and their tests were commented out. | The four classes keep their public methods and are rebuilt on plain XML handling (`GmlGeometryReader`, `GmlGeometryWriter`, `GmlCoordinateText`, `GmlShape`). GML 3 output is identical to SQL Server's `AsGml()`. Reads GML 2, 3.1 and 3.2 from GDAL, including latitude-first files; GDAL reads all output. 124 tests re-enabled. |
| GeoJSON and Esri JSON export | Every space inside text values was removed. | "Remove spaces" now means compact JSON; values are untouched. |
| Esri JSON export | Rings were open; a multi-polygon lost its rings; `wkid` was 0. | Rings are closed, the outer ring clockwise and holes counter-clockwise whatever the input direction; every ring of every part is written; `wkid` is set. GDAL reads all of it. |
| DXF export | `OBJECTS` was written before `ENTITIES`, which GDAL (and so QGIS) refuses; holes were not written. | Standard section order; one closed polyline per ring. Confirmed by moving only that section in an exported file: GDAL then read it. |

| Esri JSON, Z and M | A feature set with Z or M threw `NotImplementedException`. The ArcGIS REST API "Geometry objects" reference allows both: a point has `z` and `m` values; the other types set `hasZ` / `hasM` and write positions as `[x, y, z]`, `[x, y, m]` or `[x, y, z, m]`. | `EsriJsonGeometry.Parse` returns `Geometry<PointZ>`, `Geometry<PointM>` or `Geometry<PointZM>` accordingly (it now uses the point factories it was already given but never called). Writing sets the flags. Features stay 2D, as everywhere in the library. |
| GeoParquet, Cesium terrain | See sections 3 and 5. | |

| TopoJSON (A7) | A topology without quantization threw (arcs read as whole numbers), and the writer, with quantization off, rounded every coordinate to a whole number and delta-encoded it. | Arcs are decimals. With a `transform`, positions are differences from the one before; without one they are the coordinates themselves, as the specification says, both ways. |
| GRD header (A12) | Six header lines in a fixed order were assumed; numbers were read with the Windows language. | Keywords in any order until the first value; `NODATA_value` optional; `xllcenter`/`yllcenter`; `dx`/`dy` when equal (unequal cells are refused with that reason); invariant culture for reading and writing; a row may span lines. |
| EPS writer | Fill used up the path, so polygons lost their outlines; only the last ring was closed; points were invisible (a line of no length); colours were written with the Windows language. | Fill inside `gsave`/`grestore`, then stroke; every ring closed and holes cut (`eofill`); points as circles; invariant numbers. |
| SVG and EPS scale (B10) | Coordinates were written as they are. | For a whole layer (`WriteFeatures`, used by the layer export) the drawing is fitted to a fixed width, north up (`PictureFrame`). The single-geometry writers are unchanged. |
| GeoParquet CRS | A projected CRS was written as the text `"EPSG:n"`, which the specification does not allow. | PROJJSON (`ProjJsonWriter`): geographic, UTM, Transverse Mercator, Mercator, Web Mercator, Lambert Conformal Conic and Cylindrical Equal Area, with the EPSG code as `id`. |

## Still open in other formats

Listed in the report, not described here: CSV quoted fields (A11), `.wld` world files (A13), PRJ projections
(A14, B8), PMTiles de-duplication (B9), and geometry collections and `EMPTY` in WKT and WKB.

Found by the map-level check (report, step 9), not changed:

| # | Issue | Where | Suggested fix |
|---|---|---|---|
| E1 | Shapefile export throws when features have different attribute names. | `DbfFile.MakeDbfFieldsAndMaps` | Take the union of the names; write empty values where a feature has none. Shapefile code: on your word. |
| E2 | GeoJSON, TopoJSON and Esri JSON export of features read from KML throw "object cycle". | KML features' attribute values | Turn attribute values into plain values (text, number) when a KML feature is read, or when a feature is written. |
| E3 | GeoJSON and TopoJSON export of features read from DXF throw: infinite numbers. | DXF attributes | Leave out (or write as null) values that are not finite. |
| E4 | The GPX writer leaves out multi-part lines. | `GpxFormat.WriteFromFeatures` | Write one track with one segment per part. |
| E5 | The ESRI `.prj` writer puts `StandardParallel2` where Transverse Mercator and Lambert expect the latitude of origin (and, for Lambert, the scale factor). Zero for UTM, so UTM files are right. | `CoordinateSystemExtensions.AsEsriPrjFile` | Use `LatitudeOfOrigin` and `ScaleFactor`. Seen while writing PROJJSON, which uses the right ones. |
