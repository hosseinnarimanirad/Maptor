# Spatial interpolation

Rain gauges, elevation benchmarks, pollution sensors — measurements come as scattered points, but the question is usually about the gap between them. Interpolation estimates a value between samples: every neighbour votes, nearer neighbours vote harder.

## Inverse distance weighting (IDW)

IDW answers like an election. `Idw.Calculate` weighs each sample by **1 / distance²** and returns the weighted average of the `Z` values — the nearer a sample, the harder it votes. Two rules keep it honest:

- **`maxDistance` cutoff** — samples farther than `maxDistance` are ignored; if none qualify, the result is `null`. IDW never invents data beyond its neighbours.
- **It can't go beyond its inputs** — the estimate always stays between the smallest and largest `Z` in range, so it never predicts a peak above the highest sample. On the interpolated surface, extreme samples become bullseyes (right panel below).

<p align="center">
  <img src="../../images/idw-interpolation.png" alt="IDW interpolation" width="800">
</p>

```csharp
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;

var samples = new List<PointZM>
{
    // within maxDistance of the query point — these vote
    new PointZM(2.435, 48.861, 47),   // Z carries the measured value; nearest → biggest vote
    new PointZM(2.351, 48.830, 95),
    new PointZM(2.415, 48.942, 64),
    new PointZM(2.326, 48.920, 82),

    // beyond maxDistance → ignored
    new PointZM(2.393, 48.777, 58),
    new PointZM(2.511, 48.928, 31),
    new PointZM(2.525, 48.839, 18),
    new PointZM(2.482, 48.775, 26),
};

double? value = Idw.Calculate(samples, new Point(2.390, 48.880), maxDistance: 0.1);
// ≈ 67.5 — weighted average of 47, 95, 64 and 82; null if no sample is in range
```

Interpolating from a TIN instead (planar, per-triangle) lives in [DigitalTerrainModeling](../DigitalTerrainModeling/README.md) — `IrregularDtm.Interpolate`.

---

**NuGet**: [IRI.Maptor.Core.Spatial](https://www.nuget.org/packages/IRI.Maptor.Core.Spatial)

**Issues**: [GitHub Issues](https://github.com/hosseinnarimanirad/Maptor/issues)

[Back to Spatial analysis](../README.md)
