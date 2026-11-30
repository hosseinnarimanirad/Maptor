# Export fixes E1–E5: plan

Status: written 2026-11-30; **E5, E4 and E2 built the same day** (tests: `Spatial/ExportFixesTests.cs`), E1 dropped, E3 withdrawn. Decisions: GPX segments stay separate lines on reading; values that are not plain are left out. The problems were found by the map-level check
([`../spatial-formats/io-check-2026-11-30.md`](../spatial-formats/io-check-2026-11-30.md), step 9) and are
listed in [`format-io-open-issues.md`](format-io-open-issues.md). Each cause below was confirmed in the code
(and, for E3, with the sample files) before this plan was written.

## What changed while planning: E3 is withdrawn

E3 said "features read from DXF hold infinite numbers". They do not: the DXF samples are in UTM metres, and the
throwaway checker answered the import options dialog with WGS 84 because their file names do not say "utm". The
metres were then taken as degrees (a latitude of 3.9 million), projecting them to Web Mercator gave infinite
coordinates, and JSON cannot write those. In the application the import options dialog guesses the CRS from the
coordinates and warns when they do not fit, so a user does not get there by accident. What is left of it is
general and small, and goes into E2: a value that is not a finite number (NaN, infinity) makes the JSON writers
throw with a message that does not say which value.

## The fixes

| # | Problem | Cause (confirmed) | Fix | Where |
|---|---|---|---|---|
| E5 | The ESRI `.prj` written for Transverse Mercator and Lambert Conformal Conic has wrong parameters | `AsEsriPrjFile` writes `StandardParallel2` as `Latitude_Of_Origin` (TM and LCC) and as `Scale_Factor` (LCC). For UTM both are 0, so UTM files, the common case, are right. The `.prj` reader already reads the right properties. | Write `LatitudeOfOrigin` and `ScaleFactor`. | `Core.Spatial/Extensions/CoordinateSystemExtensions.cs` (3 lines) |
| E4 | The GPX writer leaves out multi-part lines | `GpxFormat.WriteFromFeatures` handles `Point` and `LineString` only | A `MultiLineString` becomes one track with one `trkseg` per part (the GPX model already has segments). A `MultiPoint` becomes one waypoint per point. Polygons stay out (GPX has none). | `Core.Spatial/IO/Gpx/GpxFormat.cs` |
| E2 | GeoJSON, TopoJSON and Esri JSON export of features read from KML throw "object cycle"; any NaN or infinite number makes them throw too | KML features keep their style and region as objects under `__KmlStyleMetadata` and `__KmlRegionMetadata` (the style holds XML elements, which point back to their parents). KML export and drawing need them, so they must stay on the feature. | Before writing, `FeatureSetExporter` gives every format except KML and KMZ copies of the features whose attributes are plain values only: text, numbers, true/false, dates and empty. Other values are left out, and a number that is not finite becomes empty. The layer's own features are not touched. | new `Core.Persistence/Export/ExportAttributes.cs` (one job: plain attribute copies), called from `FeatureSetExporter` |
| ~~E1~~ | Shapefile export throws when features have different attribute names | `DbfFile.MakeDbfFieldsAndMaps` takes the fields from the first feature only | **Dropped (decision 2026-11-30):** features must have the same attributes to be exported to a shapefile. | — |

Seen in the same code, not part of the fix (each would be its own change, on your word):

- `MakeDbfFieldsAndMaps` casts a text field's length to `byte`, so a value longer than 255 characters gives a
  wrong (wrapped) field length; the fix would cap it at 254.
- `DbfFile.Write` catches every exception and drops it, so a failed `.dbf` is left half-written without a word.

## Steps

One step at a time, each with its own tests built from in-code data, and both test suites at 0 failed:

1. **E5**: `.prj` for TM and LCC. Test: write a TM and an LCC `.prj` with a non-zero latitude of origin and
   scale factor, read it back, same parameters. Check with GDAL (pyproj) once.
2. **E4**: GPX multi-part lines and multi-points. Test: a two-part road writes one track with two segments.
3. **E2**: plain attribute copies in `FeatureSetExporter`. Tests: features with a style object, a NaN and an
   infinity export to GeoJSON, TopoJSON and Esri JSON; KML export of the same features still writes the style;
   the layer's features still have their metadata afterwards.
4. **Check again**: fix the checker (DXF samples in UTM), rerun the map-level family, update the report, the
   open-issues doc and the fact sheet.

## What must not break

- KML and KMZ export keep styles: they get the features unchanged.
- Shapefile code is not touched (E1 dropped).
- UTM `.prj` files are byte-for-byte the same (the existing `PrjFileTest` checks the UTM text).
- GPX files with only points and single lines are unchanged.

## Decisions for you

1. **E4, reading back**: the map reads each track segment as a separate line, so a two-part road written as
   one track comes back as two features. Keep that (as DXF does), or read a track with several segments as one
   multi-line feature? The second changes how existing GPX files with several segments appear on the map.
2. **E2**: leave out attribute values that are not plain (recommended), or write them as their text? The text
   of a style object is just its class name.
