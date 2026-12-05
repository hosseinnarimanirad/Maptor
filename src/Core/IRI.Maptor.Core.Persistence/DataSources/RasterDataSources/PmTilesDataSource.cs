using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Model;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Persistence.Model;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.IO.PmTiles;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Persistence.RasterDataSources;

/// <summary>
/// A PMTiles archive of pictures (PNG, JPEG, WebP, AVIF) on the disk, shown as a raster layer. Opened with
/// <see cref="OpenAsync"/>, which refuses an archive of vector (MVT) tiles. Reads only the tiles a view needs.
/// </summary>
public sealed class PmTilesDataSource : RasterDataSource, IDisposable
{
    /// <summary>The most tiles one view reads; a view that needs more (far below the archive's zoom levels) shows none.</summary>
    public const int MaxTilesPerView = 1024;

    // the edge of the Web Mercator square
    private const double MaxLatitude = 85.05112877822864;

    private readonly PmTilesReader _reader;
    private readonly string _filePath;
    private int _disposed;

    private PmTilesDataSource(string filePath, PmTilesReader reader, string? name)
    {
        _filePath = filePath;
        _reader = reader;

        Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(filePath) : name!;

        WebMercatorExtent = ToWebMercator(GeodeticExtent);
    }

    public override DataSourceKind DataSourceKind => DataSourceKind.PMTiles;

    public override SourceLocation? Location => new FileLocation { Path = _filePath };

    /// <summary>The archive's <c>name</c> from its metadata, else the file name.</summary>
    public string Name { get; }

    public PmTilesTileType TileType => _reader.Header.TileType;

    public int MinZoom => _reader.Header.MinZoom;

    public int MaxZoom => _reader.Header.MaxZoom;

    /// <summary>The area the archive covers, in WGS 84 degrees, from its header.</summary>
    public BoundingBox GeodeticExtent
    {
        get
        {
            var bounds = _reader.Header.Bounds;

            return new BoundingBox(
                bounds.Min.LongitudeE7 / 1e7, bounds.Min.LatitudeE7 / 1e7,
                bounds.Max.LongitudeE7 / 1e7, bounds.Max.LatitudeE7 / 1e7);
        }
    }

    /// <summary>Opens the archive and reads its header and metadata.</summary>
    /// <exception cref="MaptorVectorPmTilesNotSupportedException">The archive holds vector tiles, which cannot be shown yet.</exception>
    public static async Task<PmTilesDataSource> OpenAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var file = new FilePmTilesRangeReader(filePath);
        var reader = new PmTilesReader(file);

        try
        {
            await reader.InitializeAsync(cancellationToken).ConfigureAwait(false);

            if (reader.Header.TileType == PmTilesTileType.VectorMvt)
                throw new MaptorVectorPmTilesNotSupportedException($"'{Path.GetFileName(filePath)}' holds vector tiles (MVT)");

            var name = ReadName(await reader.GetMetadataJsonAsync(cancellationToken).ConfigureAwait(false));

            return new PmTilesDataSource(filePath, reader, name);
        }
        catch
        {
            // the reader closes the file
            await reader.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// The tiles that cover <paramref name="geographicBoundingBox"/> (WGS 84) at the zoom level of
    /// <paramref name="mapScale"/>, kept inside the archive's zoom levels. Missing tiles are left out.
    /// </summary>
    public async Task<List<GeoReferencedImage>> GetTilesAsync(BoundingBox geographicBoundingBox, double mapScale, CancellationToken cancellationToken = default)
    {
        var addresses = GetTileAddresses(geographicBoundingBox, mapScale);

        var tiles = await Task.WhenAll(addresses.Select(async a =>
        {
            var tile = await _reader.GetTileAsync(a.Zoom, a.Column, a.Row, decompress: true, cancellationToken).ConfigureAwait(false);

            return tile is { Content.Length: > 0 }
                ? new GeoReferencedImage(tile.Content.ToArray(), WebMercatorUtility.GetWgs84ImageBoundingBox(a.Row, a.Column, a.Zoom))
                : null;
        })).ConfigureAwait(false);

        return tiles.Where(t => t is not null).ToList()!;
    }

    /// <summary>The tiles a view needs: zoom, column and row (rows counted from the top, as PMTiles does).</summary>
    public List<(int Zoom, int Column, int Row)> GetTileAddresses(BoundingBox geographicBoundingBox, double mapScale)
    {
        var result = new List<(int, int, int)>();

        var extent = GeodeticExtent;

        // only the part of the view the archive covers
        // just inside the date line: the tile numbering takes longitude 180 for -180, column 0
        var xMin = Math.Max(Math.Max(geographicBoundingBox.XMin, extent.XMin), -180);
        var xMax = Math.Min(Math.Min(geographicBoundingBox.XMax, extent.XMax), 180 - 1e-9);
        var yMin = Math.Max(Math.Max(geographicBoundingBox.YMin, extent.YMin), -MaxLatitude);
        var yMax = Math.Min(Math.Min(geographicBoundingBox.YMax, extent.YMax), MaxLatitude);

        if (xMin >= xMax || yMin >= yMax)
            return result;

        var zoom = Math.Max(MinZoom, Math.Min(MaxZoom, WebMercatorUtility.GetZoomLevel(mapScale)));

        var last = (1 << zoom) - 1;

        var lowerLeft = WebMercatorUtility.LatLonToImageNumber(yMin, xMin, zoom);
        var upperRight = WebMercatorUtility.LatLonToImageNumber(yMax, xMax, zoom);

        var columnFrom = Math.Max(0, (int)lowerLeft.X);
        var columnTo = Math.Min(last, (int)upperRight.X);
        var rowFrom = Math.Max(0, (int)upperRight.Y);
        var rowTo = Math.Min(last, (int)lowerLeft.Y);

        if ((long)(columnTo - columnFrom + 1) * (rowTo - rowFrom + 1) > MaxTilesPerView)
        {
            System.Diagnostics.Trace.TraceWarning($"PMTiles: {Name} needs too many tiles at zoom {zoom}; zoom in to see it.");
            return result;
        }

        for (var column = columnFrom; column <= columnTo; column++)
        {
            for (var row = rowFrom; row <= rowTo; row++)
            {
                result.Add((zoom, column, row));
            }
        }

        return result;
    }

    private static string? ReadName(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
            return null;

        try
        {
            using var document = JsonDocument.Parse(metadataJson!);

            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("name", out var name) &&
                   name.ValueKind == JsonValueKind.String
                ? name.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static BoundingBox ToWebMercator(BoundingBox geodetic)
    {
        var yMin = Math.Max(geodetic.YMin, -MaxLatitude);
        var yMax = Math.Min(geodetic.YMax, MaxLatitude);

        if (!(geodetic.XMin < geodetic.XMax) || !(yMin < yMax))
            return BoundingBox.NaN;

        var lowerLeft = MapProjects.GeodeticWgs84ToWebMercator(new Point(geodetic.XMin, yMin));
        var upperRight = MapProjects.GeodeticWgs84ToWebMercator(new Point(geodetic.XMax, yMax));

        return new BoundingBox(lowerLeft.X, lowerLeft.Y, upperRight.X, upperRight.Y);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        // the reader closes the file
        _reader.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public override string ToString() => $"PmTilesDataSource: {Name} ({TileType}, zoom {MinZoom}-{MaxZoom})";
}
