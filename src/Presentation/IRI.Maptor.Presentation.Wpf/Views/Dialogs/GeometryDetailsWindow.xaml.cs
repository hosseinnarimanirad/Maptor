using MahApps.Metro.Controls;

namespace IRI.Maptor.Presentation.Wpf.Controls.Dialogs;

/// <summary>
/// The geometry details of the current edit in a window of their own: <see cref="MapViewer"/> opens it when the
/// application does not show a <see cref="GeometryDetailsPane"/> itself. Its DataContext is the
/// <see cref="ViewModels.CoordinateEditor.GeometryDetailsViewModel"/>; the map closes it with the details.
/// </summary>
public partial class GeometryDetailsWindow : MetroWindow
{
    public GeometryDetailsWindow()
    {
        InitializeComponent();
    }
}
