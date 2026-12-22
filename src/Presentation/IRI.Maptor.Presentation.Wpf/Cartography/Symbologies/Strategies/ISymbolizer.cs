using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

public interface ISymbolizer
{
    SymbologyType Type { get; }

    double? MinScaleDenominator { get; set; }

    double? MaxScaleDenominator { get; set; }
     
    Func<Feature<Point>, bool> IsFilterPassed { get; set; }

    /// <summary>
    /// Sets the filter together with the attributes it reads (none for a filter that reads none; null when
    /// they are not known). Setting <see cref="IsFilterPassed"/> alone leaves them unknown.
    /// </summary>
    void SetFilter(Func<Feature<Point>, bool> filter, IReadOnlyCollection<string>? fields);

    /// <summary>
    /// The attributes this symbolizer reads from a feature (its filter's fields, a label's fields); null when it
    /// cannot tell, because its filter was given as code. A layer whose source holds only the attributes the
    /// map draws with asks for these.
    /// </summary>
    IReadOnlyCollection<string>? UsedFields { get; }

    /// <param name="mapScale">The map's Web Mercator scale as a fraction (0.0002 for 1:5,000).</param>
    bool IsInScaleRange(double mapScale);

    VisualParameters? Param { get; set; }
}
