using System.Linq;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;

namespace IRI.Maptor.Core.Spatial.Importing;

/// <summary>What a check found about a row that fits the layer's fields.</summary>
public enum ImportCheckKind
{
    /// <summary>The shape has a problem that cannot be repaired, or repairing leaves nothing. The row cannot be added.</summary>
    InvalidGeometry,

    /// <summary>The shape had problems and was repaired; the row is added with the repaired shape.</summary>
    RepairedGeometry,

    /// <summary>An earlier row of the file has the same shape.</summary>
    DuplicateInFile,

    /// <summary>A feature of the layer has the same shape.</summary>
    DuplicateInLayer,
}

/// <summary>One finding of a check on a candidate.</summary>
public class ImportCheck
{
    public ImportCheck(ImportCheckKind kind, IReadOnlyList<GeometryIssueKind>? geometryIssues = null, int? otherRowNumber = null, int? layerFeatureId = null)
    {
        Kind = kind;
        GeometryIssues = geometryIssues ?? new List<GeometryIssueKind>();
        OtherRowNumber = otherRowNumber;
        LayerFeatureId = layerFeatureId;
    }

    public ImportCheckKind Kind { get; }

    /// <summary>The row cannot be added; every other finding is a warning the user may accept.</summary>
    public bool IsBlocking => Kind == ImportCheckKind.InvalidGeometry;

    /// <summary>The shape's problems, for <see cref="ImportCheckKind.InvalidGeometry"/> and <see cref="ImportCheckKind.RepairedGeometry"/>.</summary>
    public IReadOnlyList<GeometryIssueKind> GeometryIssues { get; }

    /// <summary>The earlier row with the same shape, for <see cref="ImportCheckKind.DuplicateInFile"/>.</summary>
    public int? OtherRowNumber { get; }

    /// <summary>The layer's feature with the same shape, for <see cref="ImportCheckKind.DuplicateInLayer"/>.</summary>
    public int? LayerFeatureId { get; }

    public override string ToString() => Kind switch
    {
        ImportCheckKind.DuplicateInFile => $"{Kind} (row {OtherRowNumber})",
        ImportCheckKind.DuplicateInLayer => $"{Kind} (feature {LayerFeatureId})",
        _ => $"{Kind} ({string.Join(", ", GeometryIssues)})",
    };
}

/// <summary>
/// One row of the file as the layer would take it: its converted values, its shape in the layer's coordinate system,
/// what stops it or warns about it, and whether the user takes it.
/// </summary>
public class ImportCandidate
{
    private bool _isAccepted;

    public ImportCandidate(int rowNumber, Feature<Point> source, FeatureImportResult result)
    {
        RowNumber = rowNumber;
        Source = source;
        Result = result;
    }

    /// <summary>The row's place in the file, from 1.</summary>
    public int RowNumber { get; }

    /// <summary>The row as the file has it.</summary>
    public Feature<Point> Source { get; }

    /// <summary>The converted values and the reasons the row does not fit the layer's fields.</summary>
    public FeatureImportResult Result { get; }

    /// <summary>The shape in the layer's coordinate system; null for a row that does not fit or has an invalid shape.</summary>
    public Geometry<Point>? Shape { get; internal set; }

    /// <summary>What the checks found: invalid or repaired shapes, duplicates.</summary>
    public List<ImportCheck> Checks { get; } = new List<ImportCheck>();

    /// <summary>The row cannot be added: it does not fit the layer's fields, or a check blocks it.</summary>
    public bool IsBlocked => !Result.Fits || Checks.Any(c => c.IsBlocking);

    /// <summary>The row can be added, but a check has something to say about it.</summary>
    public bool HasWarnings => !IsBlocked && Checks.Count > 0;

    /// <summary>The user's choice to add the row; a blocked row is never accepted.</summary>
    public bool IsAccepted
    {
        get => _isAccepted && !IsBlocked;
        set => _isAccepted = value;
    }

    /// <summary>The feature to add to the layer: the converted values and the shape. Only for a row that is not blocked.</summary>
    public Feature<Point> ToFeature()
    {
        if (IsBlocked)
            throw new System.InvalidOperationException($"Row {RowNumber} cannot be added to the layer.");

        var attributes = new Dictionary<string, object>(Result.Values.Count);

        foreach (var pair in Result.Values)
            attributes[pair.Key] = pair.Value!;

        return new Feature<Point>(Shape!, attributes);
    }
}
