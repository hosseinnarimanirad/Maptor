# DWG

Read-only support for AutoCAD DWG drawings, written from scratch with no dependency. A DWG drawing
gives the same result as the same drawing saved as [DXF](../Dxf/README.md): the same geometries, the
same `DxfFeature` values (layer, entity type, colour, text, annotation flag) and the same handling
of blocks, hatches and polygons with holes. Ships in the
[IRI.Maptor.Core.Spatial](../../README.md) package.

There is no DWG writer. To write a CAD file, use the DXF writer.

## Supported versions

| DWG version | Header | Read |
|---|---|---|
| 2018 (also 2019 – 2026) | `AC1032` | Yes |
| 2013 (also 2014 – 2017) | `AC1027` | Yes |
| 2010 (also 2011, 2012) | `AC1024` | Yes |
| 2007 (also 2008, 2009) | `AC1021` | Yes |
| 2004 (also 2005, 2006) | `AC1018` | Yes |
| 2000 and older | `AC1015`, … | No |

A version that is not supported throws `NotSupportedException` with a message that asks to save
the drawing as 2004 or later, or as DXF. `DwgReader.IsSupported(bytes)` tells in advance.

## Reading

```csharp
using IRI.Maptor.Core.Spatial.IO.Dwg;
using IRI.Maptor.Core.Spatial.IO.Dxf;

// Geometries only. Pass a defaultSrid, or null to let the reader decide.
List<Geometry<Point>> geometries = await DwgReader.ReadFromFile(@"C:\input\plan.dwg", defaultSrid: null);

// With CAD context: layer, entity type, resolved colour, text, annotation flag.
List<DxfFeature> features = await DwgReader.ReadFeaturesFromFile(@"C:\input\plan.dwg", defaultSrid: null);

// From bytes already in memory.
List<DxfFeature> fromBytes = DwgReader.ReadFeatures(bytes, defaultSrid: 32633);

// A few sample points and the SRID found in the file, for an import dialog.
DxfPreviewResult preview = await DwgReader.GetPreviewAsync(@"C:\input\plan.dwg", maxSamplePoints: 50);
```

The result types are the DXF reader's (`DxfFeature`, `DxfPreviewResult`), so code written for DXF
takes a DWG drawing without change. What each entity becomes, how blocks are expanded and what
counts as annotation is described in the [DXF README](../Dxf/README.md).

### Coordinate reference system

As with DXF, the SRID is, in this order: the `defaultSrid` given by the caller; a coordinate system
kept in the drawing as ESRI WKT (in an XRECORD, as GIS programs write it, or in the GEODATA object);
WGS 84.

### Entities

POINT, LINE, LWPOLYLINE, POLYLINE (2D and 3D) with its vertices, CIRCLE, ARC, ELLIPSE, SPLINE,
SOLID, TRACE, 3DFACE, INSERT and MINSERT (with their attributes), TEXT, MTEXT, ATTRIB, LEADER,
HATCH, DIMENSION (through its block) and WIPEOUT. Other objects are skipped. An object that cannot
be read is left out and the rest of the drawing is still read.

## How it is built

| Class | Job |
|---|---|
| `DwgReader` | The public entry: file or bytes in, geometries, features or a preview out |
| `DwgContainer` | Reads the version and picks the container for it |
| `Dwg2004Container` | 2004, 2010, 2013 and 2018: decrypts the header, reads the page map and the section map, puts a section's pages together |
| `Dwg2007Container` | The same job for 2007, which has a layout of its own |
| `Dwg2004Decompressor`, `Dwg2007Decompressor` | Decompress one page |
| `DwgBitReader` | Reads the bit codes (values that take a different number of bits depending on what they hold) |
| `DwgObjectMap` | Where each object is, by handle |
| `DwgObjectReader` | Opens one object: type, handle, data, texts, handles, and the data every entity shares (layer, colour, owner) |
| `DwgStringStream` | Finds the texts of an object or section (2007 and later keep them apart from the other values) |
| `DwgClasses` | The names of the object types that have no fixed number (WIPEOUT, GEODATA, …) |
| `DwgEntityDecoder` | Turns one entity object into the numbers the shared CAD model needs |
| `DwgDrawingReader` | Puts the drawing together: layers, block records, model space, blocks |
| `DwgCodePage` | The text encoding of a 2004 drawing |

`DwgDrawingReader` gives a `CadDrawing` (`IO/Cad`), the same model the DXF reader fills.
`CadGeometryFactory` makes the geometries and `CadFeatureBuilder` makes the features (block
expansion, annotation, colours, polygons with holes), so both formats share that logic.

The format follows the Open Design Alliance's "Open Design Specification for .dwg files".

## Limitations

- **2000 or older is not read.** It uses another file layout.
- **Read only.**
- **Text of a 2004 drawing in a code page other than Latin** (Arabic, Cyrillic, …) needs
  `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` in the application; without it
  such text is read as Latin-1. From 2007 on, text is Unicode and needs nothing.
- **Polyface meshes and polygon meshes** (POLYLINE variants) are skipped.
- **A hatch boundary** gives the vertices of its polyline paths and line edges, with arc edges and
  bulged segments followed; ellipse edges and spline edges add no point (as in the DXF reader).
- **Bulges** of an LWPOLYLINE are followed as arcs (as in the DXF reader); those of the vertices of an
  old-style 2D POLYLINE are not read yet, so its segments stay straight.
- **Checksums are not verified**, and the check bytes of a 2007 file are not used to repair it; a damaged file fails while reading or loses the damaged objects.
- **Tested against drawings written by one CAD program** (DXF drawings converted to DWG 2004, 2007,
  2010, 2013 and 2018, compared feature by feature with the DXF reader). Drawings saved by AutoCAD itself
  may hold objects in forms that were not seen in those tests.

## Tests

`tests/IRI.Maptor.Tests/Dwg`: `DwgReaderTest` reads one made-up drawing in the five versions and
compares it with the DXF reader's result for the same drawing (`Assets/DwgSamples.cs` holds the
files); `DwgBitReaderTest` covers the bit codes.
