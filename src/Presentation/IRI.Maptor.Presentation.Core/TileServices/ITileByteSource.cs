using System;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// Gives the bytes of base map tiles itself, instead of an address to download them from (a PMTiles archive on the
/// disk or on a LAN server). Called from many threads at once, as a map fetches the tiles of a view in parallel.
/// </summary>
public interface ITileByteSource : IDisposable
{
    /// <summary>The tile's image bytes, or null when the source has no such tile (a missing tile stays blank).</summary>
    Task<byte[]?> GetTileAsync(TileInfo tile, CancellationToken cancellationToken = default);

    /// <summary>Where the tiles come from, for messages: a file path or an address.</summary>
    string Description { get; }
}
