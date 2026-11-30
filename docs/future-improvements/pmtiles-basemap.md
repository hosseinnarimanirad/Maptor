# PMTiles base map

Status: plan, nothing built (2026-11-29).

## Goal

Show a raster PMTiles archive on the WPF map, both as a base map and as an ordinary layer:

- **Offline LAN**: one `.pmtiles` file per base map on an IIS server; every client reads it with HTTP
  range requests. This replaces a folder of `z/x/y` images: one file to copy, and an update is
  "build a new file and swap it in".
- **Local file**: a `.pmtiles` file on disk (or a network share) used as a base map, or opened like
  an MBTiles file.

See `src/Core/IRI.Maptor.Core.Spatial/images/pmtiles-vs-tile-folder.png` for when PMTiles is the
right choice.

## What exists today

| Piece | Where | State |
|---|---|---|
| `PmTilesReader` | Core.Spatial `IO/PmTiles` | Works, but not safe for concurrent calls: `InitializeAsync` can run twice, and `leafCache` is a plain `Dictionary`. |
| `IPmTilesStreamSource` | same | The reader's input. No implementation ships (only one in the tests). |
| `IPmTilesRangeReader`, `FilePmTilesRangeReader`, `InMemoryPmTilesRangeReader` | same | Not used by the reader. The file reader shares one `FileStream` between calls (`Seek` then `Read`), so concurrent reads would mix up positions. |
| `TileServiceLayer` | Presentation.Wpf `Layers` | The base map layer. Gets a URL from `TileMapProvider.GetUrl`, downloads it, optionally caches it on disk. `MapViewer` fetches the tiles of a view **in parallel**. |
| `TileMapProvider` + `TileServiceUrlStrategy_*` | Presentation.Core `TileServices` | Internet, LocalNetwork (`{base}/{provider}/{mapType}/{z}/...png` on a web server) and ProxyApp modes. Every mode produces a URL. |
| `MbTilesDataSource` + `RasterLayer` + `AddMBTiles` | Infrastructure.Sqlite, Presentation.Wpf | The model for opening a tile file as a layer (raster) or as a group of vector layers (MVT). |

## Design

The base map keeps one layer type (`TileServiceLayer`), one gallery and one opacity setting. The
only new idea is that a provider can **return tile bytes itself** instead of a URL:

```
TileMapProvider
  ├─ GetUrl(tile)                  (as today: Internet, LocalNetwork, ProxyApp)
  └─ TileSource : ITileByteSource? (new; set for PMTiles providers)
        └─ PmTilesTileSource  →  PmTilesReader  →  FilePmTilesRangeReader | HttpPmTilesRangeReader
```

`TileServiceLayer.DownloadTileAsync` asks `TileSource` when it is set, and otherwise downloads the URL
as it does now. PMTiles providers do not count as "needs internet" and do not use the disk cache:
a local or LAN archive is already as fast as the cache.

Class jobs:

| Class | One job | New or reused |
|---|---|---|
| `FilePmTilesRangeReader` | Read byte ranges of a local file, safely from many threads | Reused; made thread-safe; also implements `IPmTilesStreamSource` |
| `HttpPmTilesRangeReader` | Read byte ranges over HTTP (`Range` header), detect a swapped file (ETag) | New, Core.Spatial (netstandard2.1 has `HttpClient`) |
| `PmTilesReader` | Find and return a tile | Reused; made safe for concurrent calls |
| `PmTilesTileSource` | Turn a `TileInfo` into tile bytes from one archive, reopening the archive when the file was swapped | New, Presentation.Core |
| `TileMapProvider` | Describe one base map | Extended with `TileSource` and a `CreatePmTiles(...)` factory |
| `TileServiceLayer` | Fetch and draw base map tiles | Extended: bytes from `TileSource` when set |
| `PmTilesDataSource` | A PMTiles archive as a `RasterDataSource` (layer, not base map) | New, Core.Persistence or Presentation.Wpf (decided in step 4) |

## Steps

Each step builds and is checked on its own.

### Step 1: byte sources and a thread-safe reader (Core.Spatial)

- `FilePmTilesRangeReader`: serialise `Seek` + `Read` with a `SemaphoreSlim` (netstandard2.1 has no
  `RandomAccess`), and implement `IPmTilesStreamSource` so the reader can use it directly. Same for
  `InMemoryPmTilesRangeReader`.
- `HttpPmTilesRangeReader(HttpClient, Uri)`: sends `Range: bytes=a-b`; requires `206 Partial Content`
  (a `200` means the server ignored the range: fail with a clear message instead of downloading the
  whole file); remembers the first ETag and sends it as `If-Match`, so a file swapped on the server
  gives `412`, raised as `PmTilesSourceChangedException`.
- `PmTilesReader`: initialise once (a cached `Task`), `ConcurrentDictionary` for leaf directories.
- Tests: many parallel `GetTileAsync` calls on a file archive with leaf directories; HTTP via a fake
  `HttpMessageHandler` (206 works, 200 fails, ETag change raises the exception).

### Step 2: PMTiles providers on the base map (Presentation.Core + Wpf)

- `ITileByteSource` and `PmTilesTileSource` (path or URL). On `PmTilesSourceChangedException` it
  opens the archive again once and retries, so a swapped file is picked up without restarting.
- `TileMapProvider.TileSource` and `TileMapProviderFactory.CreatePmTiles(type, provider, mapType, pathOrUrl)`.
- `TileServiceLayer`: bytes from `TileSource` when set; no disk cache; `IsOffline` does not hide it.
- Missing tiles stay blank (as now). A tile type the WPF decoder can't read (WebP without the Windows
  WebP codec) is logged once per archive, not once per tile.
- Check: a gallery sample page with a small generated archive (no real data), file and
  `http://localhost` versions.

### Step 3: LAN mode can use PMTiles archives (settings)

- Base map settings get a choice for the LAN layout: **folder** (today's `{base}/{provider}/{mapType}/...`)
  or **PMTiles** (`{base}/{provider}/{mapType}.pmtiles`). In PMTiles mode, `ChangeMode` gives each
  provider a `PmTilesTileSource` instead of a URL strategy.
- Settings UI: one new option next to the LAN address. New resource keys in all 15 culture files.

### Step 4: open a .pmtiles file as a layer

- `DataSourceKind.PMTiles`, `PmTilesDataSource : RasterDataSource`, a `RasterLayer` branch,
  `AddPmTiles` beside `AddMBTiles`, the ribbon/unified-import entry, and project save/load
  (`MapProjectService`).
- Raster archives only; a vector (MVT) archive gets a clear "not supported yet" message.

### Step 5: documentation

- PmTiles README: the shipped sources, thread safety, the swap behaviour.
- An IIS how-to: add the `.pmtiles` MIME type (`application/octet-stream`; without it IIS answers
  404.3), check that a range request returns 206, how to swap a file safely.
- Fact sheet and format images: Maptor shows PMTiles on the map.

## Not in this plan

- **Vector PMTiles** on the map. Possible later by letting `MbTilesVectorDataSource` take any tile-byte
  source instead of only MBTiles.
- **Over-zoom** (scaling the last level's tiles beyond the archive's max zoom).
- **MAUI**: the reader and sources from step 1 are netstandard2.1, so the mobile map can reuse them later.
- **Zstandard** compression (still throws `NotSupportedException`; build archives with gzip).
