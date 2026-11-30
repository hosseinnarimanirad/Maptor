using System.IO;
using IRI.Maptor.Core.Spatial.IO.VectorTiles;

namespace IRI.Maptor.Core.Spatial.IO.CesiumTerrain;

/// <summary>
/// The bytes of a terrain tile, ready to parse. Terrain servers, and tile sets saved from them, usually
/// hold gzip-compressed tiles; a tile that starts with the gzip signature is unzipped here.
/// </summary>
internal static class TerrainTileBytes
{
    public static byte[] Read(string filePath) => Unzip(File.ReadAllBytes(filePath));

    public static byte[] Read(Stream stream)
    {
        using var buffer = new MemoryStream();

        stream.CopyTo(buffer);

        return Unzip(buffer.ToArray());
    }

    // the same signature check and inflate that vector tiles use
    private static byte[] Unzip(byte[] bytes) => MvtDecompressionHelper.Decompress(bytes);
}
