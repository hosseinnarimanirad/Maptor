# SQL Server reference values for curves

`make_curve_reference.py` writes
[`tests/IRI.Maptor.Tests/Spatial/CurveReferenceData.cs`](../../tests/IRI.Maptor.Tests/Spatial/CurveReferenceData.cs):
the length of made-up circular arcs, and the area between each arc and its chord, as SQL Server computes them
(`geometry` type, `STLength` and `STArea`), and made-up curves as SQL Server writes them: as text, as WKB and as
the bytes it stores (`Natives`, which the native binary reader is tested on). `CircularArcTest` checks Maptor's arc maths against them, so Maptor is
held to an independent implementation rather than to numbers of its own.

```bash
python tools/CurveReference/make_curve_reference.py
python tools/CurveReference/make_curve_reference.py --server "myserver\instance"
```

It needs `sqlcmd` on the PATH and a SQL Server it can reach with Windows sign-in; LocalDB
(`(localdb)\MSSQLLocalDB`, the default) is enough. No database is created or changed: every query works on values
only. The generated file names the SQL Server version it came from. Run the script again when an arc is added to
it; do not edit the generated file by hand.

What SQL Server is not used for:

- **Extent.** `STEnvelope` is padded (by about a millionth of the shape's size), so the tests check the extent
  against arcs whose extent is known by construction.
- **The points of a linearised arc.** `STCurveToLine` has its own rule for the number of points; the tests check
  Maptor's points against the arc itself.

Its area is good to about 1e-8 of its value at projected coordinates, so that comparison is held to 1e-8, and the
arcs known by construction are held tighter.
