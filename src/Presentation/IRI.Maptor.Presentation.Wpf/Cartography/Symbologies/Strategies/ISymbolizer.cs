using System;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

public interface ISymbolizer
{
    SymbologyType Type { get; }

    double? MinScaleDenominator { get; set; }

    double? MaxScaleDenominator { get; set; }
     
    Func<Feature<Point>, bool> IsFilterPassed { get; set; }

    /// <param name="mapScale">The map's Web Mercator scale as a fraction (0.0002 for 1:5,000).</param>
    bool IsInScaleRange(double mapScale);

    VisualParameters? Param { get; set; }
}
