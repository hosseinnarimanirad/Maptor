# IRI.Maptor.Core.Spatial

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.Spatial?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.Spatial/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

The core spatial engine of the Maptor stack. Provides the `Geometry<T>` model, spatial analysis algorithms, spatial indexes, and a wide range of geospatial format I/O — all UI-free and netstandard2.1-compatible.

## Installation

```bash
dotnet add package IRI.Maptor.Core.Spatial
```

## Features

- OGC geometry model via `Geometry<T>`: point, linestring, polygon, their multi-variants, and geometry collections, with WKT/WKB round-trip (`FromWkt`, `FromWkb`) and conversion between point types (`ConvertFrom`)
- Feature model: `Feature<T>` and `FeatureSet<T>` with fields and change tracking
- Spatial analysis: Delaunay triangulation, Voronoi diagrams, convex hull, area statistics, topology helpers, and shape characteristics metrics
- Line and polygon relations in metres: measured lines, line coverage, segment crossings, nearest line, position clustering, polygon area/overlap/difference/union, enclosed gaps, and shared boundaries between polygons (`PolygonAdjacency`)
- Points-on-lines topology (`PointLineTopologyBuilder<T>`): which points stand on which lines, in order along each line, with data issues by severity
- Snapping and drawing aids for map editing: snap to line ends, vertices, intersections, midpoints and edges (`SnapIndex<T>`, `SnapEngine`), guides (extension, perpendicular, parallel, angle steps) and typed lengths/angles on Web Mercator; `LineTrimExtend` carries a line's end straight on to the first edge it meets, or cuts a line back to an edge it crosses; `LineSplit` cuts a line in two at a vertex or at a place on a segment; `WebMercatorLinePosition` gives the point at a ground distance along a line `LineMerge` joins lines whose ends are at exactly the same place (turning one round where needed; never through a junction of three) and leaves the rest as parts. `PolygonCut` cuts a polygon or multipolygon with a line into the areas the line closes off (holes kept or opened); `LineReshape` and `PolygonReshape` give a line or a ring a new stretch between two places on it (a polygon keeps its bigger side). `EdgeTrace` joins edges into one network (shared vertices, crossings, ends on another edge, within a tolerance) and gives the shortest way along it between two points on edges, or the other way round (trace while drawing).
- Offset with sharp corners (`ShapeOffset`): `Line` gives the line parallel to a line on one side (through `Geometry<T>.OffsetCurve` with mitre joins; several pieces when a tight bend leaves gaps), `Polygon` grows or shrinks one polygon, its holes the other way, and returns null when the polygon has no room for the distance. Flat coordinates, distance in coordinate units.
- Move and rotate (`ShapeTransform`): `Move` shifts a geometry by dx, dy and `Rotate` turns it (or one point) round a pivot by degrees, clockwise positive, in the plain coordinates it is given.
- A polygon made to fit the one beside it (`PolygonAlign.To(polygon, reference, …)`): what it shares with the reference is cut out of it and space closed in by the two is added to it; open space (an alley) is left alone, the reference is never changed, and a polygon that would vanish or come apart is refused (`PolygonAlignOutcome`). The result names what was lost and gained, for a preview.
- Local metric frame (`LocalMetricFrame`): short distances in metres around one place, for geodetic or projected data
- Line simplification: Ramer-Douglas-Peucker, Visvalingam-Whyatt, Li-Openshaw (vector and raster modes) and other point-reduction methods, plus simplification quality metrics
- Digital terrain modeling: regular (grid) and irregular (TIN) DTMs
- Spatial interpolation: inverse distance weighting (IDW)
- Space-filling curves: Hilbert and Z-order (Morton) point ordering
- Spatial indexes: k-d tree (plain and balanced), R-tree, space-filling-curve R-tree, and a uniform box grid (`BoxGrid<TItem>`)
- Map sheet/tile indexes for geodetic and UTM grids
- Cartographic map grids: a geographic graticule, a UTM grid cut at its zone seams, or a grid of any projection — drawn as polylines in two weights, with edge values, at an interval chosen from the view
- Importing rows into a layer (`Importing`): `FeatureImportConverter` turns a source row into the layer's fields by a column mapping (types, required fields, allowed values, text length) and its shape into WGS84; `LayerImportFields` takes the fields from a layer's `Field` list (leaving out the id and fields that cannot be written), `ImportFieldMatcher` proposes a source column for each field (name, then alias), and `LayerImportRun` turns the rows into `ImportCandidate`s: converted, the shape checked and repaired where it can be (`GeometryValidator`), and projected to the layer's coordinate system. A candidate says what blocks it or warns about it and gives the feature to add
- Format I/O (see table below)

## Format I/O

| Format | Read | Write | Notes |
|---|---|---|---|
| GeoJSON | Yes | Yes | Geometries, features, feature sets |
| WKT / WKB (OGC SFA) | Yes | Yes | |
| TopoJSON | Yes | Yes | Topology encoding and quantization |
| DXF | Yes | Yes | AutoCAD interchange with styling |
| DWG | Yes | No | AutoCAD drawings 2004, 2010, 2013 and 2018; same result as DXF |
| SVG | Yes | Yes | |
| EPS | Yes | Yes | |
| GPX | Yes | Yes | Waypoints, routes, tracks |
| PMTiles | Yes | Yes | Serverless tile archive (v3) |
| SQL Server native binary | Yes | Yes | MS-SSCLRT spatial binary |
| Vector tiles (MVT) | Yes | No | |
| Cesium terrain | Yes | No | `quantized-mesh-1.0` and `heightmap-1.0`; writing not implemented |
| GeoTIFF | Yes | No | Georeferenced raster; reads 32-bit float, uncompressed, one band. A low-level `TiffWriter` exists, but its files are not readable by GDAL or by the reader |
| GRD | Yes | Yes | Esri ASCII grid (`GRDFileFormat`); `ElevationGridPicture` renders it as a shaded Web Mercator picture |
| ESRI JSON | Yes | Yes | ArcGIS REST JSON geometries and feature sets |
| PRJ | Yes | Yes | ESRI projection WKT (`EsriPrjFile`) |
| World file | Yes | No | Image georeferencing (`Worldfile`) |
| PROJJSON | No | Yes | CRS as PROJJSON (`ProjJsonWriter`) |

Shapefiles are handled by the companion package `IRI.Maptor.Core.ShapefileFormat`; KML/KMZ by `IRI.Maptor.Core.Ogc`; MBTiles/GeoPackage by `IRI.Maptor.Infrastructure.Sqlite`.

## Usage

```csharp
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

var points = new List<Point> { new Point(2.33, 48.86), new Point(2.42, 48.91) };

// note: (List<T> points, int srid) is the only valid overload
var line = Geometry<Point>.CreatePointOrLineString(points, srid: 4326);

// per-segment lengths on the ellipsoid
double meters = SpatialUtility.GetEllipsoidalLength(points[0], points[1]);

// export to GeoJSON
string geoJson = line.AsGeoJson().Serialize(indented: true);

// WKT round-trip
var parsed = Geometry<Point>.FromWkt("POINT (2.39 48.85)", 4326);
```

## See also

- [Analysis](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/Analysis/README.md) · [Digital terrain modeling](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/Analysis/DigitalTerrainModeling/README.md) · [Interpolation](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/Analysis/Interpolation/README.md) · [Space-filling curves](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/Analysis/SFC/README.md)
- [Map grids](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/Helpers/MapGrids/README.md)
- `Helpers/SphericalCapHelper`: a spherical cap (all points within an angular radius of a centre) as lon/lat rings that draw correctly on Web Mercator, including caps over a pole or across the antimeridian. It is used for the night side of the Earth and for satellite footprints.
- [Advanced structures](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/AdvancedStructures/README.md) · [K-d trees](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/AdvancedStructures/KdTrees/README.md) · [R-trees](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/AdvancedStructures/RTrees/README.md)
- IO formats: [GeoJSON](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/GeoJsonFormat/README.md) · [WKT/WKB](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/OgcSFA/README.md) · [TopoJSON](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/TopoJson/README.md) · [DXF](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/Dxf/README.md) · [SVG](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/Svg/README.md) · [EPS](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/Eps/README.md) · [PMTiles](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/PmTiles/README.md) · [Vector tiles](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/VectorTiles/README.md) · [Cesium terrain](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/CesiumTerrain/README.md) · [SQL Server native binary](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/SqlServerNativeBinary/README.md) · [ESRI JSON](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Spatial/IO/EsriJson/README.md)

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.Spatial/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
