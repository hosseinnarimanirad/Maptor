using System.Text.Json;
using System.Text.Json.Serialization;

namespace IRI.Maptor.Core.GeoParquet;

/// <summary>
/// Represents GeoParquet metadata structure according to GeoParquet 1.1 specification
/// </summary>
public class GeoParquetMetadata
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.1.0";

    [JsonPropertyName("primary_column")]
    public string PrimaryColumn { get; set; } = "geometry";

    [JsonPropertyName("columns")]
    public Dictionary<string, GeometryColumnMetadata> Columns { get; set; } = new();

    public static GeoParquetMetadata Create(string primaryColumn, int srid, string[]? geometryTypes = null, double[]? bbox = null)
    {
        var metadata = new GeoParquetMetadata
        {
            PrimaryColumn = primaryColumn
        };

        metadata.Columns[primaryColumn] = new GeometryColumnMetadata
        {
            Encoding = "WKB",
            GeometryTypes = geometryTypes ?? Array.Empty<string>(),
            Crs = CrsFor(srid),
            Bbox = bbox
        };

        return metadata;
    }

    /// <summary>
    /// The <c>crs</c> value for an SRID. WGS 84 (4326) leaves it out, which the specification reads as
    /// OGC:CRS84 (longitude, latitude), the axis order Maptor uses. An unknown SRID (0 or less) writes an
    /// explicit <c>null</c>, the specification's "no CRS". Other SRIDs write <c>"EPSG:n"</c>: the specification
    /// asks for a full PROJJSON definition, which Maptor cannot produce, and GDAL and pyproj both read the code.
    /// </summary>
    private static JsonElement? CrsFor(int srid)
    {
        if (srid == 4326)
            return null;

        using var document = JsonDocument.Parse(srid > 0 ? $"\"EPSG:{srid}\"" : "null");

        return document.RootElement.Clone();
    }
}

/// <summary>
/// Metadata for a geometry column in GeoParquet
/// </summary>
public class GeometryColumnMetadata
{
    [JsonPropertyName("encoding")]
    public string Encoding { get; set; } = "WKB";

    [JsonPropertyName("geometry_types")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? GeometryTypes { get; set; }

    /// <summary>
    /// PROJJSON object, <c>null</c> (unknown CRS), or a string such as <c>"EPSG:32639"</c> (accepted on read);
    /// left out means OGC:CRS84.
    /// </summary>
    [JsonPropertyName("crs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Crs { get; set; }

    [JsonPropertyName("bbox")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double[]? Bbox { get; set; }

    [JsonPropertyName("edges")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Edges { get; set; }

    [JsonPropertyName("orientation")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Orientation { get; set; }
}

