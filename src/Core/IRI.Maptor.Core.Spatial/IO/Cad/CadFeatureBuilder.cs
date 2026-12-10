using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.Cad;

/// <summary>
/// Turns a decoded <see cref="CadDrawing"/> into GIS features: expands block references,
/// separates drawing annotation from real-world features, resolves colors and reassembles
/// closed rings into polygons with holes. The same for every CAD format.
/// </summary>
internal static class CadFeatureBuilder
{
    /// <summary>
    /// Guard against self-referencing block definitions; real drawings rarely nest deeper than 2-3 levels.
    /// </summary>
    private const int MaxBlockNestingDepth = 8;

    public static List<DxfFeature> Build(CadDrawing drawing, int srid)
    {
        var entities = BuildEntityFeatures(drawing, srid);

        // ************************************************************************************
        // process polygons with holes
        // in the case of a polygon with holes they should not be returned as separated polygons
        // but they should be returned as a single polygon with holes. but in the case of multi-polygons
        // they should be returned as separated polygons
        var result = entities.Where(e => e.Geometry.Type != GeometryType.Polygon).ToList();

        // Real features and annotation are pooled separately so an arrowhead or hatch ring can
        // never be swallowed as the hole of a real parcel (and vice versa).
        foreach (var pool in entities.Where(e => e.Geometry.Type == GeometryType.Polygon).GroupBy(e => e.IsAnnotation))
        {
            // Every polygon entity contributes single rings; remember which entity owns each ring
            // (Geometry has reference equality) to re-attach the CAD context after reassembly.
            var ringOwners = new Dictionary<Geometry<Point>, DxfFeature>();

            var rings = new List<Geometry<Point>>();

            foreach (var entity in pool)
            {
                foreach (var ring in entity.Geometry.Geometries ?? [])
                {
                    rings.Add(ring);
                    ringOwners[ring] = entity;
                }
            }

            if (rings.IsNullOrEmpty())
                continue;

            var polygonOrMultiPolygon = Geometry<Point>.CreatePolygonOrMultiPolygon(rings, srid);

            List<Geometry<Point>> polygons = polygonOrMultiPolygon.Type == GeometryType.MultiPolygon
                ? polygonOrMultiPolygon.Geometries!
                : [polygonOrMultiPolygon];

            foreach (var polygon in polygons)
            {
                // the exterior ring instance survives reassembly, so it identifies the source entity
                var owner = polygon.Geometries?.Count > 0 && ringOwners.TryGetValue(polygon.Geometries[0], out var o)
                    ? o
                    : pool.First();

                result.Add(new DxfFeature
                {
                    Geometry = polygon,
                    DxfLayerName = owner.DxfLayerName,
                    EntityType = owner.EntityType,
                    Color = owner.Color,
                    IsAnnotation = owner.IsAnnotation,
                });
            }
        }
        // ************************************************************************************

        return result;
    }

    /// <summary>
    /// One or more features per entity, in file order; polygons are still single entities here.
    /// </summary>
    private static List<DxfFeature> BuildEntityFeatures(CadDrawing drawing, int srid)
    {
        var features = new List<DxfFeature>();

        // Resolved block geometries are cached per block name — heavily reused
        // blocks (symbols placed hundreds of times) are expanded only once.
        var blockCache = new Dictionary<string, List<Geometry<Point>>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entity in drawing.Entities)
        {
            if (entity.Type == "INSERT")
            {
                var insert = entity.Insert;

                if (insert != null)
                {
                    // Anonymous blocks (*D dimensions, *X hatches, *U ad-hoc groups) are
                    // drawing machinery, not placed real-world symbols.
                    bool isAnnotation = insert.BlockName.StartsWith("*") || CadEntityTypes.IsAnnotationLayer(entity.Layer);

                    // The insertion point is emitted as a Point feature (this matches
                    // ArcMap's CAD point feature class), followed by the referenced
                    // block's geometry transformed to the insertion site.
                    features.Add(CreateFeature(
                        CadGeometryFactory.Point(insert.X, insert.Y, srid, insert.IsMirrored),
                        entity, drawing.LayerColors, isAnnotation));

                    var expanded = new List<Geometry<Point>>();
                    AppendInsertGeometries(expanded, ExpandInsert(insert, drawing.Blocks, blockCache, srid, depth: 0), srid);

                    foreach (var geometry in expanded)
                        features.Add(CreateFeature(geometry, entity, drawing.LayerColors, isAnnotation));
                }
            }
            else if (entity.Type == "TEXT" || entity.Type == "MTEXT" || entity.Type == "ATTRIB")
            {
                if (entity.Geometry != null)
                {
                    var feature = CreateFeature(entity.Geometry, entity, drawing.LayerColors, isAnnotation: true);
                    feature.Text = entity.Text;
                    features.Add(feature);
                }
            }
            else if (entity.Type == "LEADER" || entity.Type == "HATCH" || entity.Type == "WIPEOUT")
            {
                if (entity.Geometry != null)
                    features.Add(CreateFeature(entity.Geometry, entity, drawing.LayerColors, isAnnotation: true));
            }
            else if (entity.Type == "DIMENSION")
            {
                // A DIMENSION renders through an anonymous block whose content is already drawn
                // at the final position (base point 0,0) — use it untransformed.
                if (entity.BlockName != null)
                {
                    var expanded = new List<Geometry<Point>>();

                    // clone: the resolved geometries are shared via the block cache
                    AppendInsertGeometries(expanded,
                        ResolveBlockGeometries(entity.BlockName, drawing.Blocks, blockCache, srid, depth: 0).Select(g => g.Clone()).ToList(),
                        srid);

                    foreach (var geometry in expanded)
                        features.Add(CreateFeature(geometry, entity, drawing.LayerColors, isAnnotation: true));
                }
            }
            else if (CadEntityTypes.IsDrawable(entity.Type))
            {
                if (entity.Geometry != null)
                    features.Add(CreateFeature(entity.Geometry, entity, drawing.LayerColors,
                        CadEntityTypes.IsAnnotation(entity.Type) || CadEntityTypes.IsAnnotationLayer(entity.Layer)));
            }
        }

        return features;
    }

    private static DxfFeature CreateFeature(Geometry<Point> geometry, CadEntity entity,
        Dictionary<string, string> layerColors, bool isAnnotation)
    {
        return new DxfFeature
        {
            Geometry = geometry,
            EntityType = entity.Type,
            DxfLayerName = entity.Layer,
            Color = CadColor.OfEntity(entity, layerColors),
            IsAnnotation = isAnnotation,
        };
    }

    /// <summary>
    /// Returns a block's complete geometry in block-local coordinates: its own entities plus the
    /// recursively expanded geometry of any nested block references. Results are memoized per
    /// block name so repeatedly inserted symbols are resolved only once.
    /// </summary>
    private static List<Geometry<Point>> ResolveBlockGeometries(string blockName, Dictionary<string, CadBlock> blocks,
        Dictionary<string, List<Geometry<Point>>> cache, int srid, int depth)
    {
        if (depth > MaxBlockNestingDepth || !blocks.TryGetValue(blockName, out var block))
            return new List<Geometry<Point>>();

        if (cache.TryGetValue(blockName, out var cached))
            return cached;

        var result = new List<Geometry<Point>>(block.LocalGeometries);

        foreach (var nested in block.NestedInserts)
        {
            result.AddRange(ExpandInsert(nested, blocks, cache, srid, depth + 1));
        }

        cache[blockName] = result;

        return result;
    }

    /// <summary>
    /// Expands a block reference into world (parent) coordinates:
    /// translate by −base point → scale → rotate → translate to the insertion point,
    /// all inside the insert's OCS, then mirror the whole result when the OCS is (0,0,-1).
    /// MINSERT arrays repeat the expansion on a column/row grid.
    /// </summary>
    private static List<Geometry<Point>> ExpandInsert(CadInsert insert, Dictionary<string, CadBlock> blocks,
        Dictionary<string, List<Geometry<Point>>> cache, int srid, int depth)
    {
        var result = new List<Geometry<Point>>();

        if (depth > MaxBlockNestingDepth || !blocks.TryGetValue(insert.BlockName, out var block))
            return result;

        var localGeometries = ResolveBlockGeometries(insert.BlockName, blocks, cache, srid, depth);

        if (localGeometries.Count == 0)
            return result;

        double rotation = insert.RotationDeg * Math.PI / 180.0;
        double cos = Math.Cos(rotation), sin = Math.Sin(rotation);
        bool mirrored = insert.IsMirrored;

        for (int col = 0; col < insert.Columns; col++)
        {
            for (int row = 0; row < insert.Rows; row++)
            {
                double columnOffset = col * insert.ColumnSpacing;
                double rowOffset = row * insert.RowSpacing;

                foreach (var geometry in localGeometries)
                {
                    result.Add(geometry.Transform(p =>
                    {
                        double x = (p.X - block.BaseX) * insert.ScaleX + columnOffset;
                        double y = (p.Y - block.BaseY) * insert.ScaleY + rowOffset;

                        double worldX = x * cos - y * sin + insert.X;
                        double worldY = x * sin + y * cos + insert.Y;

                        if (mirrored)
                            worldX = -worldX;

                        return new Point(worldX, worldY);
                    }, srid));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// A block reference is one symbol, so its expanded geometry is merged into (at most) one
    /// multi-part feature per geometry class — mirroring how ArcMap surfaces block references —
    /// instead of flooding the result with one feature per entity inside the block.
    /// </summary>
    private static void AppendInsertGeometries(List<Geometry<Point>> target, List<Geometry<Point>> expanded, int srid)
    {
        if (expanded.Count == 0)
            return;

        var points = new List<Geometry<Point>>();
        var lineStrings = new List<Geometry<Point>>();
        var polygons = new List<Geometry<Point>>();

        foreach (var geometry in expanded)
        {
            switch (geometry.Type)
            {
                case GeometryType.Point:
                    points.Add(geometry);
                    break;

                case GeometryType.MultiPoint:
                    points.AddRange(geometry.Geometries);
                    break;

                case GeometryType.LineString:
                    lineStrings.Add(geometry);
                    break;

                case GeometryType.MultiLineString:
                    lineStrings.AddRange(geometry.Geometries);
                    break;

                case GeometryType.Polygon:
                    polygons.Add(geometry);
                    break;

                case GeometryType.MultiPolygon:
                    polygons.AddRange(geometry.Geometries);
                    break;
            }
        }

        if (points.Count == 1)
            target.Add(points[0]);
        else if (points.Count > 1)
            target.Add(Geometry<Point>.Create(points, GeometryType.MultiPoint, srid));

        if (lineStrings.Count == 1)
            target.Add(lineStrings[0]);
        else if (lineStrings.Count > 1)
            target.Add(Geometry<Point>.Create(lineStrings, GeometryType.MultiLineString, srid));

        // Polygons stay multi-part even when there is only one, so a symbol's rings do not get
        // pulled into the file-wide polygon/hole reassembly in Build() — concentric circles of a
        // symbol are sibling parts of one feature, not holes of some enclosing parcel.
        if (polygons.Count > 0)
            target.Add(Geometry<Point>.Create(polygons, GeometryType.MultiPolygon, srid));
    }
}
