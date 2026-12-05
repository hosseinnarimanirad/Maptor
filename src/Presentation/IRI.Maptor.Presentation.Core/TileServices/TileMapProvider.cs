using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Core.TileServices;

public class TileMapProvider : ValueObjectNotifier, IDisposable
{
    TileServiceUrlStrategy _urlStrategy;

    public BaseMapType Type { get; set; }

    public string FullName => $"{ProviderEn}-{MapTypeEn}";

    public string Title { get { return $"{Provider}-{MapType}"; } }

    private string _providerResourceKey { get; set; }
    public virtual string Provider => LocalizationManager.Instance[_providerResourceKey];
    public virtual string ProviderEn => LocalizationManager.Instance.GetDefaultValue(_providerResourceKey);


    private string _mapTypeResourceKey { get; set; }
    public virtual string MapType => LocalizationManager.Instance[_mapTypeResourceKey];
    public virtual string MapTypeEn => LocalizationManager.Instance.GetDefaultValue(_mapTypeResourceKey);


    private byte[]? _thumbnail;
    public byte[]? Thumbnail
    {
        get { return _thumbnail; }
        protected set
        {
            _thumbnail = value;
            RaisePropertyChanged();
        }
    }

    private byte[]? _thumbnail72;
    public byte[]? Thumbnail72
    {
        get { return _thumbnail72; }
        set
        {
            _thumbnail72 = value;
            RaisePropertyChanged();
        }
    }

    public TileMapAccessMode Mode { get; protected set; } = TileMapAccessMode.Internet;

    //in the case of google traffic map, caching should be avoided
    public bool AllowCache { get; set; } = true;

    /// <summary>
    /// Set when the provider gives tile bytes itself (a PMTiles archive) instead of tile addresses; the base map
    /// layer then asks it and not <see cref="GetUrl"/>. Null for every provider that downloads its tiles.
    /// </summary>
    public ITileByteSource? TileSource
    {
        get => _ownTileSource ?? _localNetworkArchive;
        protected set => _ownTileSource = value;
    }

    // the provider's own bytes (a PMTiles provider), never replaced by an access mode
    private ITileByteSource? _ownTileSource;

    // the archive of this base map on the local network server, in the PMTiles layout
    private PmTilesTileSource? _localNetworkArchive;

    private static readonly Lazy<System.Net.Http.HttpClient> _localNetworkClient = new(() =>
    {
        // as the map's own tile client without a proxy: a LAN server is reached directly
        var client = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false, Proxy = null })
        {
            Timeout = TimeSpan.FromSeconds(15),
        };

        client.DefaultRequestHeaders.Add("User-Agent", "app!");

        return client;
    });

    /// <summary>
    /// The address of a base map's archive on the local network server in the PMTiles layout:
    /// <c>{server}/{provider}/{map}.pmtiles</c>, the same two names as the folder layout, escaped.
    /// </summary>
    public static string GetLocalNetworkArchiveAddress(string localNetworkBaseUrl, string providerEn, string mapTypeEn) =>
        $"{localNetworkBaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(providerEn)}/{Uri.EscapeDataString(mapTypeEn)}.pmtiles";

    protected TileMapProvider(TileMapProvider mapProvider)
        : this(mapProvider.Type, mapProvider._providerResourceKey, mapProvider._mapTypeResourceKey, mapProvider.Thumbnail, mapProvider.Thumbnail72, mapProvider.Mode)
    {
    }

    protected TileMapProvider(
        BaseMapType baseMapType,
        string providerResourceKey,
        string mapTypeResourceKey,
        byte[]? thumbnail,
        byte[]? thumbnail72,
        TileMapAccessMode mode = TileMapAccessMode.Internet)
    {
        _urlStrategy = new TileServiceUrlStrategy_Web(providerResourceKey, mapTypeResourceKey);

        _providerResourceKey = providerResourceKey;
        _mapTypeResourceKey = mapTypeResourceKey;
        _thumbnail = thumbnail;
        _thumbnail72 = thumbnail72;

        Mode = mode;
        Type = baseMapType;

        LocalizationManager.Instance.LanguageChanged -= Instance_LanguageChanged;
        LocalizationManager.Instance.LanguageChanged += Instance_LanguageChanged;
    }

    private void Instance_LanguageChanged()
    {
        RaisePropertyChanged(nameof(Provider));
        RaisePropertyChanged(nameof(MapType));
        RaisePropertyChanged(nameof(Title));
    }

    // a provider with its own bytes reads a file or a LAN server, never the internet
    public bool ShouldBeConnectedToInternet() => Mode == TileMapAccessMode.Internet && TileSource is null;

    public override string ToString() => Title;

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Type;
        yield return ProviderEn;
        yield return MapTypeEn;
    }


    public virtual string? GetUrl(TileInfo tile) => _urlStrategy.GetUrl(tile);

    public bool Is(string? fullName) => !string.IsNullOrWhiteSpace(fullName) && FullName.EqualsIgnoreCase(fullName);

    // this is the set strategy method for TileMapProvider as the Context of the TileServiceUrlStrategy
    public void ChangeMode(TileMapAccessMode newMode, string? localNetworkBaseUrl, string? proxyAppBaseUrl)
        => ChangeMode(newMode, localNetworkBaseUrl, proxyAppBaseUrl, LocalNetworkTileLayout.Folder);

    /// <param name="localNetworkLayout">For <see cref="TileMapAccessMode.LocalNetwork"/>: a folder of tiles or one
    /// PMTiles archive per base map on the server. In the PMTiles layout the provider reads its tiles through
    /// <see cref="TileSource"/>.</param>
    public virtual void ChangeMode(TileMapAccessMode newMode, string? localNetworkBaseUrl, string? proxyAppBaseUrl, LocalNetworkTileLayout localNetworkLayout)
    {
        // tiles still on their way from the old archive end blank; the map redraws after a mode change
        _localNetworkArchive?.Dispose();
        _localNetworkArchive = null;

        if (newMode == TileMapAccessMode.LocalNetwork &&
            localNetworkLayout == LocalNetworkTileLayout.PmTiles &&
            !string.IsNullOrWhiteSpace(localNetworkBaseUrl))
        {
            _localNetworkArchive = new PmTilesTileSource(
                GetLocalNetworkArchiveAddress(localNetworkBaseUrl!, ProviderEn, MapTypeEn),
                _localNetworkClient.Value);
        }

        //if (this.Mode == newMode)
        //    return;

        Mode = newMode;

        switch (newMode)
        {
            case TileMapAccessMode.Internet:
                _urlStrategy = new TileServiceUrlStrategy_Web(_providerResourceKey, _mapTypeResourceKey);
                break;

            case TileMapAccessMode.LocalNetwork:
                _urlStrategy = new TileServiceUrlStrategy_LocalNetwork(localNetworkBaseUrl!, ProviderEn, MapTypeEn);
                break;

            case TileMapAccessMode.ProxyApp:
                _urlStrategy = new TileServiceUrlStrategy_ProxyApp(proxyAppBaseUrl!, _providerResourceKey, _mapTypeResourceKey);
                break;

            default:
                throw new NotImplementedException("TileMapProvider > ChangeMode!");
        }
    }


    #region Static Factory Methods

    public static TileMapProvider Create(BaseMapType type, string providerResourceKey, string mapTypeResourceKey, byte[]? thumbnail, byte[]? thumbnail72)
    {
        return new TileMapProvider(type, providerResourceKey, mapTypeResourceKey, thumbnail, thumbnail72);
    }

    public static TileMapProvider CreateLocalNetwork(BaseMapType type, string providerResourceKey, string mapTypeResourceKey, byte[]? thumbnail, byte[]? thumbnail72, Func<TileInfo, string> intranetUrlFunc)
    {
        return new TileMapProvider(type, providerResourceKey, mapTypeResourceKey, thumbnail, thumbnail72, TileMapAccessMode.LocalNetwork)
        {
            _urlStrategy = new TileServiceUrlStrategy_LocalNetwork(intranetUrlFunc),
        };
    }

    #endregion

    #region IDispose

    private bool _disposed = false;

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                // Dispose managed resources
                LocalizationManager.Instance.LanguageChanged -= Instance_LanguageChanged;

                _ownTileSource?.Dispose();
                _localNetworkArchive?.Dispose();
            }

            // Dispose unmanaged resources here if any
            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    #endregion
}