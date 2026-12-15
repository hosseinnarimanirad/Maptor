using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.Importing;

/// <summary>The rows of a file as candidates for a layer, with the report of what did not fit.</summary>
public class LayerImportResult
{
    public LayerImportResult(IReadOnlyList<ImportCandidate> candidates, FeatureImportReport report)
    {
        Candidates = candidates;
        Report = report;
    }

    /// <summary>One candidate per row of the file, in the file's order.</summary>
    public IReadOnlyList<ImportCandidate> Candidates { get; }

    /// <summary>The field problems by kind and field, with examples.</summary>
    public FeatureImportReport Report { get; }

    public int BlockedCount => Candidates.Count(c => c.IsBlocked);

    public int WarningCount => Candidates.Count(c => c.HasWarnings);

    public int AcceptedCount => Candidates.Count(c => c.IsAccepted);
}

/// <summary>
/// Turns the rows of a file into candidates for a layer: every row converted with the mapping
/// (<see cref="FeatureImportConverter"/>), its shape checked and repaired (<see cref="GeometryValidator"/>) and brought
/// to the layer's coordinate system. Nothing is added to the layer here.
/// </summary>
public class LayerImportRun
{
    /// <summary>How many rows are converted between two progress reports (and two looks at the cancellation).</summary>
    public const int ProgressStep = 500;

    private readonly FeatureImportConverter _converter;

    private readonly bool _hasShapes;

    private readonly int _targetSrid;

    /// <param name="mappings">Where every layer field takes its values from.</param>
    /// <param name="options">The converter's options; <see cref="FeatureImportOptions.GeometryCategory"/> is the kind of shape the layer holds.</param>
    /// <param name="targetSrid">The coordinate system of the layer's features (on the map, usually Web Mercator).</param>
    public LayerImportRun(IReadOnlyList<ImportFieldMapping> mappings, FeatureImportOptions options, int targetSrid)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));

        _converter = new FeatureImportConverter(mappings, options);
        _hasShapes = options.GeometryCategory != GeometryCategory.None;
        _targetSrid = targetSrid;
    }

    /// <summary>Mapping mistakes to show before any row is read (<see cref="FeatureImportConverter.GetSetupProblems"/>).</summary>
    public IReadOnlyList<string> GetSetupProblems() => _converter.GetSetupProblems();

    /// <param name="rows">The file's rows: attributes by column name and the shape with its SRID.</param>
    /// <param name="progress">Told the number of rows done, every <see cref="ProgressStep"/> rows and at the end.</param>
    public LayerImportResult Run(IEnumerable<Feature<Point>> rows, CancellationToken cancellationToken = default, IProgress<int>? progress = null)
    {
        if (rows is null)
            throw new ArgumentNullException(nameof(rows));

        var candidates = new List<ImportCandidate>();

        var report = new FeatureImportReport();

        var rowNumber = 0;

        foreach (var row in rows)
        {
            if (rowNumber % ProgressStep == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report(rowNumber);
            }

            rowNumber++;

            var attributes = new Dictionary<string, object?>(row.Attributes?.Count ?? 0);

            if (row.Attributes is not null)
            {
                foreach (var pair in row.Attributes)
                    attributes[pair.Key] = pair.Value;
            }

            var result = _converter.Convert(attributes, row.TheGeometry);

            var candidate = new ImportCandidate(rowNumber, row, result);

            if (result.Fits && _hasShapes)
                SetShape(candidate);

            candidate.IsAccepted = !candidate.IsBlocked;

            report.Add(rowNumber, result);

            candidates.Add(candidate);
        }

        progress?.Report(rowNumber);

        return new LayerImportResult(candidates, report);
    }

    // the converter's shape is in WGS84: checked there (where a longitude or latitude out of range shows), repaired
    // when it can be, then brought to the layer's coordinate system
    private void SetShape(ImportCandidate candidate)
    {
        var shape = candidate.Result.Shape!;

        var validation = GeometryValidator.Validate(new Feature<Point>(shape));

        if (validation is not null)
        {
            var kinds = validation.Issues.Select(i => i.Kind).Distinct().ToList();

            if (validation.Outcome != GeometryRepairOutcome.Repaired || validation.RepairedGeometry is null)
            {
                candidate.Checks.Add(new ImportCheck(ImportCheckKind.InvalidGeometry, kinds));

                return;
            }

            shape = validation.RepairedGeometry;

            candidate.Result.Shape = shape;

            // a ring wound the wrong way is always turned without a word, as everywhere else
            if (!validation.HasAutomaticFixesOnly)
                candidate.Checks.Add(new ImportCheck(ImportCheckKind.RepairedGeometry, kinds.Where(k => !k.IsFixedAutomatically()).ToList()));
        }

        try
        {
            candidate.Shape = Project(shape);
        }
        catch (Exception ex)
        {
            candidate.Result.Issues.Add(new ImportIssue(ImportIssueKind.ShapeNotConverted, null, ex.Message));
        }
    }

    private Geometry<Point> Project(Geometry<Point> wgs84)
    {
        switch (_targetSrid)
        {
            case SridHelper.GeodeticWGS84:
                return wgs84;

            case SridHelper.WebMercator:
            case SridHelper.EsriWebMercator:
                return wgs84.Transform(MapProjects.GeodeticWgs84ToWebMercator, _targetSrid);

            default:
                var srs = SridHelper.AsSrsBase(_targetSrid) ?? throw new NotSupportedException($"The coordinate system {_targetSrid} is not known.");

                return wgs84.Transform(p => srs.FromWgs84Geodetic(p), _targetSrid);
        }
    }
}
