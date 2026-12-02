# IRI.Maptor.Presentation

The **Presentation** tier is Maptor's presentation layer for building desktop GIS applications on WPF. It provides the interactive **`MapViewer`** control, MVVM infrastructure, layer and symbology types, tile-service providers, and a localization system with right-to-left language support. `IRI.Maptor.Presentation.Wpf` and `IRI.Maptor.Presentation.Core` are published to [NuGet](https://www.nuget.org/packages?q=IRI.Maptor); `IranRepo`, `Maui` and `Blazor` are not packaged.

## Projects

| Project | NuGet | Target | Description |
|---------|-------|--------|-------------|
| [IRI.Maptor.Presentation.Wpf](IRI.Maptor.Presentation.Wpf/README.md) | [![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Presentation.Wpf.svg?style=flat-square)](https://www.nuget.org/packages/IRI.Maptor.Presentation.Wpf) | net8.0-windows | The WPF map UI library: hosts the central `MapViewer` control, MVVM building blocks (view-model base classes, commands), layer types (feature, raster, grid, group), cartographic rendering and symbology, tile-service providers (Google, Bing, OSM, and more), map markers, converters/behaviors, and Excel/Word export helpers. |
| [IRI.Maptor.Presentation.Core](IRI.Maptor.Presentation.Core/README.md) | [![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Presentation.Core.svg?style=flat-square)](https://www.nuget.org/packages/IRI.Maptor.Presentation.Core) | net8.0 | UI-framework-independent core shared by the presentation stack: tile-service URL factories, layer and data models, helpers, and the localization resource store (English base plus 14 additional cultures, including right-to-left Persian and Arabic). |
| [IRI.Maptor.Presentation.IranRepo](IRI.Maptor.Presentation.IranRepo/) | not published | net8.0-windows | Iran-specific data repositories and layer management for Iranian basemaps and datasets. |
| [IRI.Maptor.Presentation.Maui](IRI.Maptor.Presentation.Maui/) | not published | net8.0-android / ios / windows | .NET MAUI map: a tile-basemap `MapViewer` (or no basemap, `MauiBaseMap.None`; tiles optionally through a tile proxy, `TileProxyUrl`), GeoJSON and MBTiles layers, a legend and layer sidebar, `MapMeasureTool` (geodesic length, area and perimeter from tapped vertices, with undo) and `MapLayerSld.TryApply` (applies a single-rule SLD style to a layer; categorized styles are refused). |
| [IRI.Maptor.Presentation.Blazor](IRI.Maptor.Presentation.Blazor/) | not published | net8.0 | Blazor WebAssembly map components (early): `MapCanvas` (a pannable/zoomable tile basemap with vector layers, feature hit-testing and highlight on an HTML canvas), a layer table of contents (`LayerTocPanel`) and an attribute table (`FeatureTabControl`). |

## Notes

- `IRI.Maptor.Presentation.Wpf` depends on the [Core tier libraries](../Core/README.md) and the [Infrastructure tier adapters](../Infrastructure/README.md); data sources registered through the persistence abstractions appear as map layers.
- Localization resources live in `IRI.Maptor.Presentation.Core`; the UI binds resource keys dynamically, so the interface language can be switched at runtime.
- For runnable examples of the `MapViewer`, see the sample applications in the repository's `samples/` folder.

---

[Back to the solution README](../../README.md)
