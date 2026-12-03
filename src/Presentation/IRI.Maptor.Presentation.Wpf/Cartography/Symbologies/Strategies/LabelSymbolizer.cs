using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using System;
using System.Globalization;
using System.Windows.Media;

using IRI.Maptor.Extensions;

namespace IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

public class LabelSymbolizer : SymbolizerBase
{
    public override SymbologyType Type => SymbologyType.Label;

    public string? LabelAttribute { get; set; }

    public LabelSymbolizer(VisualParameters labels, string? labelAttribute = null)
    {
        Param = labels;
        LabelAttribute = labelAttribute;
    }

    /// <summary>
    /// The text written for <paramref name="feature"/>: the value of <see cref="LabelAttribute"/>,
    /// or of the feature's own label attribute when this symbolizer names none. Empty when the
    /// feature has no such attribute or no value. A number is written in Persian digits when the
    /// label is right-to-left.
    /// </summary>
    public string GetText(Feature<Point>? feature)
    {
        if (feature is null)
            return string.Empty;

        string? text;

        if (string.IsNullOrEmpty(LabelAttribute))
            text = feature.Label;
        else
            text = feature.Attributes is not null && feature.Attributes.TryGetValue(LabelAttribute, out var value) ? value?.ToString() : null;

        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        if (Param?.IsRtl == true && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            text = text.LatinNumbersToFarsiNumbers();

        return text;
    }


    public static LabelSymbolizer Create(int fontSize, Brush foreground, FontFamily fontFamily, Func<Geometry<Point>, Point> positionFunc, ScaleInterval visibleRange, bool isRtl)
    {
        var param = VisualParameters.CreateLabel(visibleRange, fontSize, foreground, fontFamily, positionFunc, isRtl);

        return new LabelSymbolizer(param);
    }
}
