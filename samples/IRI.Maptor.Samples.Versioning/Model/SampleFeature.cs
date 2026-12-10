using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Samples.Versioning.Model;

/// <summary>
/// What every feature table of the sample has: the columns the versioning services rely on by name
/// (<c>Id</c>, <c>SHAPE</c>, <c>RowVersion</c>) and the audit columns a commit stamps with the editor.
/// </summary>
public abstract class SampleFeature
{
    public int Id { get; set; }

    public Geometry<Point>? SHAPE { get; set; }

    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public int? CreatedById { get; set; }

    public string? CreatedByFullName { get; set; }

    public DateTime? CreatedAt { get; set; }

    public int? LastUpdatedById { get; set; }

    public string? LastUpdatedByFullName { get; set; }

    public DateTime? LastUpdatedAt { get; set; }
}

/// <summary>A water main (line). The versioned layer of the sample.</summary>
public class WaterPipe : SampleFeature
{
    public string Name { get; set; } = string.Empty;

    public int DiameterMm { get; set; }

    public string? Material { get; set; }

    public double? PressureBar { get; set; }

    public DateTime? InstalledAt { get; set; }

    public bool IsActive { get; set; }
}

/// <summary>A pump station (point). Registered for versioning but left switched off: an ordinary layer.</summary>
public class PumpStation : SampleFeature
{
    public string Name { get; set; } = string.Empty;

    public double CapacityLps { get; set; }

    public string? Status { get; set; }
}
