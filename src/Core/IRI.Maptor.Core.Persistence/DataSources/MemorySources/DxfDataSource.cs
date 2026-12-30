using System;
using System.Collections.Generic;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;

namespace IRI.Maptor.Core.Persistence.DataSources;

/// <summary>
/// A part of the features read from a DXF drawing (one source per geometry kind). Changes stay in
/// memory and the file is never written: writing one part would drop the rest of the drawing.
/// To make a DXF file, export the layer.
/// </summary>
public class DxfDataSource : MemoryDataSource
{
    private readonly string _fileName;

    private readonly int _sourceSrid;

    public override SourceLocation? Location => new FileLocation { Path = _fileName };

    public override DataSourceKind DataSourceKind => DataSourceKind.Dxf;

    public override int OriginalSrid => _sourceSrid;

    private DxfDataSource(
        string fileName,
        List<Feature<Point>> features,
        int sourceSrid)
        : base(features, resetIds: true, kind: DataSourceKind.Dxf)
    {
        _fileName = fileName ?? throw new ArgumentNullException(nameof(fileName));

        _sourceSrid = sourceSrid;
    }

    public override string ToString() => $"{nameof(DxfDataSource)}";

    /// <summary>
    /// Features should already be in Web Mercator; <paramref name="sourceSrid"/> is the drawing's own CRS.
    /// </summary>
    public static DxfDataSource Create(
        string fileName,
        List<Feature<Point>> features,
        int sourceSrid)
    {        
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentNullException(nameof(fileName));

        if (features.IsNullOrEmpty())
            throw new ArgumentException("At least one feature is required.", nameof(features));

        return new DxfDataSource(fileName, features, sourceSrid);
    }
}
