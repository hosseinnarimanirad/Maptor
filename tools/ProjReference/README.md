# PROJ reference values

`make_projection_reference.py` writes
[`tests/IRI.Maptor.Tests/CoordinateSystems/ProjReferenceData.cs`](../../tests/IRI.Maptor.Tests/CoordinateSystems/ProjReferenceData.cs):
coordinates computed by [PROJ](https://proj.org) (through [pyproj](https://pyproj4.github.io/pyproj/)) for a grid of
synthetic points. `ProjCrossCheckTest` checks Maptor's projections against them, so Maptor is held to the
implementation behind GDAL and QGIS rather than to numbers of its own.

```bash
pip install pyproj
python tools/ProjReference/make_projection_reference.py
```

A case named after an EPSG code (`EPSG:2056`) is taken from PROJ's EPSG database and projected from that CRS's own
geographic base, so no datum shift enters; the test builds the same case with `SridHelper.AsSrsBase`, which checks
Maptor's EPSG definitions as well as its maths. The generated file names the PROJ and pyproj versions it came from. Run the script again when a projection or a
point set is added to it; do not edit the generated file by hand.
