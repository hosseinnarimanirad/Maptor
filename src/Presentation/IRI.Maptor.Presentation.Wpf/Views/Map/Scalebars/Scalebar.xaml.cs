using System.Globalization;
using System.Windows;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Helpers;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The map's scale bar: a ruler with a round ground length and, optionally, the scale (1:n) and the
/// zoom level. The host gives <see cref="CurrentScale"/> (and <see cref="ZoomLevel"/>); everything
/// that is drawn is worked out here.
/// </summary>
public partial class Scalebar : NotifiableUserControl
{
    public Scalebar()
    {
        InitializeComponent();

        this.Loaded += (sender, e) =>
        {
            // the digits are localized here, not in a binding, so a language switch has to redo them
            LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;
            LocalizationManager.Instance.LanguageChanged += OnLanguageChanged;

            // the scale may have been set before the control had a PresentationSource
            Refresh();
        };

        this.Unloaded += (sender, e) => LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
    {
        if (Dispatcher.CheckAccess())
            Refresh();
        else
            Dispatcher.InvokeAsync(Refresh);
    }

    private void Refresh()
    {
        SetScale(CurrentScale);

        UpdateZoomLevel();
    }

    public void SetScale(double mapScale)
    {
        PresentationSource source = PresentationSource.FromVisual(this);

        if (source?.CompositionTarget == null)
            return;

        if (mapScale <= 0 || double.IsInfinity(mapScale) || double.IsNaN(mapScale))
        {
            this.HasScale = false;
            return;
        }

        // the same pixel size the map viewer derives its scale from
        double dpiX = 96.0 * source.CompositionTarget.TransformToDevice.M11;
        double unitDistance = ScalebarHelper.GetUnitDistance(dpiX);

        var groundLength = ScalebarHelper.ChooseRoundScale(mapScale, unitDistance);

        // no round length fits this scale: show nothing instead of the bar of an earlier scale
        if (groundLength <= 0)
        {
            this.HasScale = false;
            return;
        }

        ScalebarHelper.GetTickLabels(groundLength, out var middleLabel, out var endLabel);

        this.ScaleBarLength = ScalebarHelper.GetScalebarLength(groundLength, mapScale, unitDistance);
        this.StartLabel = LocalizationManager.GetLocalizedNumberString("0");
        this.MiddleLabel = LocalizationManager.GetLocalizedNumberString(middleLabel);
        this.GroundLength = LocalizationManager.GetLocalizedNumberString(endLabel);
        this.CurrentScaleText = LocalizationManager.GetLocalizedNumberString($"1:{(1 / mapScale):N0}");
        this.HasScale = true;
    }

    private void UpdateZoomLevel()
    {
        this.ZoomLevelText = LocalizationManager.GetLocalizedNumberString(ZoomLevel.ToString(CultureInfo.InvariantCulture));

        // a host that asks for the level but gives none must not get "Level -1"
        this.IsZoomLevelShown = ShowZoomLevel && ZoomLevel >= 0;
    }


    public double CurrentScale
    {
        get { return (double)GetValue(CurrentScaleProperty); }
        set { SetValue(CurrentScaleProperty, value); }
    }

    public static readonly DependencyProperty CurrentScaleProperty =
        DependencyProperty.Register(nameof(CurrentScale), typeof(double), typeof(Scalebar), new PropertyMetadata(
            new PropertyChangedCallback((d, dp) => { ((Scalebar)d).SetScale((double)dp.NewValue); })));


    public bool ShowScaleValue
    {
        get { return (bool)GetValue(ShowScaleValueProperty); }
        set { SetValue(ShowScaleValueProperty, value); }
    }

    public static readonly DependencyProperty ShowScaleValueProperty =
        DependencyProperty.Register(nameof(ShowScaleValue), typeof(bool), typeof(Scalebar), new PropertyMetadata(false));


    public bool ShowZoomLevel
    {
        get { return (bool)GetValue(ShowZoomLevelProperty); }
        set { SetValue(ShowZoomLevelProperty, value); }
    }

    public static readonly DependencyProperty ShowZoomLevelProperty =
        DependencyProperty.Register(nameof(ShowZoomLevel), typeof(bool), typeof(Scalebar), new PropertyMetadata(false,
            (d, dp) => ((Scalebar)d).UpdateZoomLevel()));


    /// <summary>
    /// Whether the host's options are open. The options button toggles it; the host binds it to
    /// whatever it opens.
    /// </summary>
    public bool ShowOptions
    {
        get { return (bool)GetValue(ShowOptionsProperty); }
        set { SetValue(ShowOptionsProperty, value); }
    }

    public static readonly DependencyProperty ShowOptionsProperty =
        DependencyProperty.Register(nameof(ShowOptions), typeof(bool), typeof(Scalebar), new PropertyMetadata(false));


    /// <summary>
    /// Shows the options button. Off by default: a host that does not bind <see cref="ShowOptions"/>
    /// has nothing for the button to open.
    /// </summary>
    public bool ShowOptionsButton
    {
        get { return (bool)GetValue(ShowOptionsButtonProperty); }
        set { SetValue(ShowOptionsButtonProperty, value); }
    }

    public static readonly DependencyProperty ShowOptionsButtonProperty =
        DependencyProperty.Register(nameof(ShowOptionsButton), typeof(bool), typeof(Scalebar), new PropertyMetadata(false));


    public int ZoomLevel
    {
        get { return (int)GetValue(ZoomLevelProperty); }
        set { SetValue(ZoomLevelProperty, value); }
    }

    public static readonly DependencyProperty ZoomLevelProperty =
        DependencyProperty.Register(nameof(ZoomLevel), typeof(int), typeof(Scalebar), new PropertyMetadata(-1,
            (d, dp) => ((Scalebar)d).UpdateZoomLevel()));


    /// <summary>
    /// True: one length above a bracket, as on the web maps. False (default): an alternating bar
    /// with 0, half and full length.
    /// </summary>
    public bool IsGoogleStyle
    {
        get { return (bool)GetValue(IsGoogleStyleProperty); }
        set { SetValue(IsGoogleStyleProperty, value); }
    }

    public static readonly DependencyProperty IsGoogleStyleProperty =
        DependencyProperty.Register(nameof(IsGoogleStyle), typeof(bool), typeof(Scalebar), new PropertyMetadata(false));


    // What the view draws. Set only by this control; the scale changes with every mouse move
    // (it is the scale at the pointer), so a value that did not change raises nothing.

    private bool _hasScale;
    public bool HasScale
    {
        get { return _hasScale; }
        private set
        {
            if (_hasScale == value)
                return;

            _hasScale = value;
            RaisePropertyChanged();
        }
    }

    private string _currentScaleText = string.Empty;
    public string CurrentScaleText
    {
        get { return _currentScaleText; }
        private set
        {
            if (_currentScaleText == value)
                return;

            _currentScaleText = value;
            RaisePropertyChanged();
        }
    }

    private string _startLabel = string.Empty;
    public string StartLabel
    {
        get { return _startLabel; }
        private set
        {
            if (_startLabel == value)
                return;

            _startLabel = value;
            RaisePropertyChanged();
        }
    }

    private string _middleLabel = string.Empty;
    public string MiddleLabel
    {
        get { return _middleLabel; }
        private set
        {
            if (_middleLabel == value)
                return;

            _middleLabel = value;
            RaisePropertyChanged();
        }
    }

    private string _groundLength = string.Empty;
    /// <summary>
    /// The ground length of the whole bar, with its unit ("500 m", "2 km").
    /// </summary>
    public string GroundLength
    {
        get { return _groundLength; }
        private set
        {
            if (_groundLength == value)
                return;

            _groundLength = value;
            RaisePropertyChanged();
        }
    }

    private double _scaleBarLength = 150;
    public double ScaleBarLength
    {
        get { return _scaleBarLength; }
        private set
        {
            if (_scaleBarLength == value)
                return;

            _scaleBarLength = value;
            RaisePropertyChanged();
        }
    }

    private string _zoomLevelText = string.Empty;
    public string ZoomLevelText
    {
        get { return _zoomLevelText; }
        private set
        {
            if (_zoomLevelText == value)
                return;

            _zoomLevelText = value;
            RaisePropertyChanged();
        }
    }

    private bool _isZoomLevelShown;
    public bool IsZoomLevelShown
    {
        get { return _isZoomLevelShown; }
        private set
        {
            if (_isZoomLevelShown == value)
                return;

            _isZoomLevelShown = value;
            RaisePropertyChanged();
        }
    }
}
