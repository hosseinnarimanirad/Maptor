using System;
using System.Globalization;
using System.IO;
using System.Linq;

using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// A base map described by data instead of code: two names and a <see cref="TileUrlTemplate"/>. It behaves like the
/// built-in base maps (same pickers, same tile cache, same internet / local network / proxy modes); only where its
/// names and its tile addresses come from differs.
/// </summary>
public sealed class TemplateTileMapProvider : TileMapProvider
{
    private readonly string _providerName;
    private readonly string _mapTypeName;
    private readonly TileUrlTemplate _template;

    private string? _proxyAppBaseUrl;

    /// <param name="providerName">Who publishes the map, as shown to the user ("NASA").</param>
    /// <param name="mapTypeName">The map's own name, as shown to the user ("Blue Marble").</param>
    public TemplateTileMapProvider(string providerName, string mapTypeName, TileUrlTemplate template)
        : base(BaseMapType.Custom, providerName, mapTypeName, null, null)
    {
        if (string.IsNullOrWhiteSpace(providerName))
            throw new ArgumentException("The provider name is empty.", nameof(providerName));

        if (string.IsNullOrWhiteSpace(mapTypeName))
            throw new ArgumentException("The map name is empty.", nameof(mapTypeName));

        _providerName = providerName.Trim();
        _mapTypeName = mapTypeName.Trim();
        _template = template ?? throw new ArgumentNullException(nameof(template));
    }

    public TileUrlTemplate Template => _template;

    public override string Provider => _providerName;

    public override string MapType => _mapTypeName;

    // these two name the tile cache's folders and the local network address, so they must be valid folder names
    public override string ProviderEn => ToFolderName(_providerName);

    public override string MapTypeEn => ToFolderName(_mapTypeName);

    public override void ChangeMode(TileMapAccessMode newMode, string? localNetworkBaseUrl, string? proxyAppBaseUrl)
    {
        _proxyAppBaseUrl = proxyAppBaseUrl;

        base.ChangeMode(newMode, localNetworkBaseUrl, proxyAppBaseUrl);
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

    private static string ToFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();

        var result = new string(name.Select(c => invalid.Contains(c) || c == '.' ? '_' : c).ToArray()).Trim();

        return result.Length == 0 ? "_" : result;
    }
}
