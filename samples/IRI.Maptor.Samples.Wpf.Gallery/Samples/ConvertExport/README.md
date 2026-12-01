# Convert and export

Three made-up layers (towns, roads, parks) are on the map. Pick a layer, a format and a CRS, and press
**Export**: the layer is written with `FeatureSetExporter`, the call behind the layer export tab, and the
panel says how big the file is and what the format could not carry. **Add it back** adds the written file
to the map beside the original, through the same command as "Add data", so you can compare them.

![Convert and export](screenshot.png)

## What it shows

- `FeatureSetExporter.ExportAsync(featureSet, path, kind, targetSrs, isLongitudeFirst, style)`: one call
  for every export format: shapefile, GeoJSON, TopoJSON, Esri JSON, KML, KMZ, DXF, GeoParquet, SVG and EPS.
- `PictureStyleFactory.FromSymbology(layer.GetMainOrDefaultSymbology())`: SVG and EPS draw the layer in its
  own fill, line colour and width.
- What each format keeps: the CRS (GeoParquet writes it as PROJJSON; GeoJSON and KML are WGS 84 by
  definition), the attributes (DXF has none), multi-part features (DXF splits them).

## The essential code

```csharp
await FeatureSetExporter.ExportAsync(
    featureSet,                       // in any CRS: it is projected to the target
    "parks.parquet",
    DataSourceKind.GeoParquet,
    SrsBase.Create(32639)!,
    style: PictureStyleFactory.FromSymbology(layer.GetMainOrDefaultSymbology()));
```

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery -- --sample ConvertExport
```

or pick **Convert and export** in the list. Source: [`ConvertExportSample.xaml`](ConvertExportSample.xaml),
[`ConvertExportSample.xaml.cs`](ConvertExportSample.xaml.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
