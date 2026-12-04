using System;
using System.Linq;
using System.Collections.Generic;

using IRI.Maptor.Core.Persistence.Model;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models.Project;

namespace IRI.Maptor.Presentation.Wpf.Services.Project;

/// <summary>
/// One import of a project that was replayed: which of the layers it created each saved state belongs to.
/// Layer ids are new in every session, so a state finds its layer by name (and table, when it has one).
/// A layer is given to one state only: two layers with the same name each get their own state, in the
/// order they were saved, and a group never takes the state of a layer that has its name.
/// </summary>
internal sealed class ReplayedImport
{
    private ReplayedImport(IReadOnlyList<(LayerStateEntry State, ILayer Layer)> groups, IReadOnlyList<(LayerStateEntry State, ILayer Layer)> layers)
    {
        Groups = groups;
        Layers = layers;
    }

    /// <summary>The group layers that have a saved state.</summary>
    public IReadOnlyList<(LayerStateEntry State, ILayer Layer)> Groups { get; }

    /// <summary>The layers that are not groups and have a saved state.</summary>
    public IReadOnlyList<(LayerStateEntry State, ILayer Layer)> Layers { get; }

    public static ReplayedImport Match(ImportedLayerEntry entry, IReadOnlyCollection<ILayer> createdLayers)
    {
        return new ReplayedImport(
            Pair(entry.GroupStates, createdLayers.Where(l => l.IsGroupLayer)),
            Pair(entry.LayerStates, createdLayers.Where(l => !l.IsGroupLayer)));
    }

    private static List<(LayerStateEntry State, ILayer Layer)> Pair(IEnumerable<LayerStateEntry> states, IEnumerable<ILayer> layers)
    {
        var free = layers.ToList();

        var result = new List<(LayerStateEntry State, ILayer Layer)>();

        foreach (var state in states)
        {
            // the table tells two layers with one name apart; a project saved before tables were saved has none
            var layer = free.FirstOrDefault(l => HasName(l, state) && HasTable(l, state))
                     ?? free.FirstOrDefault(l => HasName(l, state));

            if (layer is null)
                continue;

            free.Remove(layer);

            result.Add((state, layer));
        }

        return result;
    }

    private static bool HasName(ILayer layer, LayerStateEntry state)
        => string.Equals(layer.LayerName, state.LayerName, StringComparison.Ordinal);

    private static bool HasTable(ILayer layer, LayerStateEntry state)
        => string.Equals((layer.DataSource?.Location as FileLocation)?.TableName, state.TableName, StringComparison.OrdinalIgnoreCase);
}
