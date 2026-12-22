using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Spatial.Labeling;

namespace IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

public class LabelSymbolizer : SymbolizerBase
{
    public override SymbologyType Type => SymbologyType.Label;

    private string? _labelAttribute;

    // read once, when the label text is set
    private LabelTemplate? _template;

    /// <summary>
    /// What the label says: the name of a field, or a template of fixed text and fields in braces
    /// (<see cref="LabelTemplate"/>), like <c>{number} / {line}</c>.
    /// </summary>
    public string? LabelAttribute
    {
        get => _labelAttribute;
        set
        {
            _labelAttribute = value;

            _template = LabelTemplate.IsTemplate(value) ? LabelTemplate.Parse(value) : null;
        }
    }

    /// <summary>The filter's fields and the fields the label text is made of (a feature's own "Label" when none is named).</summary>
    public override IReadOnlyCollection<string>? UsedFields
    {
        get
        {
            if (base.UsedFields is not { } filterFields)
                return null;

            IEnumerable<string> labelFields = _template is not null
                ? _template.Parts.Where(part => part.IsField).Select(part => part.Text)
                : new[] { string.IsNullOrEmpty(LabelAttribute) ? IRI.Maptor.Extensions.MapTextSld.LabelAttribute : LabelAttribute };

            return filterFields.Concat(labelFields).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public LabelSymbolizer(VisualParameters labels, string? labelAttribute = null)
    {
        Param = labels;
        LabelAttribute = labelAttribute;
    }

    /// <summary>
    /// The text written for <paramref name="feature"/>: the value of <see cref="LabelAttribute"/>
    /// (or what its template makes of the feature's attributes), or of the feature's own label
    /// attribute when this symbolizer names none. Empty when the feature has no such attribute or
    /// no value. A number is written in Persian digits when the label is right-to-left.
    /// </summary>
    public string GetText(Feature<Point>? feature)
    {
        if (feature is null)
            return string.Empty;

        if (_template is not null)
            return _template.Format(feature.Attributes, Param?.IsRtl == true ? ToRtlDigits : null);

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


    private static string ToRtlDigits(string text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? text.LatinNumbersToFarsiNumbers() : text;

    public static LabelSymbolizer Create(int fontSize, Brush foreground, FontFamily fontFamily, Func<Geometry<Point>, Point> positionFunc, ScaleInterval visibleRange, bool isRtl)
    {
        var param = VisualParameters.CreateLabel(visibleRange, fontSize, foreground, fontFamily, positionFunc, isRtl);

        return new LabelSymbolizer(param);
    }
}
