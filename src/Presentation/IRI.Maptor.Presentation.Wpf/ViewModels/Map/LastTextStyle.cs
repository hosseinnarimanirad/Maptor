using System;

using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models.MapText;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Map;

/// <summary>
/// Remembers the style the user last gave any text on the map, for the next new text, in
/// <see cref="IMapSettings.Text_LastStyle"/>. The rotation and the width belong to one text and are not remembered.
/// </summary>
public sealed class LastTextStyle
{
    private readonly Func<IMapSettings?> _getSettings;

    public LastTextStyle(Func<IMapSettings?> getSettings)
    {
        _getSettings = getSettings;
    }

    /// <summary>Null when the user has not changed any text's style yet.</summary>
    public MapTextStyle? Current => _getSettings()?.Text_LastStyle;

    /// <summary>
    /// Follows a text's style from now on. The style it already has (a new text, or one read from a file) is not
    /// remembered, only a change of it.
    /// </summary>
    public void Watch(TextboxMarkerViewModel text)
    {
        var known = GetReusableStyle(text);

        text.PropertyChanged += (_, _) =>
        {
            // typing, turning, resizing, and controls that set the value they already show change nothing here
            var style = GetReusableStyle(text);

            if (style == known)
                return;

            known = style;

            if (_getSettings() is { } settings)
                settings.Text_LastStyle = style;
        };
    }

    private static MapTextStyle GetReusableStyle(TextboxMarkerViewModel text)
        => text.ToStyle() with { Rotation = 0, Width = null };
}
