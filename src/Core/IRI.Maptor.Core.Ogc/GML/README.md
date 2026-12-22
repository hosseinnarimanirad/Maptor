# GML — Geography Markup Language

OGC's XML encoding for geometry. This folder speaks both widely deployed dialects — same shapes, different spelling:

| Version | Ring element | Coordinate encoding |
|---|---|---|
| 2.1.2 | `<gml:outerBoundaryIs>` | `<gml:coordinates>` — comma joins x,y; space separates points |
| 3.1.1 | `<gml:exterior>` | `<gml:pos>` / `<gml:posList>` — one flat space-separated list |

<p align="center">
  <img src="../images/gml.png" alt="GML 2.1.2 vs 3.1.1" width="800">
</p>

## Reading GML

`Gml2Reader` and `Gml3Reader` (namespace `IRI.Maptor.Core.Ogc.GML`) parse a GML fragment into the library's geometry model. Both dialects land in the same `IGeometry`, so downstream code never cares which version the server spoke.

```csharp
using IRI.Maptor.Core.Ogc.GML;

var g2 = Gml2Reader.Parse(gml2Xml, srid: 4326);   // IGeometry — e.g. Type: Polygon
var g3 = Gml3Reader.Parse(gml3Xml, srid: 4326);   // same model, 3.1.1 dialect
```

## Reading feature collections

`GmlFeatureReader` reads the features of a GML document as GDAL, GeoServer and other WFS servers write it, in
GML 2, 3.1 or 3.2: the children of `featureMember`, `featureMembers` or (WFS 2.0) `member`. In each feature the
first property that holds a GML geometry is the geometry and every property with plain text is an attribute, as
text (the types are in the application schema, which is not read). A feature without a geometry is left out.

```csharp
var features = GmlFeatureReader.ReadFile("parcels.gml");             // List<Feature<Point>>, 2D
var others   = GmlFeatureReader.Parse(gmlText, fallbackSrid: 32633); // for files that name no CRS
int srid     = GmlFeatureReader.FindSrid("parcels.gml");             // the first srsName, 0 if none
```

Each geometry takes its SRID from its own `srsName`, else from the collection's envelope, else the fallback (with no fallback, the first `srsName` of the file), and
the axis order follows the same rules as the geometry readers. The map adds GML files through `GmlDataSource`
(no writer for feature collections: edits stay in memory).

## Writing GML

`Gml2Writer.AsGml2` and `Gml3Writer.AsGml3` serialize a geometry back out; `includeSrid` adds the `srsName` attribute.

```csharp
string gml2 = Gml2Writer.AsGml2(geometry);                      // <gml:Polygon><gml:outerBoundaryIs>…
string gml3 = Gml3Writer.AsGml3(geometry, includeSrid: true);   // <gml:Polygon srsName="http://www.opengis.net/gml/srs/epsg.xml#4326"><gml:exterior>…
```

What the readers and writers handle:

- **Types**: Point, LineString, Polygon (with holes), MultiPoint, MultiLineString / MultiCurve, MultiPolygon / MultiSurface.
  One geometry element per call: a feature collection is not a geometry and gives a `FormatException` (read it
  with `GmlFeatureReader`).
- **Curves (read only)**: `Curve` with its `segments` (`LineStringSegment`, `Arc`, `ArcString`, `Circle`, `ArcByBulge`,
  `Geodesic`, `GeodesicString`), `CompositeCurve`, `OrientableCurve`, a `Ring` of curves as a polygon boundary, and
  `Surface` with its `PolygonPatch`es, alone or as members of `MultiCurve` / `MultiSurface`. The library holds
  straight geometry, so an arc is read as the points that follow it, within a ten-thousandth of its radius (not less
  than 1 mm, not more than 20 cm). A curve comes back as a LineString, a surface as a Polygon or MultiPolygon. The GML
  that SQL Server's `AsGml()` writes for a curve is read. `ArcByCenterPoint`, `CircleByCenterPoint` and the splines
  give a `FormatException` that names the segment. The writers never write a curve.
- **Z**: a geometry whose positions all have a Z value is read as `Geometry<PointZ>`, otherwise `Geometry<Point>`.
  A 3D position list is written with `srsDimension="3"`.
- **Namespaces and spellings**: elements are matched by local name, so GML 2, 3.1 and 3.2 are read, with either
  spelling of rings, members and coordinates. Each reader therefore also reads the other dialect.
- **Axis order**: an `srsName` in URN or URL form (`urn:ogc:def:crs:EPSG::4326`) means latitude first for a geographic
  system, and the reader swaps to x, y. The older forms (`EPSG:4326`, `…/epsg.xml#4326`) are x, y. The writers always
  write x, y with the `…/epsg.xml#` form.
- **GML 3 output** has the same shape as SQL Server's `AsGml()` (`pointMembers`, `MultiCurve`/`curveMembers`,
  `MultiSurface`/`surfaceMembers`).
- **Rings**: GML repeats the first position at the end; the library's rings do not. The writers add it and the readers drop it.

Because both readers produce the same `IGeometry`, cross-grading between dialects is a read in one and a write in the other:

```csharp
string downgraded = Gml2Writer.AsGml2(Gml3Reader.Parse(gml3Xml, srid: 4326));
```

## Generated schema models

For schema-level XML work (building documents element by element rather than from geometries), the folders `v2.1.2/` and `v3.1.1/` carry the generated object models — `PointType`, `LineStringType`, `PolygonType`, `MultiPolygonType`, `CoordinatesType` and friends — under the `IRI.Maptor.Core.Ogc.GML.v212` and `.v313` namespaces.

---
[Back to IRI.Maptor.Core.Ogc](../README.md)
