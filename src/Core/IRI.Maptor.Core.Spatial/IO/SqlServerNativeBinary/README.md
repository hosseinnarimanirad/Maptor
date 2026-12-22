# SQL Server native binary

Read and write SQL Server's native spatial binary format (MS-SSCLRT) — the on-wire/on-disk format used by `geometry` and `geography` columns.

## Supported capabilities

| Capability | Supported |
|---|---|
| Read | Yes — `SqlServerSpatialNativeBinary.Deserialize` |
| Write | Yes — `SqlServerSpatialNativeBinary.Serialize` |
| `geography` payloads | Yes — via the `isGeography` flag on both methods |
| Curves (`CircularString`, `CompoundCurve`, `CurvePolygon`; version 2 of the format) | Read only, and returned as straight geometry; never written |
| `FullGlobe`, a geography larger than a hemisphere | No — `NotSupportedException` |

## Classes

| Type | Description |
|---|---|
| `SqlServerSpatialNativeBinary` | Static class (split across `SqlServerSpatialNativeBinarySerializer.cs` / `SqlServerSpatialNativeBinaryDeserializer.cs`) with `Deserialize(byte[], bool isGeography = false)` → `IGeometry` and `Serialize<T>(Geometry<T>, bool isGeography = false)` → `byte[]?`; also `DeserializeGeometryPoint` for single points |
| `SqlServerSpatialNativeBinaryTypes` | Enum matching the MS-SSCLRT shape type constants |
| `SerializationProp` / `SerializationPropHelper` | Serialization-properties flags (Z, M, validity, single point, ...) and their parser |

## Curves are read as straight geometry

SQL Server stores a value that holds a circular arc in version 2 of the format. `Deserialize` reads it and returns
straight geometry that follows the arcs within a ten-thousandth of their radius (not less than 1 mm, not more than
20 cm; for SRID 4326 the share of the radius alone): an arc string or a compound curve comes back as a
`LineString`, a curve polygon as a `Polygon`. `Serialize` always writes version 1, so a value that is read and
written back is stored as segments. The layout of version 2 is described at the top of
`SqlServerSpatialNativeBinaryDeserializer.Curves.cs`.

## Format reference

The binary format is documented in **[\[MS-SSCLRT\]](./OfficialDoc.md)** — the Microsoft SQL Server Client-Side Spatial Library Reference.

## Usage

```csharp
using IRI.Maptor.Core.Spatial.IO.SqlServerNativeBinary;
using IRI.Maptor.Core.Spatial.Primitives;

// Read: byte[] → IGeometry
byte[] rawBytes = /* value of a SQL Server spatial column */;
IGeometry geometry = SqlServerSpatialNativeBinary.Deserialize(rawBytes);

// Write: Geometry<T> → byte[]
var point = Geometry<Point>.Create(51.4, 35.7, srid: 4326);
byte[]? bytes = SqlServerSpatialNativeBinary.Serialize(point);
```

---
[Back to IRI.Maptor.Core.Spatial](../../README.md)
