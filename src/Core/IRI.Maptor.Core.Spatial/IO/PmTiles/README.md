# PMTiles

The `PmTilesReader` and `PmTilesWriter` classes provide PMTiles v3 archive support for both vector and raster tiles.
The implementation targets `netstandard2.1`. An archive is one file read with byte ranges, so it can be served by
any web server that answers range requests, or read straight from a disk or a network share.

A PMTiles file suits a finished tile set; tiles that keep arriving, such as a cache filled while browsing,
belong in a folder or an MBTiles file:

![A folder of tiles or one PMTiles file](../../images/pmtiles-vs-tile-folder.png)

## Supported capabilities

| Capability | Supported |
|---|---|
| Read | Yes — `PmTilesReader` (`GetTileAsync`, `GetTileByIdAsync`, `GetMetadataJsonAsync`) |
| Write | Yes — `PmTilesWriter` (`AddTile`, `WriteAsync`, `BuildAsync`) |
| Byte sources | `FilePmTilesRangeReader` (a file or share), `HttpPmTilesRangeReader` (http/https range requests), `InMemoryPmTilesRangeReader` |
| Gzip / Brotli compression | Yes |
| Zstandard compression | No — throws `NotSupportedException` |
| Leaf directories | Yes — the writer adds them when the root directory would pass the 16 KB limit |

## Features

- Parse and emit the 127-byte PMTiles header (`PmTilesHeader`).
- Decode/encode directory entries with run-length support (`PmTilesDirectory`).
- Read from any random-access byte source through `IPmTilesStreamSource`; the three readers above implement it.
- Build archives from a set of tiles with optional automatic Gzip/Brotli compression.
- Store and retrieve TileJSON metadata (compressed via the archive's internal compression).
- Automatic Hilbert curve conversions between `(z, x, y)` and PMTiles tile identifiers (`PmTilesHilbert`).

## Usage

```csharp
// Write
var writer = new PmTilesWriter();
writer.AddTile(0, 0, 0, tileBytes);

await using var stream = File.Create("sample.pmtiles");
await writer.WriteAsync(stream, new PmTilesWriterOptions
{
    TileType = PmTilesTileType.RasterPng,
    InternalCompression = PmTilesCompression.Gzip,
    TileCompression = PmTilesCompression.None,
    MetadataJson = "{\"name\":\"sample\"}",
});

// Read a file (or a file on a share)
await using var reader = new PmTilesReader(new FilePmTilesRangeReader("sample.pmtiles"));
await reader.InitializeAsync();

var tile = await reader.GetTileAsync(zoom: 0, x: 0, y: 0);   // null when the archive has no such tile
byte[]? bytes = tile?.Content.ToArray();

// Read from a web server: the client is not disposed with the reader
await using var remote = new PmTilesReader(new HttpPmTilesRangeReader(httpClient, new Uri("https://maps.example/world.pmtiles")));
```

`x` is the column and `y` the row counted from the top (XYZ), as in web map tile addresses.

### Several threads at once

One `PmTilesReader` may serve many tile requests at the same time. The header and root directory are read once,
by the first request; a leaf directory is read once and kept, however many requests need it. A failed or cancelled
first read is not kept, so the next request tries again. `FilePmTilesRangeReader` serialises its reads of the one
open file; `HttpPmTilesRangeReader` sends each read as its own request.

### When the file is replaced

`HttpPmTilesRangeReader` remembers the file's ETag from the first answer and sends it with every later request
(`If-Match`). When the file on the server has been replaced, the server answers 412 and the reader throws
`PmTilesSourceChangedException`: the caller then opens the archive again from the start, because the new file's
directories are at other places. Only a strong ETag is used; a server that sends a weak one (`W/"…"`) or none gets
no such check, and a swap there can give mixed tiles until the archive is opened again.

A server that ignores the `Range` header and answers 200 with the whole file is refused with
`NotSupportedException`, rather than downloading the whole archive for every tile.

`FilePmTilesRangeReader` keeps its file open with read, write and delete sharing, so the file can be replaced while
it is in use. The reader goes on reading the file it opened; it does not notice the replacement.

## On the map

The WPF map uses these readers in `IRI.Maptor.Presentation.Core` and `IRI.Maptor.Presentation.Wpf`:

- `PmTilesTileMapProvider`: a base map from one archive, a file path or an http(s) address. It reopens the
  archive when the server's file was replaced.
- The local network base map mode can read one archive per base map, `{server}/{provider}/{map}.pmtiles`, instead
  of a folder of tiles (`LocalNetworkTileLayout.PmTiles`).
- `PmTilesDataSource` with `MapViewModelBase.AddPmTiles`: a `.pmtiles` file as a raster layer, also through "add
  data from file" and in project files.

Only archives of pictures are shown (PNG, JPEG, WebP; WebP needs the Windows WebP codec). An archive of vector
tiles is refused as a layer and stays blank as a base map. Hosting an archive on IIS: [HOSTING.md](HOSTING.md).
The gallery's **Files › PMTiles base map** page shows it with a generated archive.

## Limitations

- Zstandard compression is not implemented; `PmTilesCompression.Zstandard` throws `NotSupportedException`.
- The writer keeps every tile in memory until `WriteAsync`, so it suits tile sets that fit in RAM (and an archive under 2 GB). For a large basemap, build the archive with the `pmtiles` command-line tool.
- The writer uses one level of leaf directories, which the specification recommends: the header and root directory stay within the first 16 KB.
- The writer stores tiles sequentially without deduplication (every entry has run length 1).
- The map does not show vector archives, and does not stretch the last zoom level's tiles past the archive's highest zoom (no over-zoom) on a base map.

---
[Back to IRI.Maptor.Core.Spatial](../../README.md)
