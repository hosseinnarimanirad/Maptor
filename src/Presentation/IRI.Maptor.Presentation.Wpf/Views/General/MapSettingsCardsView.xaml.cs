using System.Windows.Controls;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// One job: the settings cards every map application shares (identify, snapping, editing, map display, zoom, copying
/// coordinates, attribute table). An application's settings window hosts it next to its own cards. The DataContext is
/// the map's view model: it binds <c>MapSettings</c> and <c>GeneralSettings</c> two-way, so a change applies at once.
/// </summary>
public partial class MapSettingsCardsView : UserControl
{
    public MapSettingsCardsView()
    {
        InitializeComponent();
    }
}
