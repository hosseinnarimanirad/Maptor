# Rasters

**Elevation grid** writes a made-up Esri ASCII grid (a hill and a valley over the sample town, with a
corner of NoData) and adds it: the map draws it as a colour ramp from the lowest to the highest value,
shaded by a hillshade lit from the north-west, with NoData transparent. The picture is resampled into the
map's own CRS (Web Mercator), so a grid in UTM or in degrees lies where it should. The **Open** buttons
add your own files: an elevation grid (the import options dialog asks for its CRS, which the file does
not name), an MBTiles tile set, or a GeoTIFF or image with a world file.

PMTiles is not here yet: opening a `.pmtiles` file as a layer is planned on its own
(`docs/future-improvements/pmtiles-basemap.md`).

## What it shows

- `MapViewModelBase.AddElevationGrid(path, srid)`: an Esri ASCII grid as a `RasterLayer`
  (`GeoRasterFileDataSource.CreateFromElevationGridAsync`, `ElevationGridPicture`).
- The grid header as GDAL writes it: `NODATA_value` optional, `xllcenter`/`yllcenter`, `dx`/`dy`, numbers
  read the same whatever the Windows language.
- `AddMBTiles(owner)` and `AddWgs84Worldfile(owner)` for tile sets and georeferenced images.

## The essential code

```csharp
// the grid's CRS: an Esri ASCII grid does not name one
await presenter.AddElevationGrid("dem.asc", SridHelper.GeodeticWGS84);
```

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery -- --sample Rasters
```

or pick **Rasters** in the list. Source: [`RastersSample.xaml`](RastersSample.xaml),
[`RastersSample.xaml.cs`](RastersSample.xaml.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
