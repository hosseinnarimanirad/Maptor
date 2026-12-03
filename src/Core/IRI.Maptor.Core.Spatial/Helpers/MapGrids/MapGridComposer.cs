using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// The grids drawn on one map, for callers that draw each grid separately.
/// </summary>
/// <remarks>
/// <para>
/// A map draws each grid as its own layer, and each layer asks for its own grid. Asked one at a
/// time the grids cannot share a band: none knows what the others wrote. So the layers of one map
/// ask through one composer. It builds all the grids of a view together
/// (<see cref="MapGridHelper.CreateTogether"/>) the first time any of them is asked for, and hands
/// each caller its own part.
/// </para>
/// <para>
/// Only the last view is kept: the layers of a map are all drawn for the same view, one after the
/// other. Safe to call from several threads.
/// </para>
/// </remarks>
public sealed class MapGridComposer
{
    private readonly object _gate = new object();

    private List<MapGridDefinition> _definitions = new List<MapGridDefinition>();

    private string? _builtFor;

    private List<MapGridDefinition>? _builtDefinitions;

    private IReadOnlyList<MapGrid>? _built;

    /// <summary>The engine's knobs, for every grid of the map.</summary>
    public MapGridOptions Options { get; set; } = MapGridOptions.Default;

    /// <summary>The grids that share the map, in order of precedence.</summary>
    public IReadOnlyList<MapGridDefinition> Definitions
    {
        get
        {
            lock (_gate)
            {
                return _definitions.ToList();
            }
        }
    }

    /// <summary>
    /// Says which grids share the map. The first keeps its values where two would meet; the ones
    /// after it give way.
    /// </summary>
    public void SetGrids(IEnumerable<MapGridDefinition> definitionsInOrder)
    {
        if (definitionsInOrder is null)
            throw new ArgumentNullException(nameof(definitionsInOrder));

        var definitions = definitionsInOrder.Where(definition => definition is not null).Distinct().ToList();

        lock (_gate)
        {
            _definitions = definitions;
        }
    }

    /// <summary>
    /// One grid of the map over a view, laid out together with the others.
    /// </summary>
    /// <remarks>A grid that is not one of <see cref="Definitions"/> is built on its own.</remarks>
    public MapGrid Create(BoundingBox webMercatorExtent, MapGridDefinition definition, double? pixelSize = null)
    {
        if (definition is null)
            throw new ArgumentNullException(nameof(definition));

        lock (_gate)
        {
            var index = _definitions.IndexOf(definition);

            if (index < 0)
                return MapGridHelper.Create(webMercatorExtent, definition, Options, pixelSize);

            var key = GetKey(webMercatorExtent, pixelSize);

            if (_built is null || _builtFor != key || !ReferenceEquals(_builtDefinitions, _definitions))
            {
                _built = MapGridHelper.CreateTogether(webMercatorExtent, _definitions, Options, pixelSize);
                _builtFor = key;
                _builtDefinitions = _definitions;
            }

            return _built[index];
        }
    }

    /// <summary>
    /// Everything a build depends on: the view, and what can be edited in place on a definition.
    /// </summary>
    private string GetKey(BoundingBox extent, double? pixelSize)
    {
        var key = new StringBuilder();

        void Add(double? value) => key.Append(value?.ToString("R", CultureInfo.InvariantCulture)).Append(';');

        Add(extent.XMin);
        Add(extent.YMin);
        Add(extent.XMax);
        Add(extent.YMax);
        Add(pixelSize);

        key.Append(RuntimeHelpers.GetHashCode(Options)).Append(';');

        foreach (var definition in _definitions)
        {
            Add(definition.MajorInterval);

            key.Append((int)definition.LabelSides).Append(';').Append(definition.LabelTier).Append(';');
        }

        return key.ToString();
    }
}
