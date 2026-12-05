using System;
using System.IO;
using System.Net.Http;

using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// A base map read from one PMTiles archive (raster tiles: PNG, JPEG or WebP), on the disk or on a web server. It
/// gives tile bytes itself (<see cref="TileMapProvider.TileSource"/>), so it has no tile address, uses no disk cache
/// (the archive is as quick as the cache) and does not need the internet.
/// </summary>
public sealed class PmTilesTileMapProvider : CustomTileMapProvider
{
    /// <param name="providerName">Who publishes the map, as shown to the user.</param>
    /// <param name="mapTypeName">The map's own name, as shown to the user.</param>
    /// <param name="pathOrUrl">A file path, or an http or https address of the archive.</param>
    /// <param name="client">For an address: the client to read with (not disposed by the provider); null makes one.</param>
    public PmTilesTileMapProvider(string providerName, string mapTypeName, string pathOrUrl, HttpClient? client = null)
        : base(providerName, mapTypeName)
    {
        TileSource = new PmTilesTileSource(pathOrUrl, client);

        AllowCache = false;
    }

    /// <summary>
    /// A base map named after the archive's file: "PMTiles" and the file name without its extension
    /// ("world.pmtiles" → "PMTiles-world").
    /// </summary>
    public static PmTilesTileMapProvider FromFile(string path, HttpClient? client = null)
    {
        var name = Path.GetFileNameWithoutExtension(path);

        return new PmTilesTileMapProvider("PMTiles", string.IsNullOrWhiteSpace(name) ? "archive" : name, path, client);
    }

    /// <summary>The archive gives the bytes; there is no address to download.</summary>
    public override string? GetUrl(TileInfo tile) => null;
}
