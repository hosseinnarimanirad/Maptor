using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.TileServices;
using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Core.Data;

public interface IBaseMapSettings
{
    string BaseMapCacheDirectory { get; set; }
    bool IsBaseMapCacheEnabled { get; set; }

    double BaseMapOpacity { get; set; }

    string? LocalNetworkUrl { get; set; }

    /// <summary>How the base maps are laid out on the local network server: a folder of tiles or one PMTiles archive per map.</summary>
    LocalNetworkTileLayout LocalNetworkTileLayout { get; set; }
    string? ProxyAppUrl { get; set; }

    TileMapAccessMode SelectedTileMapAccessMode { get; set; }

    List<TileMapProvider> MapProviders { get; set; }

    BaseMapType InitialBaseMap { get; set; }
}