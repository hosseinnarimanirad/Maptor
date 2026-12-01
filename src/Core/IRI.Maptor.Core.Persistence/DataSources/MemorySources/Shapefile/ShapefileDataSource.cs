using System;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.ShapefileFormat.Dbf;
using IRI.Maptor.Core.ShapefileFormat.Model;
using IRI.Maptor.Core.ShapefileFormat.EsriType;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.ShapefileFormat.ShapeTypes.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.Model;

namespace IRI.Maptor.Core.Persistence.DataSources;

public class ShapefileDataSource : MemoryDataSource
{
    public override SourceLocation? Location => new FileLocation { Path = _shapefileName };

    public override DataSourceKind DataSourceKind => DataSourceKind.Shapefile;

    private string _shapefileName;

    private SrsBase _sourceSrs;

    //private SrsBase? _targetSrs;

    private List<ObjectToDbfTypeMap<Feature<Point>>> _objectToDbfTypeMap;

    private Encoding? _encoding;

    private Func<Geometry<Point>, Dictionary<string, object>, Feature<Point>> _createFeatureFunc;

    private Func<Feature<Point>, List<object>> _inverseAttributeMap;

    /// <summary>
    /// The SRID the user chose for a shapefile without a readable .prj; null when the .prj gives the SRS.
    /// Saved with a project so the layer opens the same way again.
    /// </summary>
    public int? AssumedSrid { get; }

    /// <summary>
    /// Lazy constructor: reads only shapefile header for extent/geometry type; does not load features.
    /// Call LoadAsync() to load the full data. <c>fallbackSrid</c> is used only when the .prj is missing or cannot be read.
    /// </summary>
    internal ShapefileDataSource(string shapefileName,
                                //SrsBase? targetSrs,
                                Encoding? encoding,
                                Func<Geometry<Point>, Dictionary<string, object>, Feature<Point>> createFeatureFunc,
                                Func<Feature<Point>, List<object>> inverseAttributeMap,
                                int? fallbackSrid = null)
    {
        _shapefileName = shapefileName;

        var prjSrs = ShapefileFormat.Shapefile.TryGetSrs(shapefileName);

        if (prjSrs is null && fallbackSrid > 0)
        {
            prjSrs = SrsBase.Create(fallbackSrid.Value)
                ?? throw new NotSupportedException($"SRID {fallbackSrid} is not supported.");

            AssumedSrid = fallbackSrid;
        }

        _sourceSrs = prjSrs ?? throw new NotImplementedException("Shapefile SRS could not be determined.");

        //_targetSrs = targetSrs;

        _encoding = encoding;

        _createFeatureFunc = createFeatureFunc;

        _inverseAttributeMap = inverseAttributeMap;

        var mainHeader = ShapefileFormat.Shapefile.GetFileHeader(shapefileName);

        WebMercatorExtent = mainHeader.MinimumBoundingBox.Transform(p => p.Project(_sourceSrs, SrsBases.WebMercator));

        //if (targetSrs != null)
        //{
        //    Func<Point, Point> transformFunc = p => p.Project(_sourceSrs, targetSrs);

        //    WebMercatorExtent = WebMercatorExtent.Transform(transformFunc);
        //}

        GeometryType = mainHeader.ShapeType.AsGeometryType() ?? Common.Enums.GeometryType.None;

        _webMercatorFeatureSet = FeatureSet<Point>.Empty;

        Fields = new List<Field>();

        _objectToDbfTypeMap = null;

        IsLoaded = false;
    }

    internal ShapefileDataSource(string shapefileName,
                                IEsriShapeCollection geometries,
                                EsriAttributeDictionary attributes,
                                Func<Geometry<Point>, Dictionary<string, object>, Feature<Point>> createFeatureFunc,
                                Func<Feature<Point>, List<object>> inverseAttributeMap)//,
                                //SrsBase targetSrs)
    {
        if (attributes == null)
            throw new NotImplementedException();

        _shapefileName = shapefileName;

        _sourceSrs = ShapefileFormat.Shapefile.TryGetSrs(shapefileName);

        if (_sourceSrs is null)
            throw new NotImplementedException();

        //_targetSrs = targetSrs;

        Initialize(geometries, attributes, createFeatureFunc, inverseAttributeMap);
    }

    private readonly object _loadLock = new();

    private Task? _loading;

    /// <summary>
    /// Reads the file. A call made while a read is running waits for that read instead of starting its own:
    /// two readers cannot have the .shp open at once (the second got "the file is being used by another
    /// process"), which happened when a layer was described or queried while the map was drawing it first.
    /// </summary>
    public override Task LoadAsync(CancellationToken cancellationToken = default)
    {
        lock (_loadLock)
        {
            if (_loading is null || _loading.IsCompleted)
                _loading = LoadFileAsync();

            return _loading;
        }
    }

    private async Task LoadFileAsync()
    {
        IsInitializing = true;

        try
        {
            System.Diagnostics.Debug.WriteLine($"***** LoadAsync shapefile started {DateTime.Now.ToLongTimeString()}");

            HasError = false;

            await Task.Delay(10);

            var attributes = await DbfFile.ReadAsync(ShapefileFormat.Shapefile.GetDbfFileName(_shapefileName), true, _encoding, skipDeletedRecords: false);

            System.Diagnostics.Debug.WriteLine($"***** LoadAsync shapefile - attributes read {DateTime.Now.ToLongTimeString()}");

            // Without a .prj the shapes would carry SRID 0; give them the SRID the user chose.
            var geometries = await ShapefileFormat.Shapefile.ReadShapesAsync(_shapefileName, AssumedSrid);

            System.Diagnostics.Debug.WriteLine($"***** LoadAsync shapefile - geometry read {DateTime.Now.ToLongTimeString()}");

            //await Task.Delay(5000);

            Initialize(geometries, attributes, _createFeatureFunc, _inverseAttributeMap);

            System.Diagnostics.Debug.WriteLine($"***** LoadAsync shapefile - Initialize passes {DateTime.Now.ToLongTimeString()}");
        }
        catch
        {
            HasError = true;

            throw;
        }
        finally
        {
            IsInitializing = false;
        }
    }

    private void Initialize(IEsriShapeCollection geometries,
                             EsriAttributeDictionary attributes,
                             Func<Geometry<Point>, Dictionary<string, object>, Feature<Point>> map,
                             Func<Feature<Point>, List<object>> inverseAttributeMap)
    {
        System.Diagnostics.Debug.WriteLine($"***** Initialize shapefile started {DateTime.Now.ToLongTimeString()}");

        if (attributes == null)
            throw new NotImplementedException();

        //Func<Point, Point>? transformFunc = _targetSrs != null ? (p => p.Project(_sourceSrs, _targetSrs)) : null;

        //var webMercator = new WebMercator();

        //WebMercatorExtent = geometries.MainHeader.MinimumBoundingBox.Transform(p => p.Project(_sourceSrs, new WebMercator()));
        WebMercatorExtent = BoundingBox.GetMergedBoundingBox(geometries.Select(g => g.MinimumBoundingBox.Transform(p => p.Project(_sourceSrs, SrsBases.WebMercator))), true);

        GeometryType = geometries.MainHeader.ShapeType.AsGeometryType();

        _objectToDbfTypeMap = new List<ObjectToDbfTypeMap<Feature<Point>>>();

        foreach (var field in attributes.Fields)
        {
            var fieldName = field.Name;
            _objectToDbfTypeMap.Add(new ObjectToDbfTypeMap<Feature<Point>>(field, t =>
                t.Attributes.TryGetValue(fieldName, out var v) ? v : null));
        }

        this.Fields = attributes.Fields.Select(f => f.AsField()).ToList();

        // pair shapes and dbf records by record number (counts may differ)
        var records = ShapefileFormat.Shapefile.MatchRecords(_shapefileName, geometries, attributes);

        var features = new List<Feature<Point>>();

        foreach (var record in records)
        {
            //Geometry<Point>? geometry = transformFunc == null
            //    ? geometries[i].AsGeometry()
            //    : geometries[i].AsGeometry().Transform(transformFunc, _targetSrs!.Srid);
            var geometry = record.Shape.AsGeometry().Project(SrsBases.WebMercator);

            var feature = map(geometry, record.Attributes);

            feature.Id = GetNewId();

            features.Add(feature);
        }

        _webMercatorFeatureSet = FeatureSet<Point>.Create(System.IO.Path.GetFileNameWithoutExtension(_shapefileName), features);

        IsLoaded = true;

        System.Diagnostics.Debug.WriteLine($"***** Initialize shapefile finished {DateTime.Now.ToLongTimeString()}");

    }


    public override Task SaveChangesAsync()
    {
        Func<Feature<Point>, EsriShapeBase?> geometryMap = f => f.TheGeometry.Project(_sourceSrs).AsEsriShape(_sourceSrs.Srid);

        var features = _webMercatorFeatureSet.Features;

        //save shp, shx, dbf, prj, cpg

        //if (_targetSrs != null)
        //{
        //    Func<Point, Point> inverseTransformFunc = p => p.Project(_targetSrs, _sourceSrs);

        //    geometryMap = t => t.TheGeometry.AsEsriShape(_sourceSrs.Srid, inverseTransformFunc);
        //}
        //else
        //{
        //    geometryMap = t => t.TheGeometry.AsEsriShape(_sourceSrs.Srid);
        //}

        ShapefileFormat.Shapefile.Save(_shapefileName, features, geometryMap, _objectToDbfTypeMap, _encoding ?? EncodingHelper.ArabicEncoding, _sourceSrs, true);

        _webMercatorFeatureSet.ApplyChanges();

        UpdateHasPendingChanges();

        return Task.CompletedTask;
    }
}
