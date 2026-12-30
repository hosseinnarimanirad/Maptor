using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models.CadExport;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;

/// <summary>The "export to CAD" window: which layers of the map to write, and in which coordinate system.</summary>
public class CadExportDialogViewModel : TickListDialogViewModel<CadExportLayerItem>
{
    /// <param name="mapScale">The map's Web Mercator scale as a fraction; the layers shown at it are ticked at first.</param>
    /// <param name="webMercatorCenter">The middle of the map: its UTM zone is offered at first.</param>
    public CadExportDialogViewModel(IEnumerable<VectorLayer> layers, double mapScale, Point webMercatorCenter)
        : base(layers.Select(l => new CadExportLayerItem(l, l.CanRenderLayer(mapScale))).ToList())
    {
        var center = MapProjects.WebMercatorToGeodeticWgs84(webMercatorCenter);

        // a drawing is in metres
        SrsChoice.SelectedSrsOption = SrsChoice.AvailableSrsOptions.First(o => o.IsUtm);
        SrsChoice.UtmZone = MapProjects.FindUtmZone(center.X);
        SrsChoice.IsNorthHemisphere = center.Y >= 0;

        HintText = string.Format(LocalizationManager.Instance.CurrentCulture, LocalizationManager.Instance["dialog_cadExport_hint"], Math.Round(1 / mapScale));

        ExportCommand = new RelayCommand(_ => Close(true), _ => SelectedCount > 0);
    }

    public string Title => LocalizationManager.Instance["dialog_cadExport_title"];

    /// <summary>What the file will hold.</summary>
    public string HintText { get; }

    public RelayCommand ExportCommand { get; }

    public IReadOnlyList<VectorLayer> SelectedLayers => Items.Where(i => i.IsSelected).Select(i => i.Layer).ToList();

    protected override void OnSelectionChanged()
    {
        base.OnSelectionChanged();

        ExportCommand.RaiseCanExecuteChanged();
    }
}
