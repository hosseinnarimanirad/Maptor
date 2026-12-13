using System;
using System.IO;
using System.Linq;

namespace IRI.Maptor.Presentation.Core.TileServices;

/// <summary>
/// A base map that is not built in: it is named by two plain names (who publishes it, and the map) instead of
/// resource keys, and its type is <see cref="BaseMapType.Custom"/>. Where its tiles come from is up to the derived
/// class (a tile address template, a PMTiles archive).
/// </summary>
public abstract class CustomTileMapProvider : TileMapProvider
{
    private readonly string _providerName;
    private readonly string _mapTypeName;

    /// <param name="providerName">Who publishes the map, as shown to the user ("NASA").</param>
    /// <param name="mapTypeName">The map's own name, as shown to the user ("Blue Marble").</param>
    protected CustomTileMapProvider(string providerName, string mapTypeName)
        // checked before the base runs: it listens for language changes, and a provider left half made by a throw
        // here would still be called on the next switch, with no names
        : base(BaseMapType.Custom, NotEmpty(providerName, "The provider name is empty.", nameof(providerName)),
               NotEmpty(mapTypeName, "The map name is empty.", nameof(mapTypeName)), null, null)
    {
        _providerName = providerName.Trim();
        _mapTypeName = mapTypeName.Trim();
    }

    public override string Provider => _providerName;

    public override string MapType => _mapTypeName;

    // these two name the tile cache's folders and the local network address, so they must be valid folder names
    public override string ProviderEn => ToFolderName(_providerName);

    public override string MapTypeEn => ToFolderName(_mapTypeName);

    private static string NotEmpty(string name, string message, string parameter)
        => string.IsNullOrWhiteSpace(name) ? throw new ArgumentException(message, parameter) : name;

    private static string ToFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();

        var result = new string(name.Select(c => invalid.Contains(c) || c == '.' ? '_' : c).ToArray()).Trim();

        return result.Length == 0 ? "_" : result;
    }
}
