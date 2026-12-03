using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core.TileServices;

namespace IRI.Maptor.Presentation.Blazor.Rendering;

/// <summary>
/// The raster map drawn under the layers: where each tile's picture comes from.
///
/// <para>The host decides the address (a public tile server, its own tile endpoint, a proxy), so
/// the canvas never has to know which networks the browser can reach.</para>
/// </summary>
/// <param name="Key">Tells one base map from another. Tile pictures are cached per key, so two base
/// maps never show each other's tiles.</param>
/// <param name="MakeUrl">Address of one tile's picture, or null when this map has no such tile.</param>
public sealed record MapBaseMap(string Key, Func<TileInfo, string?> MakeUrl)
{
    /// <summary>OpenStreetMap straight from its public server. Needs the internet.</summary>
    public static MapBaseMap OpenStreetMap { get; } = new("osm-street", tile => OsmStreetUrl?.Invoke(tile));

    private static readonly Func<TileInfo, string>? OsmStreetUrl =
        TileMapWebUrlFactory.GetMakeUrlFunc("tile_provider_osm", "tile_mapType_street");
}
