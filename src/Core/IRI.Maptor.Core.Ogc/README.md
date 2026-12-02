# IRI.Maptor.Core.Ogc

[![NuGet](https://img.shields.io/nuget/v/IRI.Maptor.Core.Ogc?logo=nuget)](https://www.nuget.org/packages/IRI.Maptor.Core.Ogc/)
[![Target](https://img.shields.io/badge/netstandard2.1-512BD4)](https://learn.microsoft.com/dotnet/standard/net-standard)

Open Geospatial Consortium (OGC) standards support for the Maptor stack: parsers, writers, and object models for KML/KMZ, GML, WMS, WFS, SLD, Filter Encoding, and the Simple Features Access geometry model.

## Installation

```bash
dotnet add package IRI.Maptor.Core.Ogc
```

## Features

- KML 2.2 read and write (`KmlReader`, `KmlWriter`) plus KMZ archives (`KmzReader`, `KmzWriter`, following `NetworkLink`s to other documents inside the archive), with style building (`KmlStyleBuilder`) and document validation (`KmlValidator`)
- GML 2.1.2 and 3.1.1 readers and writers (`Gml2Reader`/`Gml2Writer`, `Gml3Reader`/`Gml3Writer`) converting between GML XML and the native `IGeometry` model; the readers also take GML 3.2, URN axis order and 3D positions
- GML feature collections (WFS/GDAL output, GML 2, 3.1 and 3.2) read into `Feature<Point>` lists (`GmlFeatureReader`)
- WMS 1.1.1/1.3.0 `GetCapabilities` document model (`WMSCapabilities`) and BBOX/CRS parsing with correct axis order per version (`WmsHelper.ParseCrs`)
- WFS 1.1.0 schema object model (generated classes in `WFS/1.1.0/WFSv110.cs`)
- SLD 1.0.0 object model with parse/serialize/save helpers (`SldHelper`)
- OGC Filter Encoding expression model
- Simple Features Access (SFA) geometry object model (`IOgcGeometry`, `OgcLineString`, `OgcLinearRing`, …)

Note: WKT/WKB parsing (`WktReader`, `WkbReader`) lives in the companion package `IRI.Maptor.Core.Spatial` (`IRI.Maptor.Core.Spatial.IO.OgcSFA` namespace); this package carries the OGC geometry object model.

## Usage

Read KML/KMZ — note the namespace is `IRI.Maptor.Core.Ogc.Kml`, not `IRI.Maptor.Core.Ogc.KML`:

```csharp
using IRI.Maptor.Core.Ogc.Kml;

var geometries = KmlReader.ReadFromFile("places.kml", targetSrid: 4326);
var fromKmz = KmzReader.ReadFromFile("archive.kmz");
```

Parse GML into the native geometry model:

```csharp
using IRI.Maptor.Core.Ogc.GML;

var geometry = Gml3Reader.Parse(gmlXml, srid: 4326);

var features = GmlFeatureReader.ReadFile("parcels.gml", fallbackSrid: 4326);   // List<Feature<Point>>
```

Parse a WMS BBOX with the right axis order for the version/CRS pair:

```csharp
using IRI.Maptor.Core.Ogc.WMS;

var bbx = WmsHelper.ParseCrs(WmsConstants.version130, WmsConstants.Epsg4326,
                             "48.7,2.2,49.0,2.5");
// WMS 1.3.0 + EPSG:4326 is lat,lon — ParseCrs swaps it back to x/y
```

## See also

- [KML](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Ogc/KML/README.md)
- [KMZ](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Ogc/KMZ/README.md)
- [GML](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Ogc/GML/README.md)
- [WMS](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Ogc/WMS/README.md)
- [WFS](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Ogc/WFS/README.md)
- [SLD](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/IRI.Maptor.Core.Ogc/SLD/README.md)

---
[NuGet package](https://www.nuget.org/packages/IRI.Maptor.Core.Ogc/) · [Report issues](https://github.com/hosseinnarimanirad/Maptor/issues) · [Back to IRI.Maptor.Core](https://github.com/hosseinnarimanirad/Maptor/blob/master/src/Core/README.md)
