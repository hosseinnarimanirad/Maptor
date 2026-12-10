using System;
using System.Collections.Generic;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Core.Persistence.DataSources;

/// <summary>
/// The features read from a DWG drawing. DWG is read only: changes stay in memory and the file is
/// never written (saving is the base class's, which keeps the changes without touching a file).
/// </summary>
public class DwgDataSource : MemoryDataSource
{
    private readonly string _fileName;

    private readonly int _sourceSrid;

    public override SourceLocation? Location => new FileLocation { Path = _fileName };

    public override DataSourceKind DataSourceKind => DataSourceKind.Dwg;

    public override int OriginalSrid => _sourceSrid;

    private DwgDataSource(string fileName, List<Feature<Point>> features, int sourceSrid)
        : base(features, resetIds: true, kind: DataSourceKind.Dwg)
    {
        _fileName = fileName;
        _sourceSrid = sourceSrid;
    }

    public override string ToString() => $"{nameof(DwgDataSource)}";

    /// <summary>
    /// Features should already be in Web Mercator; <paramref name="sourceSrid"/> is the drawing's own CRS.
    /// </summary>
    public static DwgDataSource Create(string fileName, List<Feature<Point>> features, int sourceSrid)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentNullException(nameof(fileName));

        if (features.IsNullOrEmpty())
            throw new ArgumentException("At least one feature is required.", nameof(features));

        return new DwgDataSource(fileName, features, sourceSrid);
    }
}
