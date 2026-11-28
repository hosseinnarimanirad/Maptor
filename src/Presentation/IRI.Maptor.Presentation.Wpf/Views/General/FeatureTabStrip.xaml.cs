using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The tabs of the open attribute tables, without the tables. Its DataContext is the map view model
/// (SelectedLayers, CurrentLayer), the same as <see cref="FeatureTabControl"/>.
/// </summary>
public partial class FeatureTabStrip : UserControl
{
    public FeatureTabStrip()
    {
        InitializeComponent();

        // the grey track of every tab strip, until a host says otherwise (follows the theme)
        SetResourceReference(TrackBackgroundProperty, "MahApps.Brushes.Gray9");

        // In a card header the strip sits inside the header's toggle: a press on a tab, or between two
        // tabs, must not fold the card.
        MouseLeftButtonDown += (sender, e) => e.Handled = true;
    }

    /// <summary>
    /// When false (default) the tabs stay on one row that scrolls. When true they wrap onto further rows.
    /// </summary>
    public bool UseMultiRowTabs
    {
        get { return (bool)GetValue(UseMultiRowTabsProperty); }
        set { SetValue(UseMultiRowTabsProperty, value); }
    }
    public static readonly DependencyProperty UseMultiRowTabsProperty =
        DependencyProperty.Register(nameof(UseMultiRowTabs), typeof(bool), typeof(FeatureTabStrip), new PropertyMetadata(false));

    /// <summary>
    /// True: smaller text, lower pills and no padding around them, so the strip fits a 24 px card header
    /// (<see cref="Helpers.CardHeader.IsCompactProperty"/>). False (default): the tab strip of the rest of the app.
    /// </summary>
    public bool IsCompact
    {
        get { return (bool)GetValue(IsCompactProperty); }
        set { SetValue(IsCompactProperty, value); }
    }
    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(FeatureTabStrip), new PropertyMetadata(false));

    /// <summary>The fill of the track behind the tabs; Transparent suits a tinted card header.</summary>
    public Brush? TrackBackground
    {
        get { return (Brush?)GetValue(TrackBackgroundProperty); }
        set { SetValue(TrackBackgroundProperty, value); }
    }
    public static readonly DependencyProperty TrackBackgroundProperty =
        DependencyProperty.Register(nameof(TrackBackground), typeof(Brush), typeof(FeatureTabStrip), new PropertyMetadata(null));
}
