# IRI.Maptor.Core.Persistence

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.Persistence?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.Persistence/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

Persistence abstractions for the Maptor GIS stack. Defines the data-source interfaces and base types that concrete adapters (SQL Server, PostgreSQL, SQLite, personal GDB, web API) implement in the `IRI.Maptor.Infrastructure.*` packages, and ships ready-to-use in-memory and file-backed data sources.

## Installation

```bash
dotnet add package IRI.Maptor.Core.Persistence
```

## Features

- Core abstractions: `IDataSource`, `IVectorDataSource` (async feature queries by bounding box, geometry, or map scale), `IEditableVectorDataSource`, `IRasterDataSource`
- `IEditableVectorDataSource` is the one place that holds an editable layer's features and their state: `ChangesChanged` is raised after every tracked change (add, remove, update, undo, save, drop), so a map, an attribute table or a count follows the source instead of the caller; `Holds(feature)` tells whether a feature object is the source's own, and `GetOwnFeaturesAsync` swaps features that came from elsewhere (e.g. a search) for the source's own objects, matched by id. Implementers of the interface must add these three members. `Add(IReadOnlyCollection<Feature<Point>>)` adds several features in one pass with one `ChangesChanged`, as `UndoChanges` of a collection undoes them; implementers must add it too
- Base implementations: `BaseDataSource`, `VectorDataSource`, `RasterDataSource`
- Generated overlays: map grids (`MapGridDataSource`, `UtmGridDataSource`, `GeodeticGridDataSource`, `MgrsGridDataSource`), the day/night terminator with civil, nautical and astronomical twilight bands (`DayNightDataSource`), and satellites (`SatellitesDataSource`): every satellite's position and, for the selected one, its past and future ground track, the area that sees it and its imaging swath. `HitTest` finds the satellite under a click, in screen pixels; `LabelMode` names all satellites, only the selected one, or (Auto) all up to 50. `Region` draws the area (or point) passes are found for, and `HighlightedPass` draws the track flown during one pass in bold. For the time-based ones, set `Time` and redraw
- In-memory vector sources built on `MemoryDataSource`, with file-backed variants for GeoJSON, shapefile (`ShapefileDataSource`: schema and extent first, features on `LoadAsync`; concurrent `LoadAsync` calls share one running load), GPX, KML/KMZ, DXF and DWG (`DxfDataSource`, `DwgDataSource`; read only, edits stay in memory and the file is never written), TopoJSON, ESRI JSON, GML feature collections (`GmlDataSource`; edits stay in memory, there is no GML feature writer), GeoParquet (`GeoParquetDataSource`, WKB geometry columns; saves edits back in the file's CRS), and plain text/JSON lists
- `FeatureSetExporter.ExportAsync` (namespace `.Export`): projects a feature set to a target SRS and writes it in any export format: GeoParquet, SVG and EPS here (a picture in a `PictureStyle`: fill, stroke, stroke width, point radius), every other format through the `FeatureSet<Point>.Export` extension. Attributes are reduced to plain values first (`ExportAttributes.WithPlainValues`), except for KML/KMZ, which also write the features' style objects
- `FileGdbDataSource`: one feature class of an ESRI File Geodatabase (`*.gdb` folder), read-only. Lazy like the shapefile source (schema and extent first, features on `LoadAsync`, projected to Web Mercator); coded values and subtypes as their names; a fallback SRID for a feature class whose coordinate system cannot be read. `CreateAll` makes one per feature class and gives the reason for each that cannot be shown
- `ImportFormatDetector`: the format of a file (by extension, including `.gml`, `.parquet`/`.geoparquet` and `.grd`/`.asc`; JSON by content), a folder (`DetectFromFolder`: a file geodatabase), pasted text, or a drop (`ChooseDroppedPath`: the first item, a shapefile's companion files left out)
- Raster sources: image pyramids (plain and zipped) and online/offline Google-style tile sources
- Scale-dependent data sources that switch content by map scale (`MemoryScaleDependentDataSource`)
- `ConnectedFeatureSet` model and the `DataSourceType` enum of supported backends

## Usage

Load a GeoJSON file as an editable in-memory data source:

```csharp
using IRI.Maptor.Core.Persistence.DataSources;

var source = await GeoJsonDataSource.CreateFromFileAsync(
    "parcels.geojson", isLongitudeFirst: true, sourceSrid: 4326);

var featureSet = await source.GetAsFeatureSetAsync();
```

Show a feature class of a file geodatabase (the folder, then the feature class name):

```csharp
using IRI.Maptor.Core.Persistence.DataSources;

// fallbackSrid is used only when the geodatabase gives no usable coordinate system
var roads = new FileGdbDataSource(@"C:\data\City.gdb", "Roads", fallbackSrid: 32633);

await roads.LoadAsync();

var features = await roads.GetAsFeatureSetAsync();   // Web Mercator; roads.SkippedRowCount rows had no shape
```

Query any vector source through the shared abstraction:

```csharp
using IRI.Maptor.Core.Persistence.Abstractions;

async Task PrintCountAsync(IVectorDataSource source, BoundingBox extent)
{
    var features = await source.GetAsFeatureSetAsync(extent);
    Console.WriteLine(features.Features.Count);
}
```

## Dependencies

- `IRI.Maptor.Core.Common`, `IRI.Maptor.Core.Spatial`, `IRI.Maptor.Core.SpatialReferenceSystem`
- `IRI.Maptor.Core.Ogc`, `IRI.Maptor.Core.ShapefileFormat` (file-backed data sources), `IRI.Maptor.Core.FileGdb` (`FileGdbDataSource`), `IRI.Maptor.Core.GeoParquet` (`GeoParquetDataSource`, GeoParquet export)
- `IRI.Maptor.Core.Astronomy` (the Sun's position for `DayNightDataSource`) and `IRI.Maptor.Core.Satellite` (SGP4, tracks, footprints and swaths for `SatellitesDataSource`)

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.Persistence/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
