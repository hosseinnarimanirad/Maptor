using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Spatial.IO.PmTiles;
using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// Base map tiles from one PMTiles archive: a file (local or on a share) or an http(s) address read with range
/// requests. When the archive is replaced while it is in use (a new file swapped in on the server), the next tile
/// reads it again from the start, once, so the new file is shown without restarting the application.
/// </summary>
public sealed class PmTilesTileSource : ITileByteSource
{
    private readonly string _pathOrUrl;
    private readonly HttpClient? _client;
    private readonly bool _ownsClient;
    private readonly object _lock = new();

    private PmTilesReader? _reader;
    private bool _disposed;

    /// <param name="pathOrUrl">A file path, or an http or https address of the archive.</param>
    /// <param name="client">For an address: the client to read with; the source does not dispose it. When null, the
    /// source makes and owns one.</param>
    public PmTilesTileSource(string pathOrUrl, HttpClient? client = null)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl))
            throw new ArgumentException("The archive path or address is empty.", nameof(pathOrUrl));

        _pathOrUrl = pathOrUrl.Trim();

        if (IsAddress(_pathOrUrl))
        {
            _ownsClient = client is null;
            _client = client ?? new HttpClient();
        }
    }

    public string Description => _pathOrUrl;

    /// <summary>The archive's kind of tiles, once its header has been read; null before.</summary>
    public PmTilesTileType? TileType
    {
        get
        {
            lock (_lock)
            {
                return _reader?.Header is { } header ? header.TileType : null;
            }
        }
    }

    public async Task<byte[]?> GetTileAsync(TileInfo tile, CancellationToken cancellationToken = default)
    {
        var reader = CurrentReader();

        try
        {
            return await ReadAsync(reader, tile, cancellationToken).ConfigureAwait(false);
        }
        catch (PmTilesSourceChangedException)
        {
            // the file was replaced: read the new one from the start, once
            return await ReadAsync(Reopen(reader), tile, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<byte[]?> ReadAsync(PmTilesReader reader, TileInfo tile, CancellationToken cancellationToken)
    {
        // PMTiles numbers tiles as XYZ, rows from the top: the same as TileInfo
        var result = await reader.GetTileAsync(tile.ZoomLevel, tile.ColumnNumber, tile.RowNumber, decompress: true, cancellationToken).ConfigureAwait(false);

        return result?.Content.ToArray();
    }

    private PmTilesReader CurrentReader()
    {
        lock (_lock)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PmTilesTileSource));

            return _reader ??= Open();
        }
    }

    /// <summary>Opens the archive again, unless another thread already did since <paramref name="stale"/> failed.</summary>
    private PmTilesReader Reopen(PmTilesReader stale)
    {
        lock (_lock)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PmTilesTileSource));

            if (ReferenceEquals(_reader, stale))
            {
                // tiles of the old reader that are still on their way finish or fail on their own
                _reader = Open();

                _ = stale.DisposeAsync();
            }

            return _reader!;
        }
    }

    private PmTilesReader Open()
    {
        IPmTilesStreamSource bytes = IsAddress(_pathOrUrl)
            ? new HttpPmTilesRangeReader(_client!, new Uri(_pathOrUrl))
            : new FilePmTilesRangeReader(_pathOrUrl);

        return new PmTilesReader(bytes);
    }

    private static bool IsAddress(string pathOrUrl) =>
        Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    public void Dispose()
    {
        PmTilesReader? reader;

        lock (_lock)
        {
            if (_disposed)
                return;

            _disposed = true;

            reader = _reader;
            _reader = null;
        }

        reader?.DisposeAsync().AsTask().GetAwaiter().GetResult();

        if (_ownsClient)
            _client!.Dispose();
    }
}
