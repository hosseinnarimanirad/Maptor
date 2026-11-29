# Spatial formats

The 26 spatial formats Maptor reads or writes fall into five families, and each family
solves a different problem: comparing a tile archive with a shapefile says little, so the images
below compare the families first and then the formats within each family. Every cell describes what
the format's specification allows; where Maptor reads or writes less than that, the
[fact sheet](fact-sheet.md) says so.

![The five families of spatial formats compared](images/formats-summary.png)

## Vector files

Shapefile, GeoJSON, TopoJSON, KML/KMZ, GPX, GML, DXF, Esri JSON, GeoParquet, CSV, SVG and EPS.

![Vector file formats compared](images/formats-vector.png)

## Containers

GeoPackage, File Geodatabase and Personal Geodatabase.

![Container formats compared](images/formats-containers.png)

## Tiles

MBTiles, PMTiles, Mapbox Vector Tiles and Cesium terrain.

![Tile formats compared](images/formats-tiles.png)

For basemaps, a folder of `z/x/y` images and one PMTiles file are the two common ways to store the
same tiles; which one fits depends on whether the tile set is finished or keeps growing:

![A folder of tiles or one PMTiles file](../../src/Core/IRI.Maptor.Core.Spatial/images/pmtiles-vs-tile-folder.png)

## Raster and grid

GeoTIFF, GRD (Esri ASCII grid), world files and PRJ files.

![Raster and grid formats compared](images/formats-raster.png)

## Geometry encodings

WKT, WKB/EWKB and the SQL Server binary format.

![Geometry encodings compared](images/formats-encodings.png)

The images follow the [fact sheet](fact-sheet.md); when a fact changes, update the fact sheet and the
image together.

---
[Back to the Maptor README](../../README.md)
