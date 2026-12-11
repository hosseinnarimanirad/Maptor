using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Topology;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The <see cref="SnapIndex{T}"/> for the current map extent, built from the features of the layers to snap to. It
/// loads and indexes; it does not snap.
/// <list type="bullet">
/// <item>Called on the UI thread: map layers are read there (they are not thread-safe); the index is built on a worker
/// thread.</item>
/// <item>A rebuild for a new extent keeps the old index in use until the new one is ready (its geometries are still
/// real); a change of layers drops it at once, so an unchecked layer is never snapped to.</item>
/// <item>A build that is overtaken by a newer request is thrown away.</item>
/// <item>Geometries are in Web Mercator; SRID 0 is taken as Web Mercator, WGS84 is converted, any other SRID is
/// skipped.</item>
/// </list>
/// </summary>
public sealed class MapSnapCache
{
    /// <summary>Above this many vertices in view nothing is indexed and <see cref="IsOverLimit"/> is set.</summary>
    public const int MaxVertices = 50_000;

    // features a little outside the view can still be snapped to near its border
    private const double ExtentPadding = 0.1;

    private int _version;
    private BoundingBox? _requestedExtent;

    // the extent Index was built for, whole (no layer was still loading); null when there is no such index
    private BoundingBox? _builtExtent;

    /// <summary>
    /// True when <see cref="Index"/> holds everything to snap to in <paramref name="extent"/>: it was built for that
    /// extent and no layer was left out. False while a newer extent is still being built (the index is then the one
    /// of the extent before), so what must not miss an edge can wait for it.
    /// </summary>
    public bool IsReadyFor(BoundingBox extent) => Index is not null && _builtExtent is { } built && built.Equals(extent);

    /// <summary>The index to snap with, or null while none is ready.</summary>
    public SnapIndex<Point>? Index { get; private set; }

    /// <summary>The geometries <see cref="Index"/> was built from, in its order (a result's GeometryIndex points here).</summary>
    public IReadOnlyList<Geometry<Point>?> Geometries { get; private set; } = Array.Empty<Geometry<Point>?>();

    /// <summary>
    /// Where each of <see cref="Geometries"/> came from, in the same order: the map layer, or for a drawing its
    /// <see cref="DrawingItemLayer"/>.
    /// </summary>
    public IReadOnlyList<VectorLayer> Sources { get; private set; } = Array.Empty<VectorLayer>();

    public bool IsOverLimit { get; private set; }

    /// <summary>Raised on the UI thread when a new index (or none, over the limit) is in place.</summary>
    public event Action? Built;

    /// <summary>Drops the index; the next <see cref="EnsureFor"/> rebuilds it.</summary>
    public void Invalidate()
    {
        _version++;
        _requestedExtent = null;
        _builtExtent = null;
        Index = null;
        Geometries = Array.Empty<Geometry<Point>?>();
        Sources = Array.Empty<VectorLayer>();
    }

    /// <summary>Starts a rebuild unless the index already is (or is being) built for <paramref name="extent"/>.</summary>
    /// <param name="extent">The map extent in Web Mercator.</param>
    /// <param name="layers">The layers to snap to.</param>
    /// <param name="drawings">The drawings to snap to as well (their geometry as it is now), or null for none.</param>
    /// <param name="mapScale">
    /// The map's scale, for a map grid: its lines are generated for a scale, and only with the scale are they the
    /// lines on the screen. Without it a grid is not snapped to.
    /// </param>
    public void EnsureFor(BoundingBox extent, IReadOnlyList<VectorLayer> layers, IReadOnlyList<DrawingItemLayer>? drawings = null, double? mapScale = null)
    {
        if (_requestedExtent is { } requested && requested.Equals(extent))
            return;

        _requestedExtent = extent;

        _ = BuildAsync(++_version, extent, layers, drawings ?? Array.Empty<DrawingItemLayer>(), mapScale);
    }

    private async Task BuildAsync(int version, BoundingBox extent, IReadOnlyList<VectorLayer> layers, IReadOnlyList<DrawingItemLayer> drawings, double? mapScale)
    {
        try
        {
            var padded = Padded(extent);
            var query = padded.AsGeometry<Point>(SridHelper.WebMercator);

            var geometries = new List<Geometry<Point>?>();
            var sources = new List<VectorLayer>();
            var vertices = 0;
            var isComplete = true;

            // drawings are in memory: no read to wait for
            foreach (var drawing in drawings)
            {
                var geometry = ToWebMercator(drawing.Geometry);

                if (geometry is null || !geometry.GetBoundingBox().Intersects(padded))
                    continue;

                vertices += geometry.TotalNumberOfPoints;

                if (vertices > MaxVertices)
                {
                    Finish(version, null, Array.Empty<Geometry<Point>?>(), Array.Empty<VectorLayer>(), isOverLimit: true, isComplete);
                    return;
                }

                geometries.Add(geometry);
                sources.Add(drawing);
            }

            foreach (var layer in layers)
            {
                if (layer.DataSource is { IsInitializing: true })
                {
                    // try again on the next request instead of keeping a cache without this layer
                    isComplete = false;
                    continue;
                }

                // A map grid is asked as the map asks it (the view itself, at its scale) and for its lines only: for
                // another extent or without a scale it gives lines at another spacing, which are not on the screen,
                // and its collar, ticks and value points are not things to snap to.
                if (layer.DataSource is MapGridDataSource grid)
                {
                    foreach (var line in mapScale is { } scale ? grid.GetDrawnLines(scale, extent) : Array.Empty<Geometry<Point>>())
                    {
                        vertices += line.TotalNumberOfPoints;

                        if (vertices > MaxVertices)
                        {
                            Finish(version, null, Array.Empty<Geometry<Point>?>(), Array.Empty<VectorLayer>(), isOverLimit: true, isComplete);
                            return;
                        }

                        geometries.Add(line);
                        sources.Add(layer);
                    }

                    continue;
                }

                // A Live layer is asked for a box, as the map asks when it draws: that loads the view's tiles and
                // returns what is loaded. Asked with a geometry it would fetch everything in the view from the server
                // when a tile is incomplete (meant for small identify boxes). Other layers are asked with a geometry,
                // the path that applies a layer's filter geometry.
                var set = MapLayerFeatureSource.IsLiveLayer(layer) && layer.DataSource is IVectorDataSource live
                    ? await live.GetAsFeatureSetAsync(padded)
                    : await layer.GetFeaturesAsync(query);

                if (version != _version)
                    return;

                foreach (var feature in set?.Features ?? Array.Empty<Feature<Point>>())
                {
                    var geometry = ToWebMercator(feature.TheGeometry);

                    if (geometry is null)
                        continue;

                    vertices += geometry.TotalNumberOfPoints;

                    if (vertices > MaxVertices)
                    {
                        Finish(version, null, Array.Empty<Geometry<Point>?>(), Array.Empty<VectorLayer>(), isOverLimit: true, isComplete);
                        return;
                    }

                    geometries.Add(geometry);
                    sources.Add(layer);
                }
            }

            var index = await Task.Run(() => new SnapIndex<Point>(geometries));

            Finish(version, index, geometries, sources, isOverLimit: false, isComplete);
        }
        catch (Exception)
        {
            // snapping is a help, never a reason for drawing to fail: without an index the point is placed as clicked.
            // Not retried for this extent, so a failing layer is not read again on every mouse move.
            Finish(version, null, Array.Empty<Geometry<Point>?>(), Array.Empty<VectorLayer>(), isOverLimit: false, isComplete: true);
        }
    }

    private void Finish(int version, SnapIndex<Point>? index, IReadOnlyList<Geometry<Point>?> geometries, IReadOnlyList<VectorLayer> sources, bool isOverLimit, bool isComplete)
    {
        if (version != _version)
            return;

        Index = index;
        Geometries = geometries;
        Sources = sources;
        IsOverLimit = isOverLimit;

        // the version is the newest one, so the requested extent is the one this build was for
        _builtExtent = index is not null && isComplete ? _requestedExtent : null;

        if (!isComplete)
            _requestedExtent = null;

        Built?.Invoke();
    }

    private static Geometry<Point>? ToWebMercator(Geometry<Point>? geometry)
    {
        if (geometry is null || geometry.IsNullOrEmpty())
            return null;

        if (geometry.Srid == SridHelper.WebMercator || geometry.Srid == SridHelper.EsriWebMercator || geometry.Srid == 0)
            return geometry;

        if (geometry.Srid == SridHelper.GeodeticWGS84)
            return geometry.Transform(MapProjects.GeodeticWgs84ToWebMercator, SridHelper.WebMercator);

        return null;
    }

    private static BoundingBox Padded(BoundingBox extent)
    {
        var dx = extent.Width * ExtentPadding;
        var dy = extent.Height * ExtentPadding;

        return new BoundingBox(extent.XMin - dx, extent.YMin - dy, extent.XMax + dx, extent.YMax + dy);
    }
}
