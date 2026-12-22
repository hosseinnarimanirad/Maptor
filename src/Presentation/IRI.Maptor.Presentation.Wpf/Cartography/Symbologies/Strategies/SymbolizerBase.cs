using System;
using System.Collections.Generic;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

public abstract class SymbolizerBase : Notifier, ISymbolizer
{
    public abstract SymbologyType Type { get; }

    public double? MinScaleDenominator { get; set; }

    public double? MaxScaleDenominator { get; set; }


    private VisualParameters? _param;
    public VisualParameters? Param
    {
        get { return _param; }
        set
        {
            _param = value;
            RaisePropertyChanged();

            //this.OnLabelChanged?.Invoke(this, new CustomEventArgs<LabelParameters>(value));
        }
    }

    private Func<Feature<Point>, bool> _filter = f => true;

    // what the filter reads: nothing for the default filter, null (not known) for one given as code
    private IReadOnlyCollection<string>? _filterFields = Array.Empty<string>();

    public virtual Func<Feature<Point>, bool> IsFilterPassed
    {
        get => _filter;
        set
        {
            _filter = value;
            _filterFields = null;
        }
    }

    public void SetFilter(Func<Feature<Point>, bool> filter, IReadOnlyCollection<string>? fields)
    {
        _filter = filter;
        _filterFields = fields;
    }

    public virtual IReadOnlyCollection<string>? UsedFields => _filterFields;
     
    /// <summary>
    /// Whether the rule draws at this map scale. <paramref name="mapScale"/> is the map's Web Mercator scale as
    /// a fraction (0.0002 for 1:5,000), which is what the render strategies hold; the limits are denominators
    /// (5,000). As in SLD, the zoomed-in limit is included and the zoomed-out limit is not. A limit applies
    /// only when it is present and positive, as in <c>BaseLayer.CanRenderLayer</c> and the PDF legend.
    /// </summary>
    public bool IsInScaleRange(double mapScale)
    {
        var hasMin = MinScaleDenominator > 0;
        var hasMax = MaxScaleDenominator > 0;

        if (!hasMin && !hasMax)
            return true;

        var scaleDenominator = 1.0 / mapScale;

        return (!hasMin || scaleDenominator >= MinScaleDenominator!.Value) &&
               (!hasMax || scaleDenominator < MaxScaleDenominator!.Value);
    }
}
