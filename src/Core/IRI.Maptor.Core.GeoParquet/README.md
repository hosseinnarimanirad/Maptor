# IRI.Maptor.Core.GeoParquet

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.GeoParquet?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.GeoParquet/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

Reads and writes [GeoParquet](https://geoparquet.org/) files (vector features in the columnar Parquet format) as
Maptor `Feature<Point>` lists and `FeatureSet<Point>`s. Built on [Parquet.Net](https://github.com/aloneguid/parquet-dotnet).

## Installation

```bash
dotnet add package IRI.Maptor.Core.GeoParquet
```

## Usage

```csharp
using IRI.Maptor.Core.GeoParquet;

var features = GeoParquetReader.ReadFeatures("parcels.parquet");        // IEnumerable<Feature<Point>>, streamed
var set      = GeoParquetReader.ReadFeatureSet("parcels.parquet");      // FeatureSet<Point>

await foreach (var feature in GeoParquetReader.ReadFeaturesAsync("parcels.parquet"))
    Console.WriteLine(feature.Attributes.Count);

await GeoParquetWriter.WriteFeaturesAsync("out.parquet", features, new GeoParquetOptions
{
    CompressionMethod = Parquet.CompressionMethod.Zstd,
});
```

`GeoParquetExtensions` adds the same calls as extension methods (`featureSet.WriteToGeoParquet(path)`,
`GeoParquetExtensions.ReadFromGeoParquet(path)`) and WKB helpers (`ToGeoParquetWkb`, `FromGeoParquetWkb`).

## What is read and written

- **Geometry**: one WKB geometry column (the file's primary column, or `GeoParquetOptions.GeometryColumnName`,
  default `geometry`). Z and M values are dropped on read. GeoArrow encodings (`point`, `polygon`, …) are refused with
  a `NotSupportedException`. Rows with an empty geometry are skipped.
- **Attributes**: every other column becomes an attribute of the feature.
- **CRS**: the reader takes the SRID from the column's `crs`: a PROJJSON object (its `id` or `ids`), or a string such as
  `"EPSG:32633"` or `"OGC:CRS84"`. A file that leaves `crs` out is WGS 84 (4326) by default
  (`GeoParquetOptions.DefaultSrid`). The writer leaves `crs` out for 4326, as the specification reads that as
  OGC:CRS84, writes PROJJSON with the EPSG code for other SRIDs Maptor can describe (`ProjJsonWriter` in `IRI.Maptor.Core.Spatial`), and the text `"EPSG:n"` otherwise.
- **Metadata**: the `geo` key (GeoParquet 1.1.0), with the geometry types and the bounding box when
  `IncludeGeometryTypes` / `IncludeBbox` are on (both default). A Parquet file without `geo` metadata is refused.
- The writer takes the SRID of the first feature for the whole file and refuses an empty feature list. Compression
  defaults to Snappy.

To show a GeoParquet file on a map, use `GeoParquetDataSource` in `IRI.Maptor.Core.Persistence`.

## Dependencies

- `IRI.Maptor.Core.Spatial`
- `Parquet.Net` 5.x

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.GeoParquet/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
