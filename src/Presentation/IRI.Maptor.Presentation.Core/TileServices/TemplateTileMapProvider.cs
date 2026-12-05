using System;
using System.Globalization;

using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// A base map described by data instead of code: two names and a <see cref="TileUrlTemplate"/>. It behaves like the
/// built-in base maps (same pickers, same tile cache, same internet / local network / proxy modes); only where its
/// names and its tile addresses come from differs.
/// </summary>
public sealed class TemplateTileMapProvider : CustomTileMapProvider
{
    private readonly TileUrlTemplate _template;

    private string? _proxyAppBaseUrl;

    /// <param name="providerName">Who publishes the map, as shown to the user ("NASA").</param>
    /// <param name="mapTypeName">The map's own name, as shown to the user ("Blue Marble").</param>
    public TemplateTileMapProvider(string providerName, string mapTypeName, TileUrlTemplate template)
        : base(providerName, mapTypeName)
    {
        _template = template ?? throw new ArgumentNullException(nameof(template));
    }

    public TileUrlTemplate Template => _template;

    public override void ChangeMode(TileMapAccessMode newMode, string? localNetworkBaseUrl, string? proxyAppBaseUrl, LocalNetworkTileLayout localNetworkLayout)
    {
        _proxyAppBaseUrl = proxyAppBaseUrl;

        base.ChangeMode(newMode, localNetworkBaseUrl, proxyAppBaseUrl, localNetworkLayout);
    }

    public override string? GetUrl(TileInfo tile)
    {
        switch (Mode)
        {
            case TileMapAccessMode.Internet:
                return _template.GetUrl(tile);

            case TileMapAccessMode.ProxyApp:
                // the same request as TileServiceUrlStrategy_ProxyApp makes for the built-in base maps
                var encodedUrl = Uri.EscapeDataString(_template.GetUrl(tile));
                var z = tile.ZoomLevel.ToString(CultureInfo.InvariantCulture);
                var x = tile.ColumnNumber.ToString(CultureInfo.InvariantCulture);
                var y = tile.RowNumber.ToString(CultureInfo.InvariantCulture);

                return $"{_proxyAppBaseUrl}/api/tile?url={encodedUrl}&provider={Uri.EscapeDataString(ProviderEn)}&mapType={Uri.EscapeDataString(MapTypeEn)}&z={z}&x={x}&y={y}";

            default:
                // local network: the folder layout of the built-in base maps, under this map's two names
                return base.GetUrl(tile);
        }
    }
}
