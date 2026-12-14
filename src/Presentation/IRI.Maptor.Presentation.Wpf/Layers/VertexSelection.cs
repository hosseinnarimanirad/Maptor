using System.Collections.Generic;

using IRI.Maptor.Presentation.Wpf.Models;

namespace IRI.Maptor.Presentation.Wpf.Layers;

/// <summary>
/// Which vertices of an edit are selected together (multi-vertex select, step 9 of the edit tools), in the order
/// they were selected. It only holds them: what a selected vertex looks like and what is done with the selection
/// is the edit's business (EditableFeatureLayer.Selection.cs).
/// </summary>
public sealed class VertexSelection
{
    private readonly List<Locateable> _vertices = new();

    private readonly HashSet<Locateable> _lookup = new();

    public int Count => _vertices.Count;

    /// <summary>The selected vertices, first selected first.</summary>
    public IReadOnlyList<Locateable> Vertices => _vertices;

    public bool Contains(Locateable vertex) => _lookup.Contains(vertex);

    /// <summary>False when it was selected already.</summary>
    public bool Add(Locateable vertex)
    {
        if (!_lookup.Add(vertex))
            return false;

        _vertices.Add(vertex);

        return true;
    }

    /// <summary>False when it was not selected.</summary>
    public bool Remove(Locateable vertex)
    {
        if (!_lookup.Remove(vertex))
            return false;

        _vertices.Remove(vertex);

        return true;
    }

    /// <summary>Selects it when it was not, and the other way round; true when it is selected now.</summary>
    public bool Toggle(Locateable vertex)
    {
        if (Remove(vertex))
            return false;

        Add(vertex);

        return true;
    }

    public void Clear()
    {
        _vertices.Clear();
        _lookup.Clear();
    }
}
