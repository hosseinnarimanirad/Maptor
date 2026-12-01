# Open a file

The sample writes a small made-up town (towns, roads, parks and an elevation grid) in every format the
map can add, in a temp folder, because the gallery ships no data files. Pick a format and press **Add**:
the files go through the same commands an application's "Add data" button uses, and the panel on the
right lists what each new layer holds: the format, the number of features, the geometry types, the CRS
and the fields. **Open file…** does the same for any file of yours, and a file dropped on the map takes
the same path.

![Open a file](screenshot.png)

## What it shows

- `MapViewModelBase.AddDataFromFile(path, owner)`: the format comes from the file (the extension, and
  the content for JSON). Files that name their CRS (shapefile with a `.prj`, KML, KMZ, GPX, GeoPackage,
  GeoParquet, GML with an `srsName`) go straight in; for the others the import options dialog asks.
- `ImportFormatDetector.CanAddWithoutOptions(kind, path)` and `MapViewModelBase.AddData(options, owner)`:
  how a page that already knows the CRS skips the dialog.
- The formats: shapefile, GeoJSON, TopoJSON, Esri JSON, KML, KMZ, DXF, GeoParquet, GML, GPX, CSV, and
  an Esri ASCII elevation grid, shown as a shaded picture.

## The essential code

```csharp
// one command for every format; the import options dialog opens when the file does not name its CRS
await presenter.AddDataFromFile(path, owner);

// or, with the answers already known
await presenter.AddData(
    new ImportOptionsDialogResult(DataSourceKind.Csv, path, null, 4326, IsLongitudeFirst: true,
                                  UseFirstLineAsHeader: true, GeometryType.Point),
    owner);
```

## How to run

```bash
dotnet run --project samples/IRI.Maptor.Samples.Wpf.Gallery -- --sample OpenFile
```

or pick **Open a file** in the list. Source: [`OpenFileSample.xaml`](OpenFileSample.xaml),
[`OpenFileSample.xaml.cs`](OpenFileSample.xaml.cs), and the sample data in
[`../FormatData`](../FormatData/SampleTownFiles.cs).

---
[Back to the gallery](../../README.md) · [Samples index](../../../README.md)
