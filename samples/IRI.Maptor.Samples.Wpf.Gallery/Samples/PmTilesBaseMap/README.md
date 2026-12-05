# PMTiles base map

A PMTiles archive as the base map. On load the page writes a made-up raster archive (every tile of zoom
levels 0 to 4 as a coloured square with its `z/x/y` written on it, 341 tiles, no real data) and shows it
**from the file**. **From http://localhost** serves the same file from a small web server on this
computer that answers range requests the way IIS does, so the map reads it as it would from a LAN
server. **Swap the server's file** replaces the file on that server with one of other colours: the map's
next request is refused (the file's ETag changed), the archive is read again from the start, and the
new tiles are shown without restarting. **Open .pmtiles…** shows a raster archive of your own.

Past zoom level 4 the made-up archive has no tiles, so the map stays blank there: a missing tile is not an
error.

## What it shows

- `PmTilesTileMapProvider` (`Presentation.Core/TileServices`): a base map whose tiles come from one PMTiles
  archive, a file path or an http(s) address. It gives the tile bytes itself (`TileMapProvider.TileSource`),
  so it has no tile address, skips the disk cache and does not need the internet.
- `PmTilesTileSource`: reads tiles through `PmTilesReader` with `FilePmTilesRangeReader` or
  `HttpPmTilesRangeReader`; when the server's file was replaced it reopens the archive once.
- `PmTilesWriter`: the archive written in code.

## The essential code

```csharp
var provider = new PmTilesTileMapProvider("PMTiles", "World", @"\\server\maps\world.pmtiles");
// or: new PmTilesTileMapProvider("PMTiles", "World", "http://maps.local/world.pmtiles");

presenter.MapProviders = [.. presenter.MapProviders, provider];
presenter.SelectedMapProvider = provider;
```

Raster archives only (PNG, JPEG, WebP; WebP needs the Windows WebP codec). A vector archive's tiles are not
pictures: they stay blank, and the log says so once.

Serving an archive from IIS (file type, a range check, replacing a file):
[HOSTING.md](../../../../src/Core/IRI.Maptor.Core.Spatial/IO/PmTiles/HOSTING.md).

## How to run

Run the gallery and pick **Files › PMTiles base map**.
