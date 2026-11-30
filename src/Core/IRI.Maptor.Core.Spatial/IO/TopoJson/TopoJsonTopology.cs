using System.Text.Json.Serialization;

namespace IRI.Maptor.Core.Spatial.IO.TopoJson;

/// <summary>
/// TopoJSON Topology - the root object
/// </summary>
public class TopoJsonTopology
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "Topology";

    /// <summary>
    /// Named geometry objects
    /// </summary>
    [JsonPropertyName("objects")]
    public Dictionary<string, TopoJsonGeometry> Objects { get; set; } = new();

    /// <summary>
    /// Array of arcs (line segments). With a <see cref="Transform"/> (a quantized topology) the positions are
    /// whole numbers, each one the difference from the position before it; without one they are the
    /// coordinates themselves, decimals included.
    /// </summary>
    [JsonPropertyName("arcs")]
    public List<List<double[]>> Arcs { get; set; } = new();

    /// <summary>
    /// Optional transform for quantized coordinates
    /// </summary>
    [JsonPropertyName("transform")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TopoJsonTransform? Transform { get; set; }

    /// <summary>
    /// Optional bounding box [minX, minY, maxX, maxY]
    /// </summary>
    [JsonPropertyName("bbox")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double[]? BBox { get; set; }
}

