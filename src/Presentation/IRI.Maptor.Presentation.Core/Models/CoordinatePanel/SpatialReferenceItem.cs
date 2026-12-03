using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Presentation.Core.Models;

public class SpatialReferenceItem : Notifier, IDisposable
{
    private CopyCoordinateOptions _copyCoordinateOptions;

    private CoordinateDisplayMode _coordinateDisplayMode;
    public CoordinateDisplayMode CoordinateDisplayMode
    {
        get { return _coordinateDisplayMode; }
        set
        {
            _coordinateDisplayMode = value;
            RaisePropertyChanged();
        }
    }


    public SpatialReferenceItem(
        CoordinateDisplayMode coordinateDisplayMode,
        string titleItemResourceKey,
        string subTitleItemResourceKey,
        string xLabelResourceKey,
        string yLabelResourceKey,
        string? zoneItemResourceKey = "")
    {
        CoordinateDisplayMode = coordinateDisplayMode;

        TitleItemResourceKey = titleItemResourceKey;

        SubTitleItemResourceKey = subTitleItemResourceKey;

        XLabelItemResourceKey = xLabelResourceKey;

        YLabelItemResourceKey = yLabelResourceKey;

        ZoneItemResourceKey = zoneItemResourceKey;

        LocalizationManager.Instance.LanguageChanged += OnLanguageChanged;

        _copyCoordinateOptions = new CopyCoordinateOptions()
        {
            // About a metre on the ground for both kinds of unit; the same as the defaults of the
            // copy-to-clipboard settings, which the map hands in through SetPrecision. A mouse
            // position is not known better than a pixel, so 6 and 3 decimals (11 cm, 1 mm) were
            // digits with nothing behind them.
            UseThousandSeparator = true,
            LatLongPrecision = 5,
            XyPrecision = 2
        };
    }

    private void OnLanguageChanged()
    {
        RaisePropertyChanged(nameof(TitleItem));
        RaisePropertyChanged(nameof(SubTitleItem));
        RaisePropertyChanged(nameof(ZoneItem));
        RaisePropertyChanged(nameof(XLabelItem));
        RaisePropertyChanged(nameof(YLabelItem));

        // the digits follow the language
        RaiseWidthTextsChanged();
    }

    public void Update(Point geodeticPoint)
    {
        var format = Format(geodeticPoint);

        XValue = LocalizationManager.GetLocalizedNumberString(format.x);
        YValue = LocalizationManager.GetLocalizedNumberString(format.y);

        // The zone with its hemisphere, as in "UTM zone 18 N": without it a northing reads the same
        // on both sides of the equator. N and S stay Latin in every language, like E and W in DMS.
        var hemisphere = geodeticPoint.Y >= 0 ? "N" : "S";

        ZoneNumber = LocalizationManager.GetLocalizedNumberString($"{MapProjects.FindUtmZone(geodeticPoint.X)} {hemisphere}");
    }

    /// <summary>The position as the two texts of this system, in Latin digits.</summary>
    private (string x, string y) Format(Point geodeticPoint)
    {
        // With a hemisphere letter and unsigned parts. The shared formatter's DMS text carries the
        // sign on the minutes and the seconds too (-074° -02' -40.20"), which is unreadable west of
        // Greenwich and south of the equator.
        if (CoordinateDisplayMode == CoordinateDisplayMode.GeodeticDms)
        {
            var secondDecimals = Math.Clamp(_copyCoordinateOptions.LatLongPrecision - 3, 0, 4);

            return (DegreeHelper.ToDmsWithHemisphere(geodeticPoint.X, isLatitude: false, secondDecimals),
                    DegreeHelper.ToDmsWithHemisphere(geodeticPoint.Y, isLatitude: true, secondDecimals));
        }

        return CoordinateHelper.Format(MapProjects.GeodeticWgs84ToWebMercator(geodeticPoint), CoordinateDisplayMode, _copyCoordinateOptions);
    }

    /// <summary>
    /// How many decimals the values show: <paramref name="latLongPrecision"/> for degrees,
    /// <paramref name="xyPrecision"/> for metres. Seconds of arc get three fewer than degrees, which
    /// is about the same distance on the ground.
    /// </summary>
    public void SetPrecision(int latLongPrecision, int xyPrecision)
    {
        if (_copyCoordinateOptions.LatLongPrecision == latLongPrecision && _copyCoordinateOptions.XyPrecision == xyPrecision)
            return;

        _copyCoordinateOptions.LatLongPrecision = latLongPrecision;
        _copyCoordinateOptions.XyPrecision = xyPrecision;

        RaiseWidthTextsChanged();
    }

    #region Width texts

    // Positions (longitude, latitude) whose texts are as long as this system's texts get: both
    // signs at the edge of the world, and the equator at a zone's edges and middle, where UTM's
    // easting and its southern northing (just under 10,000,000) are longest.
    private static readonly Point[] _widestPositions =
    [
        new Point(-179.999999, -84.999999),
        new Point(179.999999, 84.999999),
        new Point(0.000001, -0.000001),
        new Point(5.999999, 0.000001),
        new Point(3, -0.000001),
    ];

    /// <summary>
    /// The widest text <see cref="XValue"/> can be: the longest one over the positions above, with
    /// every digit replaced by 8 and every letter by W. The view lays it out unseen behind the
    /// value, so the field keeps one width while the mouse moves.
    /// </summary>
    public string XWidthText => GetWidthText(format => format.x);

    /// <summary>The widest text <see cref="YValue"/> can be. See <see cref="XWidthText"/>.</summary>
    public string YWidthText => GetWidthText(format => format.y);

    /// <summary>The widest text <see cref="ZoneNumber"/> can be.</summary>
    public string ZoneWidthText => LocalizationManager.GetLocalizedNumberString("88 N");

    private string GetWidthText(Func<(string x, string y), string> pick)
    {
        var longest = string.Empty;

        foreach (var position in _widestPositions)
        {
            string text;

            try
            {
                text = pick(Format(position)) ?? string.Empty;
            }
            catch
            {
                continue;
            }

            if (text.Length > longest.Length)
                longest = text;
        }

        // W for a hemisphere letter: the longest text may happen to end in S, and N is wider.
        var widest = new string(longest.Select(c => char.IsDigit(c) ? '8' : char.IsLetter(c) ? 'W' : c).ToArray());

        return LocalizationManager.GetLocalizedNumberString(widest);
    }

    private void RaiseWidthTextsChanged()
    {
        RaisePropertyChanged(nameof(XWidthText));
        RaisePropertyChanged(nameof(YWidthText));
        RaisePropertyChanged(nameof(ZoneWidthText));
    }

    #endregion

    /// <summary>Empties the values, for a position that cannot be shown.</summary>
    public void Clear()
    {
        XValue = string.Empty;
        YValue = string.Empty;
        ZoneNumber = string.Empty;
    }


    private string TitleItemResourceKey { get; set; }
    public string TitleItem => LocalizationManager.Instance[TitleItemResourceKey];


    private string SubTitleItemResourceKey { get; set; }
    public string SubTitleItem => LocalizationManager.Instance[SubTitleItemResourceKey];


    private string? ZoneItemResourceKey { get; set; }
    public string ZoneItem => string.IsNullOrWhiteSpace(ZoneItemResourceKey) ? string.Empty : LocalizationManager.Instance[ZoneItemResourceKey];


    private string XLabelItemResourceKey { get; set; }
    public string XLabelItem => LocalizationManager.Instance[XLabelItemResourceKey];


    private string YLabelItemResourceKey { get; set; }
    public string YLabelItem => LocalizationManager.Instance[YLabelItemResourceKey];


    private bool _isZoneVisible = false;
    public bool IsZoneVisible
    {
        get { return _isZoneVisible; }
        set
        {
            _isZoneVisible = value;
            RaisePropertyChanged();
        }
    }


    private string _zoneNumber;
    public string ZoneNumber
    {
        get { return _zoneNumber; }
        set
        {
            _zoneNumber = value;
            RaisePropertyChanged();
        }
    }


    private string _xValue;
    public string XValue
    {
        get { return _xValue; }
        set
        {
            _xValue = value;
            RaisePropertyChanged();
        }
    }


    private string _yValue;
    public string YValue
    {
        get { return _yValue; }
        set
        {
            _yValue = value;
            RaisePropertyChanged();
        }
    }


    private bool _isVisible = true;
    public bool IsVisible
    {
        get { return _isVisible; }
        set
        {
            _isVisible = value;
            RaisePropertyChanged();
        }
    }


    private bool _isSelected;

    /// <summary>
    /// Whether this is the system its panel shows. The panel's view model keeps the flags of its
    /// items in step and listens to this property for the user's choice.
    /// </summary>
    public bool IsSelected
    {
        get { return _isSelected; }
        set
        {
            if (_isSelected == value)
                return;

            _isSelected = value;
            RaisePropertyChanged();
        }
    }



    #region IDispose

    private bool _disposed = false;

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                // Dispose managed resources
                LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;
            }

            // Dispose unmanaged resources here if any
            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    #endregion
}
