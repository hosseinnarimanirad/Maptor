# Hosting PMTiles on IIS

How to serve `.pmtiles` archives from IIS so a Maptor map can read them over the local network: as the base map
(`PmTilesTileMapProvider` with an http(s) address, or the local network mode with the PMTiles layout) or for any
other PMTiles client. IIS's static file handler already answers range requests; it only has to be told the
file type.

## Prerequisites

- IIS with the **Static Content** role service.
- The archives, one per base map. For the local network mode the layout is
  `{site folder}/{provider}/{map}.pmtiles`, the same two names as the folder of tiles it replaces (for example
  `GOOGLE/RoadMap.pmtiles`: the English names of the provider and the map type).

## 1. Add the file type

IIS serves no file whose extension it does not know: without this step it answers **404.3**. In the site's (or
the folder's) `web.config`:

```xml
<configuration>
  <system.webServer>
    <staticContent>
      <remove fileExtension=".pmtiles" />
      <mimeMap fileExtension=".pmtiles" mimeType="application/octet-stream" />
    </staticContent>
  </system.webServer>
</configuration>
```

The same can be set in IIS Manager: the site › **MIME Types** › **Add…**, extension `.pmtiles`, type
`application/octet-stream`.

Leave compression off for `.pmtiles` (IIS does not compress `application/octet-stream` unless told to). A
compressed answer cannot be cut into byte ranges, and the tiles inside an archive are compressed already.

## 2. Check that a range request returns 206

From a client computer (Windows 10 and later ship `curl.exe`):

```powershell
curl.exe -s -D - -o NUL -H "Range: bytes=0-126" http://maps-server/basemaps/GOOGLE/RoadMap.pmtiles
```

The answer must start with `HTTP/1.1 206 Partial Content` and carry:

- `Content-Range: bytes 0-126/<file size>`
- `ETag: "…"`: a strong ETag (no `W/` in front), which IIS sends for static files. Maptor uses it to notice
  a replaced file.

| Answer | Meaning |
|---|---|
| 206 with `Content-Range` | Ready. |
| 404.3 | The file type is missing (step 1). |
| 404 | Wrong folder or name; the names are case-insensitive on IIS but must match the layout. |
| 200 with the whole file | Something in front of IIS (a proxy or a filter) drops the `Range` header; Maptor refuses such a server. |

Over https the client must trust the server's certificate through the Windows certificate store, as a browser
does.

## 3. Replace a file safely

An archive's directories point into the rest of the file, so a client must never read half of an old file and
half of a new one.

1. Copy the new archive next to the old one under a temporary name, for example `RoadMap.pmtiles.new`
   (IIS does not serve that extension).
2. Rename it over the old one in one step:

   ```powershell
   Move-Item RoadMap.pmtiles.new RoadMap.pmtiles -Force
   ```

The new file has a new ETag. A Maptor map that still has the old file open gets **412** on its next request,
opens the new archive from the start and draws on without a restart. Do not copy the new file straight over the
old name: while the copy runs, clients would read a file that is only partly there.

If the rename fails because the file is in use, IIS is still sending it to someone; try again a moment later.

---
[Back to PMTiles](README.md)
