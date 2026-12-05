# IRI.Maptor.Presentation.Core

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Presentation.Core?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Presentation.Core/)
[![Target](https://img.shields.io/badge/net8.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)

The UI-framework-independent part of the Maptor presentation stack. It holds what a map application needs
whatever it draws with: base-map tile providers and their URLs, the shared localization store, map settings,
the `.mtproj` project file model, a map clock and a few observable models. It references no WPF or MAUI
assembly, so [IRI.Maptor.Presentation.Wpf](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Presentation/IRI.Maptor.Presentation.Wpf/README.md)
and the MAUI and Blazor map projects all build on it.

## Installation

```bash
dotnet add package IRI.Maptor.Presentation.Core
```

## Features

- **Tile services** (`IRI.Maptor.Presentation.Core.TileServices`): `TileMapProviderFactory` with ready-made
  base maps (OpenStreetMap, OpenTopoMap, Carto light/dark, Bing, Google, Mapy, Waze, Mapbox and others,
  `GetAll()` / `GetDefault()`), `TileMapProvider` (name, thumbnail, URL function), `TileMapWebUrlFactory`
  (XYZ URL templates with server rotation, Bing quadkeys) and URL strategies for the web, a local network
  tile server or a tile proxy. `PmTilesTileMapProvider` makes a base map of one PMTiles archive (a file or an
  http(s) address), and the local network mode can read one archive per base map instead of a folder of tiles
  (`LocalNetworkTileLayout`); see the
  [PMTiles README](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/PmTiles/README.md).
- **Localization** (`IRI.Maptor.Presentation.Core.Localization`): `LocalizationManager.Instance`, the
  resource store of every Maptor UI text in English plus 14 cultures (Persian, Arabic, Urdu, Kurdish,
  Armenian, Azerbaijani, Turkish, French, Italian, Spanish, Portuguese, Russian, Hindi and simplified
  Chinese). Switching the culture raises `LanguageChanged` and refreshes every binding to the indexer, and
  `IsRightToLeft` / `CurrentFlowDirection` follow the language. An application adds its own texts with
  `RegisterResourceManager`; its keys are looked up before Maptor's.
- **Project files** (`Models.Project`): `MapProject` (extent, base map, imported layers, drawings, layer
  overrides, snapping exclusions) and `MapProjectFile.Load` / `Save` for the JSON `.mtproj` format.
- **Map clock** (`Models.MapClock`): the time a map shows, live, set by hand or played at a speed. Ticks are
  coalesced and raised on the creating thread; time-based layers such as the day/night and satellite layers
  redraw from it.
- **Settings**: `MapSettings`, `GeneralSettings`, `BaseMapSettings` and `ProxySettings` with their interfaces,
  plus observable `*SettingsModel` versions for settings pages.
- **Models and helpers**: `Notifier` (an `INotifyPropertyChanged` base), `ILayer` / `BaseLayer`,
  `SpatialReferenceItems` (WGS 84, DMS, UTM, Web Mercator and other display systems for coordinate panels),
  `ScaleModel`, `DegreeMinuteSecondModel`, `MapTextStyle`, enums such as `BaseMapType`, `DrawMode` and
  `RenderMode`, and small security contracts (`IUserRepository<TUser>`, `IChangePassword`, …).
- Base-map thumbnails are embedded in the assembly (`Assets/Images/BaseMaps`).

## Usage

```csharp
using System.Globalization;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models.Project;
using IRI.Maptor.Presentation.Core.TileServices;

// base maps for a picker
foreach (var provider in TileMapProviderFactory.GetDefault())
    Console.WriteLine(provider.FullName);              // e.g. "OPENSTREETMAP-Street"

// switch the UI language; bindings to LocalizationManager.Instance[key] update
LocalizationManager.Instance.SetCulture(CultureInfo.GetCultureInfo("fr-FR"));
Console.WriteLine(LocalizationManager.Instance.IsRightToLeft);   // False

// read and write a map project
var project = MapProjectFile.Load("survey.mtproj");
if (project is not null)
{
    project.Name = "Survey, spring";
    MapProjectFile.Save("survey.mtproj", project);
}
```

## Dependencies

- `IRI.Maptor.Core.Common`, `IRI.Maptor.Core.Spatial`, `IRI.Maptor.Core.SpatialReferenceSystem`,
  `IRI.Maptor.Core.Persistence`

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Presentation.Core/) ·
[Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) ·
[Back to IRI.Maptor.Presentation](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Presentation/README.md)
