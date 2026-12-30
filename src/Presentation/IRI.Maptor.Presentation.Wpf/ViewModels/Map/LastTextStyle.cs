using System;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models.MapText;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Map;

/// <summary>
/// Remembers the style the user last gave any text on the map, for the next new text, and keeps it in
/// <see cref="IMapSettings.Text_LastStyle"/>.
/// </summary>
public sealed class LastTextStyle
{
    // applications write the settings to disk at every change, and dragging a label's rotate or width
    // handle changes the style at every mouse move: the settings get the style after a short pause
    private const int SaveDelayMilliseconds = 400;

    private readonly Func<IMapSettings?> _getSettings;

    private DispatcherTimer? _saveTimer;

    private MapTextStyle? _unsaved;

    public LastTextStyle(Func<IMapSettings?> getSettings)
    {
        _getSettings = getSettings;
    }

    /// <summary>Null when the user has not changed any text's style yet.</summary>
    public MapTextStyle? Current => _unsaved ?? _getSettings()?.Text_LastStyle;

    /// <summary>
    /// Follows a text's style from now on. The style it already has (a new text, or one read from a file) is not
    /// remembered, only a change of it.
    /// </summary>
    public void Watch(TextboxMarkerViewModel text)
    {
        var known = text.ToStyle();

        text.PropertyChanged += (_, _) =>
        {
            // typing, and controls that set the value they already show, leave the style as it was
            var style = text.ToStyle();

            if (style == known)
                return;

            known = style;

            Remember(style);
        };
    }

    private void Remember(MapTextStyle style)
    {
        _unsaved = style;

        if (_saveTimer is null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SaveDelayMilliseconds) };
            _saveTimer.Tick += (_, _) => Save();
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        _saveTimer?.Stop();

        // no settings yet: the style stays remembered here
        if (_unsaved is null || _getSettings() is not { } settings)
            return;

        settings.Text_LastStyle = _unsaved;
        _unsaved = null;
    }
}
