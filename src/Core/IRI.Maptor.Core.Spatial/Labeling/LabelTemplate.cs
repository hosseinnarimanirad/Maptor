using System;
using System.Text;
using System.Globalization;
using System.Collections.Generic;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>One piece of a <see cref="LabelTemplate"/>: fixed text, or a field (with an optional number format).</summary>
public readonly struct LabelTemplatePart
{
    public LabelTemplatePart(bool isField, string text, string? format = null)
    {
        IsField = isField;
        Text = text;
        Format = format;
    }

    public bool IsField { get; }

    /// <summary>The fixed text, or the field's name.</summary>
    public string Text { get; }

    public string? Format { get; }
}

/// <summary>
/// A label's text as a template: fixed text with fields in braces, like <c>{number} / {line}</c>
/// or <c>{length:0.0} km</c>. It reads the template once and makes the text for a feature's
/// attributes. <c>{{</c> and <c>}}</c> write a brace; <c>\n</c> starts a new line.
/// </summary>
public sealed class LabelTemplate
{
    // what may be left hanging at an end of the text when a field at that end had no value
    private static readonly char[] _separators = { ' ', '\t', '/', '\\', '-', '–', '|', ',', '،', ':', ';', '·' };

    private readonly List<LabelTemplatePart> _parts;

    private LabelTemplate(List<LabelTemplatePart> parts)
    {
        _parts = parts;
    }

    public IReadOnlyList<LabelTemplatePart> Parts => _parts;

    /// <summary>True when the text is a template and not the plain name of a field.</summary>
    public static bool IsTemplate(string? text) => text is not null && text.IndexOf('{') >= 0;

    /// <summary>The template text that writes this field and nothing else.</summary>
    public static string ForField(string field, string? format = null)
        => string.IsNullOrEmpty(format) ? "{" + field + "}" : "{" + field + ":" + format + "}";

    /// <summary>Fixed text as it is written inside a template.</summary>
    public static string Escape(string text) => text.Replace("{", "{{").Replace("}", "}}").Replace("\n", "\\n");

    public static LabelTemplate Parse(string? template)
    {
        var parts = new List<LabelTemplatePart>();

        var text = new StringBuilder();

        template ??= string.Empty;

        for (var i = 0; i < template.Length; i++)
        {
            var character = template[i];

            var next = i + 1 < template.Length ? template[i + 1] : '\0';

            if ((character == '{' && next == '{') || (character == '}' && next == '}'))
            {
                text.Append(character);
                i++;
            }
            else if (character == '\\' && next == 'n')
            {
                text.Append('\n');
                i++;
            }
            else if (character == '{')
            {
                var end = template.IndexOf('}', i + 1);

                // a brace that is never closed is text
                if (end < 0)
                {
                    text.Append(character);
                    continue;
                }

                var inner = template.Substring(i + 1, end - i - 1);

                var colon = inner.IndexOf(':');

                var field = (colon < 0 ? inner : inner.Substring(0, colon)).Trim();

                var format = colon < 0 ? null : inner.Substring(colon + 1).Trim();

                if (field.Length > 0)
                {
                    if (text.Length > 0)
                    {
                        parts.Add(new LabelTemplatePart(false, text.ToString()));
                        text.Clear();
                    }

                    parts.Add(new LabelTemplatePart(true, field, string.IsNullOrEmpty(format) ? null : format));
                }

                i = end;
            }
            else if (character != '\r')
            {
                text.Append(character);
            }
        }

        if (text.Length > 0)
            parts.Add(new LabelTemplatePart(false, text.ToString()));

        return new LabelTemplate(parts);
    }

    /// <summary>The template's text again, from its parts.</summary>
    public override string ToString()
    {
        var result = new StringBuilder();

        foreach (var part in _parts)
            result.Append(part.IsField ? ForField(part.Text, part.Format) : Escape(part.Text));

        return result.ToString();
    }

    /// <summary>
    /// The text for these attributes. Empty when none of the fields has a value; a field without
    /// one is left out, and what it leaves hanging at an end of the text (a separator) with it.
    /// <paramref name="convertValue"/> may change a field's text (digits of another script).
    /// </summary>
    public string Format(IDictionary<string, object>? attributes, Func<string, string>? convertValue = null)
    {
        var result = new StringBuilder();

        var hasValue = false;

        var hasField = false;

        foreach (var part in _parts)
        {
            if (!part.IsField)
            {
                result.Append(part.Text);
                continue;
            }

            hasField = true;

            object? value = null;

            attributes?.TryGetValue(part.Text, out value);

            string? text;

            if (value is null || value is DBNull)
                text = null;
            else if (part.Format is not null && value is IFormattable formattable)
                text = formattable.ToString(part.Format, CultureInfo.InvariantCulture);
            else
                text = value.ToString();

            if (string.IsNullOrWhiteSpace(text))
                continue;

            hasValue = true;

            result.Append(convertValue is null ? text : convertValue(text!));
        }

        if (hasField && !hasValue)
            return string.Empty;

        return hasField ? result.ToString().Trim(_separators) : result.ToString().Trim();
    }
}
