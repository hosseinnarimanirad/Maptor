using System.Linq;
using System.Collections.Generic;

using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

/// <summary>
/// What one layer brings to the map's label picture: its features as drawn (screen pixels) and
/// its symbolizers, of which the label ones are used. It holds them; it decides nothing.
/// </summary>
public sealed class LayerLabelSet
{
    public LayerLabelSet(IEnumerable<ISymbolizer> symbolizers, IEnumerable<Feature<Point>> features)
    {
        Symbolizers = symbolizers;

        Features = features as IReadOnlyList<Feature<Point>> ?? features.ToList();
    }

    public IEnumerable<ISymbolizer> Symbolizers { get; }

    /// <summary>In screen pixels of the view they were drawn for.</summary>
    public IReadOnlyList<Feature<Point>> Features { get; }
}
