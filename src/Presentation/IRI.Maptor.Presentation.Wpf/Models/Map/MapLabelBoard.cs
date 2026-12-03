using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf.Cartography;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// The label sets of the layers drawn for the view the map shows now, so the labels of all of
/// them can be placed together, and again when one layer changes without the others being drawn
/// again. Sets of another view are forgotten. Used from the ui thread only.
/// </summary>
public sealed class MapLabelBoard
{
    private readonly Dictionary<ILayer, LayerLabelSet> _sets = new Dictionary<ILayer, LayerLabelSet>();

    private double _mapScale;

    private BoundingBox _extent;

    /// <summary>Keeps the set of a layer drawn for a view; the first set of a new view drops those of the old one.</summary>
    public void Set(ILayer layer, LayerLabelSet set, double mapScale, BoundingBox extent)
    {
        if (!IsView(mapScale, extent))
        {
            _sets.Clear();

            _mapScale = mapScale;

            _extent = extent;
        }

        _sets[layer] = set;
    }

    /// <summary>True when the layer had a set. A null layer has none: callers clear a layer that may not exist yet.</summary>
    public bool Remove(ILayer? layer) => layer is not null && _sets.Remove(layer);

    public void Clear() => _sets.Clear();

    /// <summary>The sets kept for this view; none when the board holds another view.</summary>
    public List<KeyValuePair<ILayer, LayerLabelSet>> GetSets(double mapScale, BoundingBox extent)
        => IsView(mapScale, extent) ? new List<KeyValuePair<ILayer, LayerLabelSet>>(_sets) : new List<KeyValuePair<ILayer, LayerLabelSet>>();

    private bool IsView(double mapScale, BoundingBox extent) => _mapScale == mapScale && _extent == extent;
}
