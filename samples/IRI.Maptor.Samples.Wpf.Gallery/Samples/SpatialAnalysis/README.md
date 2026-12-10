# Spatial analysis

Four analyses of Maptor's core library, each on a made-up scene with one slider: simplify a coastline and a lake,
wrap points in a convex hull, group points into clusters, and interpolate a surface from a few measurements. There is
no base map and no data file; the scene is made in code, in metres on the ground.

![Spatial analysis](screenshot.png)

## What it shows

- **Simplify**: a 500-vertex coastline and a 360-vertex lake, simplified by the method in the list
  (Ramer–Douglas–Peucker, Visvalingam–Whyatt, Reumann–Witkam or APSC, the area-preserving one) with the tolerance on
  the slider. The original is the thin rust line under the simplified one; the card shows how many vertices are
  kept and how much the coast's length and the lake's area change. Distance methods take the tolerance in metres;
  area methods take its square.
- **Convex hull**: the smallest convex polygon around the first *n* points of a cloud; the card counts its corners.
- **Clusters**: points closer than the link distance to another point of a group join that group (single linkage).
  Each cluster has its own colour, points in none are grey, and a cluster wider than twice the distance is counted as
  a chain.
- **IDW**: 26 made-up measurements (a noise level in dB, say) interpolated onto a 60 × 34 grid by inverse distance
  weighting, using only the measurements within the search radius. Cells with none in reach stay empty; the colours
  span the measured range, so they mean the same at every radius.

## The essential code

```csharp
// simplification: any geometry, any of the four methods
var simple = coast.Simplify(SimplificationType.RamerDouglasPeucker,
    new SimplificationParameters { DistanceThreshold = 15, Retain3Points = true });

// convex hull of a list of points
List<Point> hull = ComputationalGeometry.CreateConvexHull(points);

// clusters: positions within 150 m of each other (isGeodetic: false = planar metres)
var clusters = PositionClusterer.Cluster<Point>(points, 150, isGeodetic: false);

// IDW: the value at one place from measured PointZM (Z = the value), within 2 km
double? value = Idw.Calculate(measured, new Point(x, y), 2000);
```

## Notes

- Everything on the page is made up and made in code; nothing needs the internet.
- With more clusters than colours, colours repeat.
- Opening the page: `--sample SpatialAnalysis` on the gallery's command line.
