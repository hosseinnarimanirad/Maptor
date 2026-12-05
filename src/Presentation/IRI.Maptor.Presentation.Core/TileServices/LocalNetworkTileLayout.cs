namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>How the base maps are laid out on the local network server (<see cref="TileMapAccessMode.LocalNetwork"/>).</summary>
public enum LocalNetworkTileLayout
{
    /// <summary>A folder of tile images per base map: <c>{server}/{provider}/{map}/{z}/{row}/{row}_{column}.png</c>.</summary>
    Folder = 0,

    /// <summary>One PMTiles archive per base map, read with range requests: <c>{server}/{provider}/{map}.pmtiles</c>.</summary>
    PmTiles = 1,
}
