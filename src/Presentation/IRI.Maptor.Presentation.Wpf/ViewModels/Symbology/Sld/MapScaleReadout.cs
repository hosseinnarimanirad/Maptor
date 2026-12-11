using System;
using System.Globalization;

using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

/// <summary>
/// Where the live map stands now, for the SLD editor's scale range: its zoom level, its Web Mercator scale
/// (the number a rule's limits are compared with) and the ground scale at the map centre (the number the
/// scale bar shows). Empty until <see cref="Update"/> is called; an editor opened without a map leaves it so.
/// </summary>
public class MapScaleReadout : Notifier
{
    /// <summary>The map's Web Mercator scale as a denominator (36,000 for 1:36,000); null without a map.</summary>
    public double? ScaleDenominator { get; private set; }

    /// <summary>Latitude of the map centre in degrees.</summary>
    public double Latitude { get; private set; }

    public bool HasValue => ScaleDenominator.HasValue;

    /// <summary>"Map now: level 14.2, scale 1:36,000 (about 1:29,500 on the ground at the map centre)".</summary>
    public string Text
    {
        get
        {
            if (!ScaleDenominator.HasValue)
                return string.Empty;

            var mapScale = 1.0 / ScaleDenominator.Value;

            var level = WebMercatorUtility.GetFractionalZoomLevel(mapScale);

            var groundDenominator = 1.0 / WebMercatorUtility.WebMercatorScaleToMapScale(mapScale, Latitude);

            return string.Format(
                LocalizationManager.Instance["sldEditor_scale_mapNow"],
                level.ToString("0.#", CultureInfo.InvariantCulture),
                ScaleDenominator.Value.ToString("#,0", CultureInfo.InvariantCulture),
                groundDenominator.ToString("#,0", CultureInfo.InvariantCulture));
        }
    }

    /// <param name="mapScale">The map's Web Mercator scale as a fraction (0.0002 for 1:5,000).</param>
    /// <param name="latitude">Latitude of the map centre in degrees.</param>
    public void Update(double mapScale, double latitude)
    {
        if (!(mapScale > 0) || double.IsInfinity(mapScale))
            return;

        ScaleDenominator = 1.0 / mapScale;
        Latitude = Math.Max(-85, Math.Min(85, latitude));

        RaisePropertyChanged(nameof(ScaleDenominator));
        RaisePropertyChanged(nameof(Latitude));
        RaisePropertyChanged(nameof(HasValue));
        RaisePropertyChanged(nameof(Text));
    }
}
