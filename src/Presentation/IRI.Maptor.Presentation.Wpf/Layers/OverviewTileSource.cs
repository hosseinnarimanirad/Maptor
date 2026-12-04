using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>
/// The pictures of base map tiles for an overview map. A tile comes from the same place as the main map's (the
/// tile cache on disk, else the provider, through <see cref="TileServiceLayer"/>) and is then kept in memory, as an
/// overview shows the same few tiles again and again. It only gets pictures; it does not place them.
/// </summary>
public sealed class OverviewTileSource
{
    // an overview shows about four tiles at a time; this is many views' worth
    private const int MaxKept = 96;

    private readonly MapViewModelBase _map;
    private readonly Dictionary<TileInfo, ImageSource> _kept = new();

    private TileMapProvider? _provider;
    private TileServiceLayer? _layer;

    public OverviewTileSource(MapViewModelBase map)
    {
        _map = map;
    }

    /// <summary>The picture of <paramref name="tile"/> on <paramref name="provider"/>, or null when there is none.</summary>
    public async Task<ImageSource?> GetAsync(TileMapProvider provider, TileInfo tile)
    {
        var layer = LayerOf(provider);

        if (_kept.TryGetValue(tile, out var kept))
            return kept;

        // follows the connection as the main map's layer does
        layer.IsOffline = !_map.IsConnected;

        var image = await layer.GetTileAsync(tile, _map.HttpClient);

        // the provider was changed while this tile was on its way: it is not a tile of the new one
        if (!ReferenceEquals(layer, _layer) || !image.IsValid)
            return null;

        var picture = ImageUtility.CreateBitmapImage(image.Image);

        if (picture is null)
            return null;

        if (picture.CanFreeze && !picture.IsFrozen)
            picture.Freeze();

        if (_kept.Count >= MaxKept)
            _kept.Clear();

        _kept[tile] = picture;

        return picture;
    }

    // one tile layer per provider, set up as the map sets up its own (MapViewer.SetTileService), but not on the map
    private TileServiceLayer LayerOf(TileMapProvider provider)
    {
        if (_layer is not null && ReferenceEquals(provider, _provider))
            return _layer;

        _kept.Clear();

        var settings = _map.BaseMapSettings;

        var layer = new TileServiceLayer(provider, 1, settings?.GetLocalFileName);

        if (settings is { IsBaseMapCacheEnabled: true } && IOHelper.TryCreateDirectory(settings.BaseMapCacheDirectory))
            layer.EnableCaching(settings.BaseMapCacheDirectory);

        _provider = provider;
        _layer = layer;

        return layer;
    }
}
