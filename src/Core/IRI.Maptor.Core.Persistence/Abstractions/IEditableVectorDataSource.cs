using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Xml;

namespace IRI.Maptor.Core.Persistence.Abstractions;

public interface IEditableVectorDataSource : IDataSource
{
    /// <summary>Number of features added (status = New).</summary>
    int NumberOfAddedFeatures { get; }

    /// <summary>Number of features deleted (status = Removed), CanceledNew are not considered.</summary>
    int NumberOfDeletedFeatures { get; }

    /// <summary>Number of features updated (status = Updated).</summary>
    int NumberOfUpdatedFeatures { get; }

    void Add(Feature<Point> newValue);

    /// <summary>
    /// Adds several features at once (status = New): one pass over the source and one <see cref="ChangesChanged"/>,
    /// where a call per feature makes the source look at all its features each time.
    /// </summary>
    void Add(IReadOnlyCollection<Feature<Point>> newValues);

    void Remove(Feature<Point> value);

    /// <summary>
    /// Updates the feature if it has changed. Returns true if the feature was updated, false if old and new are the same.
    /// </summary>
    //bool Update(Feature<Point> oldValue, Feature<Point> newValue);

    bool UpdateGeometry(Feature<Point> feature, Geometry<Point> newGeometry);

    bool UpdateAttributes(Feature<Point> feature, Dictionary<string, object> oldAttributes);

    List<Feature<Point>> GetCurrentChanges();

    void UndoChanges(Feature<Point> feature);

    /// <summary>
    /// Undoes the unsaved changes of several features at once: one pass over the source and one
    /// <see cref="ChangesChanged"/>, where a call per feature costs a search of the source each.
    /// </summary>
    void UndoChanges(IReadOnlyCollection<Feature<Point>> features);

    /// <summary>
    /// Reverts all pending changes on this data source (New and Updated features).
    /// New features are removed; Updated features are reverted to their previous state.
    /// </summary>
    void UndoAllChanges();

    Task SaveChangesAsync();

    int GetNewId();

    /// <summary>
    /// Raised after every tracked change of the source: a feature added, removed, updated or undone, and
    /// the changes saved or dropped. The source is the one place that holds the features and their state;
    /// whatever shows them (the map, an attribute table, the legend's counts) follows this event instead of
    /// being told by whoever made the change. It can be raised many times in a row and on any thread.
    /// </summary>
    event EventHandler? ChangesChanged;

    /// <summary>True when <paramref name="feature"/> is one of this source's own feature objects.</summary>
    bool Holds(Feature<Point> feature);

    /// <summary>
    /// The source's own feature objects for features that may have come from elsewhere (a server search
    /// builds new objects), in the given order: one it holds already is returned as it is, another one is
    /// matched by id. Only the source's own objects can be edited, removed and saved. A feature the source
    /// cannot match is returned as it came.
    /// </summary>
    Task<IReadOnlyList<Feature<Point>>> GetOwnFeaturesAsync(IReadOnlyList<Feature<Point>> features);
}
