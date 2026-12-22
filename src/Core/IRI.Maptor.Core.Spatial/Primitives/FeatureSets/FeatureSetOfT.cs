using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using System.Globalization;
using System.Text;

namespace IRI.Maptor.Core.Spatial.Primitives;

public class FeatureSet<T> where T : IPoint, new()
{
    public static readonly FeatureSet<T> Empty;

    public Guid LayerId { get; set; }

    public string Title { get; set; }

    public int Srid { get; set; }

    public GeometryType GeometryType { get; set; }

    public List<Field> Fields { get; set; }

    private List<Feature<T>> _allFeatures;

    public IReadOnlyList<Feature<T>> Features => _allFeatures.Where(f => f.Status != FeatureStatus.Removed &&
                                                                        f.Status != FeatureStatus.CanceledNew).ToList();

    //public List<Feature<T>> LiveFeatures => Features.Where(f => f.Status != Common.Enums.FeatureStatus.Removed &&
    //                                                            f.Status != Common.Enums.FeatureStatus.CanceledNew).ToList();

    static FeatureSet()
    {
        Empty = new FeatureSet<T>()
        {
            LayerId = Guid.Empty,
            Fields = new List<Field>(),
            _allFeatures = new List<Feature<T>>(),
        };
    }

    protected FeatureSet() { }

    public bool HasNoGeometry() => Features.IsNullOrEmpty();

    public BoundingBox Extent => BoundingBox.GetMergedBoundingBox(Features.Select(f => f.TheGeometry.GetBoundingBox()));

    public bool IsLabeled() => !string.IsNullOrEmpty(this.Features?.FirstOrDefault()?.LabelAttribute);

    public List<string> GetAttributeNames()
    {
        return this.Fields?.Select(f => f.Name).ToList() ??
                this.Features.FirstOrDefault()?.Attributes?.Keys?.OrderBy(k => k)?.ToList() ??
                new List<string>();
    }

    public IReadOnlyList<Feature<T>> GetAllFeatures() => _allFeatures;

    //public List<Geometry<T>> GetGeometries()
    //{
    //    if (HasNoGeometry())
    //        return new List<Geometry<T>>();

    //    return Features.Select(f => f.TheGeometry).ToList();
    //}

    //public List<string> GetLabels()
    //{
    //    if (this.IsLabeled())
    //    {
    //        return this.Features.Select(f => f.Label).ToList();
    //    }
    //    else
    //    {
    //        return new List<string>();
    //    }
    //}

    public FeatureSet<T> Transform(Func<T, T> transform, int? newSrid = 0)
    {
        var result = Create(this.Title, this.Features.Select(f => f.Transform(transform, newSrid)).ToList());

        result.Fields = this.Fields;

        result.LayerId = this.LayerId;

        return result;
    }

    public FeatureSet<T> Project(int srid)
    {
        var srs = SrsBase.Create(srid);

        if (srs is null)
            return Empty;

        return Project(srs);
    }

    public FeatureSet<T> Project(SrsBase targetSrs)
    {
        var sourceSrs = SrsBase.Create(this.Srid);

        if (sourceSrs != null && sourceSrs == targetSrs)
            return this;

        var result = Create(this.Title, this.Features.Select(f => f.Project(targetSrs)).ToList());

        result.Fields = this.Fields;

        result.LayerId = this.LayerId;

        return result;
    }

    public FeatureSet<T> FilterByGeometry(Predicate<Geometry<T>> predicate)
    {
        var filteredFeatures = Features.Where(f => predicate(f.TheGeometry)).ToList();

        if (filteredFeatures.IsNullOrEmpty())
            return FeatureSet<T>.Empty;

        var result = Create(string.Empty, filteredFeatures);

        result.Fields = this.Fields;

        return result;
    }



    // todo: add geometry type, srid, ... checks

    public bool HasPendingChanges() => GetCurrentChanges().Any();

    public int GetPendingChangesCounts(FeatureStatus status) => _allFeatures?.Count(f => f.Status == status) ?? 0;


    public void Add(Feature<T> feature)
    {
        if (feature is null)
            return;

        if (ReferenceEquals(this, Empty))
            throw new InvalidOperationException("FeatureSet.Empty is shared and cannot be changed; use CreateEmpty.");

        // a set that never held a feature does not know its SRID or its geometry type yet: the first feature says
        if (this.Srid == 0 && feature.TheGeometry != null)
            this.Srid = feature.TheGeometry.Srid;

        if ((this.GeometryType == default || this.GeometryType == GeometryType.None) && feature.TheGeometry != null)
            this.GeometryType = feature.GeometryType;

        if (feature.TheGeometry?.Srid != this.Srid)
            throw new NotImplementedException("FeatureSetOfT > Add > wrong SRID");

        if (feature.TheGeometry?.Category != this.GeometryType.GetCategory())
            throw new NotImplementedException("FeatureSetOfT > Add > wrong geometry type");

        if (feature.Key == Guid.Empty)
            feature.Key = Guid.NewGuid();

        feature.MarkAsNew();

        this._allFeatures.Add(feature);
    }

    /// <summary>
    /// Adds features as they are, without marking them New: for a source that loads its features in parts
    /// (a Live web layer, tile by tile). The caller makes sure a feature is not attached twice.
    /// </summary>
    public void Attach(IEnumerable<Feature<T>> features)
    {
        if (ReferenceEquals(this, Empty))
            throw new InvalidOperationException("FeatureSet.Empty is shared and cannot be changed; use CreateEmpty.");

        foreach (var feature in features)
        {
            if (feature.Key == Guid.Empty)
                feature.Key = Guid.NewGuid();

            this._allFeatures.Add(feature);
        }
    }

    /// <summary>
    /// Takes unchanged features out of the set, the opposite of <see cref="Attach"/>: for a source that also lets
    /// go of what it loaded in parts. A feature with a pending change is never taken out. Returns how many left.
    /// </summary>
    public int Detach(Predicate<Feature<T>> match)
    {
        if (ReferenceEquals(this, Empty))
            return 0;

        return _allFeatures.RemoveAll(f => f.Status == FeatureStatus.Unchanged && match(f));
    }

    /// <summary>A new, empty and changeable set (unlike the shared <see cref="Empty"/>).</summary>
    public static FeatureSet<T> CreateEmpty(int srid, GeometryType geometryType, List<Field>? fields) => new FeatureSet<T>()
    {
        Title = string.Empty,
        _allFeatures = new List<Feature<T>>(),
        Fields = fields ?? new List<Field>(),
        Srid = srid,
        GeometryType = geometryType,
    };

    /// <summary>
    /// Marks a feature of this set as removed (a new, unsaved one is dropped). A feature the set does not
    /// hold is left as it is and false is returned: marking it would show a removed feature that no save sends.
    /// </summary>
    public bool Remove(Feature<T> feature)
    {
        if (feature is null || !_allFeatures.Contains(feature))
            return false;

        feature.MarkAsRemoved();

        if (feature.Status == Common.Enums.FeatureStatus.CanceledNew)
        {
            this._allFeatures.Remove(feature);
        }

        return true;
    }

    /// <summary>True when <paramref name="feature"/> is one of this set's own feature objects.</summary>
    public bool Contains(Feature<T> feature) => feature is not null && _allFeatures.Contains(feature);

    /// <summary>
    /// This set's own feature objects for the given ones, in the given order: a feature of the set is
    /// returned as it is, another one is matched by id (unsaved new features are left out of the match:
    /// their ids are temporary). A feature with no match is returned as it came.
    /// </summary>
    public List<Feature<T>> GetOwnFeatures(IEnumerable<Feature<T>> features)
    {
        var given = features?.Where(f => f is not null).ToList() ?? new List<Feature<T>>();

        if (given.Count == 0 || _allFeatures.Count == 0)
            return given;

        // Feature has no Equals of its own, so this is a set of object references
        var held = new HashSet<Feature<T>>(_allFeatures);

        if (given.All(held.Contains))
            return given;

        var byId = new Dictionary<int, Feature<T>>();

        foreach (var feature in _allFeatures)
        {
            if (feature.Status != FeatureStatus.New && feature.Status != FeatureStatus.CanceledNew && !byId.ContainsKey(feature.Id))
                byId.Add(feature.Id, feature);
        }

        return given.Select(f => held.Contains(f) ? f : byId.TryGetValue(f.Id, out var own) ? own : f).ToList();
    }

    public bool UpdateOldAttributes(Feature<T> feature, Dictionary<string, object> oldAttributes)
    {
        if (_allFeatures.IsNullOrEmpty())
            return false;

        if (!_allFeatures.Contains(feature))
            return false;

        if (feature is null)
            return false;

        feature.UpdateOldAttributes(oldAttributes);

        return true;
    }

    public bool UpdateGeometry(Feature<T> feature, Geometry<T> newGeometry)
    {
        if (_allFeatures.IsNullOrEmpty())
            return false;

        if (!_allFeatures.Contains(feature))
            return false;

        if (feature is null)
            return false;

        return feature.UpdateGeometry(newGeometry);
    }

    public IEnumerable<Feature<T>> GetCurrentChanges()
    {
        return _allFeatures.Where(a => a.Status != FeatureStatus.Unchanged);
    }

    public void UndoSingleFeatureChanges(Feature<T> feature)
    {
        if (_allFeatures.IsNullOrEmpty())
            return;

        if (feature is null)
            return;

        if (!_allFeatures.Contains(feature))
            return;

        if (Revert(feature))
            _allFeatures.Remove(feature);
    }

    /// <summary>
    /// Undoes the unsaved changes of several features of this set in one pass over it. The same as
    /// <see cref="UndoSingleFeatureChanges"/> for each, which looks the feature up in the whole set every time.
    /// Features of another set and null entries are ignored.
    /// </summary>
    public void UndoFeatureChanges(IEnumerable<Feature<T>> features)
    {
        if (features is null || _allFeatures.IsNullOrEmpty())
            return;

        // Feature has no Equals of its own, so these are sets of object references
        var own = new HashSet<Feature<T>>(_allFeatures);

        var cancelled = new HashSet<Feature<T>>();

        foreach (var feature in features)
        {
            if (feature is null || !own.Contains(feature))
                continue;

            if (Revert(feature))
                cancelled.Add(feature);
        }

        if (cancelled.Count > 0)
            _allFeatures.RemoveAll(cancelled.Contains);
    }

    // Takes a feature of this set back to its saved state. True when it has none (it was added and never
    // saved): the caller then takes it out of the set.
    private static bool Revert(Feature<T> feature)
    {
        if (feature.Status == FeatureStatus.Updated && feature.OldVersion != null)
        {
            feature.UpdateGeometry(feature.OldVersion.TheGeometry);

            feature.UpdateAttributes(feature.OldVersion.Attributes);
        }
        else if (feature.Status == FeatureStatus.New)
        {
            // a feature that was never saved has no earlier state to go back to: undoing it cancels it,
            // and it leaves the set (as Remove does). Marked saved instead, it would stay as an ordinary
            // feature that no save ever sends.
            feature.MarkAsRemoved();

            return true;
        }
        else if (feature.Status == FeatureStatus.Removed)
        {
            // Restore: MarkAsSaved reverts Status to Unchanged so feature reappears in Features. A feature edited
            // before it was deleted gets its saved state back: the edits are undone with the delete.
            if (feature.OldVersion is { } saved)
            {
                feature.TheGeometry = saved.TheGeometry;

                feature.Attributes = saved.Attributes;
            }
        }

        feature.MarkAsSaved();

        return false;
    }

    /// <summary>
    /// Reverts all pending changes. New features are removed; Updated features are reverted to their previous state.
    /// </summary>
    public void UndoAllChanges()
    {
        if (_allFeatures.IsNullOrEmpty())
            return;

        // a copy: undoing a new feature takes it out of the list being walked
        UndoFeatureChanges(GetCurrentChanges().ToList());
    }

    public void ApplyChanges()
    {
        _allFeatures.RemoveAll(f => f.Status == FeatureStatus.Removed || f.Status == FeatureStatus.CanceledNew);

        foreach (var feature in _allFeatures)
        {
            feature.MarkAsSaved();
        }
    }

    /// <summary>
    /// Returns IDs of features marked as Removed. Used when building sync DTOs to send deleted IDs to the server.
    /// </summary>
    public IEnumerable<int> GetDeletedFeatureIds() =>
        _allFeatures?.Where(f => f.Status == FeatureStatus.Removed).Select(f => f.Id) ?? Enumerable.Empty<int>();


    public override bool Equals(object obj)
    {
        var featureSet = obj as FeatureSet<T>;

        if (featureSet is null)
            return false;

        return featureSet.LayerId == this.LayerId && featureSet.Srid == this.Srid;
    }

    public override int GetHashCode() => this.LayerId.GetHashCode();

    public override string ToString() => $"FeatureSet, Feature Count:{Features?.Count ?? 0} (Total:{_allFeatures?.Count ?? 0})";


    public static FeatureSet<T> Create(string title, IEnumerable<Feature<T>> features)
    {
        if (features.IsNullOrEmpty())
            return FeatureSet<T>.Empty;

        if (features.Select(f => f.TheGeometry.Srid).Distinct().Count() > 1)
            throw new NotImplementedException("FeatureSet<TGeometry, TPoint> => same SRID rule violated");

        return new FeatureSet<T>()
        {
            Title = title,
            _allFeatures = features.ToList(),
            Fields = Field.FromDictionary(features?.FirstOrDefault().Attributes),
            Srid = features.SkipWhile(f => f is null || f.TheGeometry.IsNotValidOrEmpty())?.FirstOrDefault()?.Srid ?? 0,
            GeometryType = features.SkipWhile(f => f is null || f.TheGeometry.IsNotValidOrEmpty())?.FirstOrDefault()?.GeometryType ?? GeometryType.None
        };
    }


    #region Export

    // ************************ Delimited files ****************************************
    /// <summary>
    /// Saves point features to a CSV file in the specified target SRID. First two columns are X, Y (or longitude, latitude for WGS84); remaining columns are attributes.
    /// </summary>
    public async Task SaveAsCsv(string csvFileName, bool includeHeader, int? targetSrid = null)
    {
        await SaveAsDelimited(csvFileName, IOHelper.CsvDelimiterChar, includeHeader, targetSrid);
    }

    /// <summary>
    /// Saves point features to a TSV file in the specified target SRID.
    /// First two columns are X, Y (or longitude, latitude for WGS84);
    /// remaining columns are attributes.
    /// </summary>
    public async Task SaveAsTsv(string tsvFileName, bool includeHeader, int? targetSrid = null)
    {
        await SaveAsDelimited(tsvFileName, IOHelper.TsvDelimiterChar, includeHeader, targetSrid);
    }

    private async Task SaveAsDelimited(string fileName, char delimiter, bool includeHeader, int? targetSrid)
    {
        if (this.Features.IsNullOrEmpty())
            return;

        var effectiveTargetSrid = targetSrid ?? SridHelper.GeodeticWGS84;

        IReadOnlyList<Feature<T>> targetFeatures = this.Features;

        if (targetSrid.HasValue)
        {
            var targetSrs = SridHelper.AsSrsBase(effectiveTargetSrid);

            if (targetSrs is null)
                throw new NotImplementedException($"FeatureSetOfT > SaveAsDelimited > unknown srid {targetSrid.Value}");

            targetFeatures = this.Project(targetSrs).Features;
        }

        var attributeKeys = GetAttributeNames();

        var coordHeader = effectiveTargetSrid == SridHelper.GeodeticWGS84 ? new[] { "longitude", "latitude" } : new[] { "X", "Y" };

        StringBuilder lines = new StringBuilder();

        // write header of file
        if (includeHeader)
        {
            var header = new List<string>(coordHeader);

            if (this.GeometryType == GeometryType.Point)
            {
                header.AddRange(attributeKeys);
            }

            lines.AppendLine(string.Join(delimiter.ToString(), header.Select(v => EscapeDelimitedValue(v, delimiter))));
        }

        // writing content
        foreach (var feature in targetFeatures)
        {
            if (feature.GeometryType == GeometryType.Point)
            {
                var point = feature.TheGeometry.AsPoint();
                 
                var values = new List<string>
                {
                    point.X.ToString(CultureInfo.InvariantCulture),
                    point.Y.ToString(CultureInfo.InvariantCulture)
                };

                foreach (var key in attributeKeys)
                {
                    var val = feature.Attributes.TryGetValue(key, out var v) ? v : null;

                    values.Add(val?.ToString() ?? string.Empty);
                }
                 
                lines.AppendLine(string.Join(delimiter.ToString(), values.Select(v => EscapeDelimitedValue(v, delimiter))));
            }
            else
            {
                var delimited = feature.TheGeometry.AsDelimited(delimiter, 14, false);

                lines.AppendLine(delimited);

                // two line space means next feature
                lines.AppendLine();
                lines.AppendLine();
            }
        }

        await File.WriteAllTextAsync(fileName, lines.ToString());
    }

    private static string EscapeDelimitedValue(string value, char delimiter)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (value.Contains(delimiter) || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    #endregion
}
