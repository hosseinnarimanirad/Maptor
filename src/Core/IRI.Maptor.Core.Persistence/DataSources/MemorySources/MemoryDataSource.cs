using System;
using System.Data;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.ShapefileFormat;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

namespace IRI.Maptor.Core.Persistence.DataSources;

public class MemoryDataSource : VectorDataSource, IEditableVectorDataSource
{
    /// <summary>
    /// feature set always in webmercator
    /// </summary>
    protected FeatureSet<Point> _webMercatorFeatureSet;

    private int _uniqueId = 0;

    public override string SourceAddress =>
        _dataSourceKind == DataSourceKind.Other && Location is null ? "Memory Data Source" : base.SourceAddress;

    protected readonly DataSourceKind _dataSourceKind;
    public override DataSourceKind DataSourceKind => _dataSourceKind;

    public override int Srid => _webMercatorFeatureSet.Srid;

    private Geometry<Point>? _filterGeometry;
    /// <summary>
    /// Optional geometry used to filter features client-side when reading. When set, IsClientFiltered becomes true.
    /// </summary>
    public Geometry<Point>? FilterGeometry
    {
        get => _filterGeometry;
        set
        {
            _filterGeometry = value;

            HasClientFilter = _filterGeometry != null && !_filterGeometry.IsNullOrEmpty();
        }
    }



    //GML = 15,
    //EsriJson = 16,
    //Other = 100,

    public MemoryDataSource() : base(new List<Field>()) { _dataSourceKind = DataSourceKind.Other; }

    public MemoryDataSource(IEnumerable<Geometry<Point>> geometries, bool resetIds = true, DataSourceKind kind = DataSourceKind.Other) : this()
    { 
        _dataSourceKind = kind;

        var features = geometries.Select(g => g.AsFeature()).ToList();

        Initialize(features, resetIds);
    }

    public MemoryDataSource(IEnumerable<Feature<Point>> webMercatorFeatures, bool resetIds = true, DataSourceKind kind = DataSourceKind.Other) : this()
    { 
        _dataSourceKind = kind;

        Initialize(webMercatorFeatures, resetIds);
    }

    private void Initialize(IEnumerable<Feature<Point>> webMercatorFeatures, bool resetIds)
    {
        if (resetIds)
        {
            foreach (var item in webMercatorFeatures)
                item.Id = GetNewId();
        }

        _webMercatorFeatureSet = FeatureSet<Point>.Create(string.Empty, webMercatorFeatures);

        GeometryType = webMercatorFeatures.FirstOrDefault()?.GeometryType;

        this.Fields = _webMercatorFeatureSet.Fields/*Field.FromDictionary(features?.FirstOrDefault().Attributes)*/;

        UpdateExtent();

        IsLoaded = true;
    }


    public override string ToString() => $"{nameof(MemoryDataSource)}";

    /// <summary>
    /// The id of a feature: of each loaded feature when the source numbers them (resetIds), and of a feature added
    /// by the user. A source that saves to a server gives added features temporary ids instead.
    /// </summary>
    public virtual int GetNewId() => _uniqueId++;

    protected void UpdateExtent() => WebMercatorExtent = _webMercatorFeatureSet.Extent;

    // After one geometry changed. A feature that lay inside the extent and touched none of its sides held none of them,
    // so the extent can only grow, by the new box. One that touched a side may have let go of it: the extent is then
    // worked out again, a pass over every feature (0.3 s for 100,000).
    private void UpdateExtent(BoundingBox? oldBox, BoundingBox newBox)
    {
        var extent = WebMercatorExtent;

        var wasInside = oldBox is { } old && extent.IsValid() && newBox.IsValid() &&
                        old.XMin > extent.XMin && old.YMin > extent.YMin && old.XMax < extent.XMax && old.YMax < extent.YMax;

        if (wasInside)
            WebMercatorExtent = extent.Add(newBox);
        else
            UpdateExtent();
    }



    // Get as FeatureSet of Point
    public override Task<FeatureSet<Point>> GetAsFeatureSetAsync(Geometry<Point>? geometry)
    {
        if (geometry.IsNullOrEmpty())
        {
            return Task.FromResult(_webMercatorFeatureSet);
        }

        return Task.FromResult(_webMercatorFeatureSet.FilterByGeometry(f => f.Intersects(geometry)));
    }

    public override Task<FeatureSet<Point>> GetAsFeatureSetAsync(BoundingBox boundingBox) => Task.FromResult(_webMercatorFeatureSet.FilterByGeometry(f => f.Intersects(boundingBox)));


    #region CRUD & Tack Changes

    public int NumberOfAddedFeatures => _webMercatorFeatureSet?.GetPendingChangesCounts(FeatureStatus.New) ?? 0;

    public int NumberOfDeletedFeatures => _webMercatorFeatureSet?.GetPendingChangesCounts(FeatureStatus.Removed) ?? 0;

    public int NumberOfUpdatedFeatures => _webMercatorFeatureSet?.GetPendingChangesCounts(FeatureStatus.Updated) ?? 0;

    public List<Feature<Point>> GetCurrentChanges() => _webMercatorFeatureSet?.GetCurrentChanges()?.ToList() ?? [];

    protected void UpdateHasPendingChanges()
    {
        HasPendingChanges = _webMercatorFeatureSet?.HasPendingChanges() ?? false;
        //RaiseHasPendingChangesChanged();

        // every tracked change ends here (add, remove, update, undo, save, load)
        ChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? ChangesChanged;

    public bool Holds(Feature<Point> feature) => _webMercatorFeatureSet?.Contains(feature) ?? false;

    public virtual Task<IReadOnlyList<Feature<Point>>> GetOwnFeaturesAsync(IReadOnlyList<Feature<Point>> features)
    {
        IReadOnlyList<Feature<Point>> own = _webMercatorFeatureSet is null
            ? features?.ToList() ?? new List<Feature<Point>>()
            : _webMercatorFeatureSet.GetOwnFeatures(features);

        return Task.FromResult(own);
    }

    public virtual void Add(Feature<Point> feature)
    {
        // a source that was loaded empty holds the shared FeatureSet.Empty, which must not change: the first
        // feature gets the source a set of its own, with the source's fields and (when it is known) geometry type
        if (ReferenceEquals(_webMercatorFeatureSet, FeatureSet<Point>.Empty) && feature?.TheGeometry != null)
            _webMercatorFeatureSet = FeatureSet<Point>.CreateEmpty(feature.TheGeometry.Srid, GeometryType ?? IRI.Maptor.Core.Common.Enums.GeometryType.None, Fields);

        _webMercatorFeatureSet.Add(feature);

        // the kind of an empty source is known from its first feature on (the table draws that kind next time)
        if (GeometryType is null && feature?.TheGeometry != null)
            GeometryType = feature.GeometryType;

        UpdateExtent();

        UpdateHasPendingChanges();
    }

    public virtual void Add(IReadOnlyCollection<Feature<Point>> features)
    {
        if (features is null || features.Count == 0)
            return;

        var first = features.FirstOrDefault(f => f?.TheGeometry != null);

        // as for one feature: a source that was loaded empty gets a set of its own
        if (ReferenceEquals(_webMercatorFeatureSet, FeatureSet<Point>.Empty) && first != null)
            _webMercatorFeatureSet = FeatureSet<Point>.CreateEmpty(first.TheGeometry.Srid, GeometryType ?? IRI.Maptor.Core.Common.Enums.GeometryType.None, Fields);

        try
        {
            foreach (var feature in features)
                _webMercatorFeatureSet.Add(feature);
        }
        finally
        {
            // also when a feature was refused halfway: the ones before it are in the source
            if (GeometryType is null && first != null)
                GeometryType = first.GeometryType;

            UpdateExtent();

            UpdateHasPendingChanges();
        }
    }

    public virtual void Remove(Feature<Point> feature)
    {
        this._webMercatorFeatureSet.Remove(feature);

        UpdateExtent();

        UpdateHasPendingChanges();
    }

    public virtual bool UpdateGeometry(Feature<Point> feature, Geometry<Point> newGeometry)
    {
        var oldBox = feature?.TheGeometry?.GetBoundingBox();

        if (!_webMercatorFeatureSet.UpdateGeometry(feature, newGeometry))
            return false;

        UpdateExtent(oldBox, newGeometry.GetBoundingBox());

        UpdateHasPendingChanges();
        return true;
    }

    public virtual bool UpdateAttributes(Feature<Point> feature, Dictionary<string, object> oldAttributes)
    {
        // false for a feature this source does not hold: nothing was tracked, so nothing would be saved
        if (!_webMercatorFeatureSet.UpdateOldAttributes(feature, oldAttributes))
            return false;

        UpdateHasPendingChanges();
        return true;
    }

    public void UndoChanges(Feature<Point> feature)
    {
        _webMercatorFeatureSet.UndoSingleFeatureChanges(feature);

        UpdateHasPendingChanges();
    }

    public void UndoChanges(IReadOnlyCollection<Feature<Point>> features)
    {
        _webMercatorFeatureSet.UndoFeatureChanges(features);

        UpdateHasPendingChanges();
    }

    public void UndoAllChanges()
    {
        _webMercatorFeatureSet.UndoAllChanges();

        UpdateHasPendingChanges();
    }

    public virtual Task SaveChangesAsync()
    {
        _webMercatorFeatureSet.ApplyChanges();
        UpdateHasPendingChanges();

        return Task.CompletedTask;
    }

    #endregion

    public override Task<FeatureSet<Point>> SearchAsync(string searchText) => throw new NotImplementedException();


    //#region Static Methods

    //public static MemoryDataSource CreateFromShapefile(
    //    string shpFileName,
    //    string label,
    //    SrsBase targetSrs = null,
    //    bool correctFarsiCharacters = true,
    //    Encoding dataEncoding = null,
    //    Encoding headerEncoding = null)
    //{
    //    var features = Shapefile.ReadAsFeature(shpFileName, dataEncoding, targetSrs, headerEncoding, correctFarsiCharacters, label);

    //    return new MemoryDataSource(features);
    //}

    //public static async Task<MemoryDataSource> CreateFromShapefileAsync(
    //    string shpFileName,
    //    string label,
    //    SrsBase targetSrs = null,
    //    Encoding dataEncoding = null,
    //    Encoding headerEncoding = null,
    //    bool correctFarsiCharacters = true)
    //{
    //    var features = await Shapefile.ReadAsFeatureAsync(shpFileName, dataEncoding, targetSrs, headerEncoding, correctFarsiCharacters, label);

    //    return new MemoryDataSource(features);
    //}

    //#endregion

}