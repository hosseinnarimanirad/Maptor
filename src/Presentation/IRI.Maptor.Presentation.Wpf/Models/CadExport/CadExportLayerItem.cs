using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;

namespace IRI.Maptor.Presentation.Wpf.Models.CadExport;

/// <summary>One row of the "export to CAD" window: a layer of the map, whether it may be exported and whether it is ticked.</summary>
public class CadExportLayerItem : Notifier, ITickListItem
{
    private bool _isSelected;

    public CadExportLayerItem(VectorLayer layer, bool isSelected)
    {
        Layer = layer;
        IsSelected = isSelected;
    }

    public VectorLayer Layer { get; }

    public string Title => Layer.LayerName;

    public bool IsAvailable => Layer.IsExportAllowed;

    /// <summary>Why the layer cannot be exported; null when it can.</summary>
    public string? UnavailableReason => IsAvailable ? null : LocalizationManager.Instance["dialog_cadExport_notAllowed"];

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            var newValue = value && IsAvailable;

            if (_isSelected == newValue)
                return;

            _isSelected = newValue;
            RaisePropertyChanged();
        }
    }
}
