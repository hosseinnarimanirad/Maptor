using System;
using System.Text;
using System.Collections.Generic;

using IRI.Maptor.Core.Spatial.Labeling;

namespace IRI.Maptor.Core.Ogc.SLD;

/// <summary>
/// A TextSymbolizer's label as a label text (the plain name of a field, or a
/// <see cref="LabelTemplate"/>) and back. Nothing else.
/// </summary>
/// <remarks>
/// A template is written twice: as SLD's own mixed content (text between PropertyName elements),
/// which other tools read, and whole in a vendor option, which keeps what mixed content loses
/// (a number format, text that is only spaces). Reading prefers the vendor option.
/// </remarks>
public static class SldLabelTemplate
{
    public const string VendorOptionName = "maptor:labelTemplate";

    /// <summary>The label text of the symbolizer; empty when it names none.</summary>
    public static string Read(TextSymbolizer? symbolizer)
    {
        if (symbolizer is null)
            return string.Empty;

        if (symbolizer.VendorOptions is not null)
        {
            foreach (var option in symbolizer.VendorOptions)
            {
                if (string.Equals(option?.Name, VendorOptionName, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(option!.Value))
                    return option.Value;
            }
        }

        var items = symbolizer.Label?.Items;

        if (items is null || items.Length == 0)
            return string.Empty;

        // one property and nothing else: the plain field name, as before templates
        if (items.Length == 1 && items[0] is LabelPropertyName only)
            return only.Name ?? string.Empty;

        var result = new StringBuilder();

        foreach (var item in items)
        {
            switch (item)
            {
                case LabelPropertyName property when !string.IsNullOrWhiteSpace(property.Name):
                    result.Append(LabelTemplate.ForField(property.Name.Trim()));
                    break;

                case LabelLiteral literal when literal.Text is not null:
                    result.Append(LabelTemplate.Escape(literal.Text));
                    break;

                case string text:
                    result.Append(LabelTemplate.Escape(text));
                    break;
            }
        }

        return result.ToString();
    }

    /// <summary>Writes the label text into the symbolizer: its Label, and the vendor option for a template.</summary>
    public static void Write(TextSymbolizer symbolizer, string? labelText)
    {
        if (symbolizer is null)
            throw new ArgumentNullException(nameof(symbolizer));

        labelText ??= string.Empty;

        symbolizer.VendorOptions?.RemoveAll(option => string.Equals(option?.Name, VendorOptionName, StringComparison.OrdinalIgnoreCase));

        if (!LabelTemplate.IsTemplate(labelText))
        {
            symbolizer.Label = new Label { PropertyName = labelText };

            return;
        }

        var items = new List<object>();

        foreach (var part in LabelTemplate.Parse(labelText).Parts)
        {
            if (part.IsField)
                items.Add(new LabelPropertyName { Name = part.Text });
            else
                items.Add(part.Text);
        }

        symbolizer.Label = new Label { Items = items.ToArray() };

        symbolizer.VendorOptions ??= new List<VendorOption>();

        symbolizer.VendorOptions.Add(new VendorOption { Name = VendorOptionName, Value = labelText });
    }
}
