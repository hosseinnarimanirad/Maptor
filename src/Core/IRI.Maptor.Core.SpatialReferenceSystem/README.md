# IRI.Maptor.Core.SpatialReferenceSystem

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.SpatialReferenceSystem?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.SpatialReferenceSystem/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

Spatial reference systems, geodetic transformations, and map projections for the Maptor stack. Implements the horizontal coordinate systems of geodesy — terrestrial (conventional/instantaneous terrestrial, geodetic, local geodetic, local astronomic), celestial (apparent place, right ascension, horizontal angle), and orbital — together with the transformations between them and the common map projections.

## Installation

```bash
dotnet add package IRI.Maptor.Core.SpatialReferenceSystem
```

## Features

- Map projections: Mercator, Web Mercator, Transverse Mercator and UTM (Krüger series), cylindrical equal-area, Lambert conformal conic (1- and 2-parallel), Albers equal-area conic, Lambert azimuthal equal-area, polar stereographic (EPSG variants A and B, UPS), oblique stereographic, and Hotine oblique Mercator (variants A and B). All are checked against PROJ to better than 1 mm
- MGRS (`MgrsConverter`): reads and writes Military Grid Reference System references such as `31U DQ 52468 11761` at any of the six precisions, including the irregular Norway and Svalbard zones. Not a projection — a text encoding of UTM
- Reference ellipsoids: predefined models (WGS84, GRS80, Clarke 1866/1880, Bessel 1841, International 1924, …) plus custom ellipsoids via semi-major/semi-minor axis parameters
- Coordinate system transformations (`Transformations`): geodetic to geocentric Cartesian and back, datum change between ellipsoids (`ChangeDatum`), average/instantaneous terrestrial, local astronomic and local geodetic, horizontal angle, apparent place, and orbital conversions
- Typed geodetic points (`GeodeticPoint<TLinear, TAngular>`) built on the unit types of `IRI.Maptor.Core.Common`
- Ready-made SRS definitions (`SrsBases`) found by EPSG code with `SridHelper.AsSrsBase`: 4326, 3857/102100, UTM 32601–32660 and 32701–32760, UPS 32661/32761, 3413, 3995, 3031 (polar), 3035 and 3571–3576 (LAEA), 5070 and 3577 (Albers), 28992 (RD New), 2056 and 21781 (Swiss), 3375 and 3376 (Malaysia), 26931 (Alaska zone 1)

## Usage

Convert a geodetic position to geocentric Cartesian coordinates:

```csharp
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

var wgs84 = Ellipsoids.WGS84;

var geodetic = new Point(2.352222, 48.856613);     // longitude, latitude in degrees

var cartesian = Transformations.ToCartesian(geodetic, wgs84);
```

Project geodetic coordinates to Mercator:

```csharp
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

var projected = MapProjects.GeodeticToMercator(new Point(2.35, 48.86));
```

Work with typed geodetic points:

```csharp
using IRI.Maptor.Core.Common.Metrics;
using IRI.Maptor.Core.SpatialReferenceSystem;

var point = new GeodeticPoint<Meter, Degree>(
    Ellipsoids.WGS84,
    new Meter(0),
    new Degree(2.352222),
    new Degree(48.856613));

var cartesian = point.ToCartesian<Meter>();
```

## See also

- [Coordinate systems](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.SpatialReferenceSystem/CoordinateSystems/README.md) — the geocentric/topocentric systems and how `Transformations` converts between them
- [Map projections](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.SpatialReferenceSystem/MapProjections/README.md) — UTM, Web Mercator, the equal-area, stereographic and oblique Mercator projections, their accuracy against PROJ, and MGRS
- [Models](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.SpatialReferenceSystem/Models/README.md) — reference ellipsoids and horizontal datums

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.SpatialReferenceSystem/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
