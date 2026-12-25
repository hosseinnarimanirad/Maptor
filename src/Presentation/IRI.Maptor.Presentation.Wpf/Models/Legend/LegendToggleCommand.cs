using MaptorIconKind = IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind;
using System;
using System.Linq;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.Events;
using IRI.Maptor.Presentation.Wpf.Layers;

namespace IRI.Maptor.Presentation.Wpf.Models.Legend;

public class LegendToggleCommand : LegendCommandBase
{
    private bool _isSelected;
    public bool IsSelected
    {
        get { return _isSelected; }
        set
        {
            _isSelected = value;
            RaisePropertyChanged();

            Command?.Execute(value);
        }
    }


    public MaptorIconKind NotSelectedIconKind { get; init; }

    private string _notSelectedPathMarkup;
    public string NotSelectedPathMarkup
    {
        get { return _notSelectedPathMarkup; }
        set
        {
            _notSelectedPathMarkup = value;
            RaisePropertyChanged();
        }
    }


    public LegendToggleCommand()
    {
        LocalizationManager.Instance.LanguageChanged += Instance_LanguageChanged;
    }

    private void Instance_LanguageChanged()
    {
        RaisePropertyChanged(nameof(ToolTip));
    }

    public static LegendToggleCommand CreateToggleLayerLabelCommand(MapViewModelBase map, SymbolizableLayer layer/*, LabelParameters labels*/)
    {
        LegendToggleCommand result = new LegendToggleCommand
        {
            IconKind = MaptorIconKind.LayerLabels,
            NotSelectedIconKind = MaptorIconKind.LayerLabelsOff,
            ToolTipResourceKey = nameof(IRI.Maptor.Presentation.Core.Properties.Resources.cmd_legendItem_toggleLayerLabel),
            Layer = layer,
            //IsSelected = layer.Labels?.IsOn == true
            IsSelected = layer.GetDefaultLabelParams()?.IsSelected == true
        };

        EventHandler<double> map_OnZoomChanged = (sender, e) => { result.IsEnabled = layer?.GetDefaultLabelParams()?.IsInScaleRange(1.0 / e) == true; };

        map.OnZoomChanged -= map_OnZoomChanged;
        map.OnZoomChanged += map_OnZoomChanged;

        //EventHandler<CustomEventArgs<VisualParameters>> _onIsOnChanged = (sender, e) => map.RefreshLayerVisibility(result.Layer);

        //EventHandler<CustomEventArgs<VisualParameters>> layer_OnLabelChanged = (sender, e) =>
        //{
        //    if (e.Arg != null)
        //    {
        //        e.Arg.OnIsOnChanged -= _onIsOnChanged;
        //        e.Arg.OnIsOnChanged += _onIsOnChanged;
        //    }
        //};

        //layer.OnLabelChanged -= layer_OnLabelChanged;
        //layer.OnLabelChanged += layer_OnLabelChanged;

        //layer.Labels = labels;

        result.Command = new RelayCommand(param =>
         {
             if (layer is null)
                 return;

             var label = layer.GetDefaultLabelParams();

             if (label is null)
                 return;

             //label.OnIsOnChanged -= _onIsOnChanged;
             //label.OnIsOnChanged += _onIsOnChanged;

             label.IsSelected = result.IsSelected;

             map.RefreshLayerVisibility(result.Layer);
         });

        return result;
    }

    /// <summary>
    /// Switches the label of <paramref name="layer"/> on or off from code (a project that is opened), and
    /// keeps the layer's label toggle in step with it: the toggle remembers its own state, so setting the
    /// label alone would leave the button showing the old one. A layer without a label is left alone.
    /// The layer is drawn again only when its toggle changes; a caller that changes more refreshes the map itself.
    /// </summary>
    public static void SetLayerLabel(SymbolizableLayer layer, bool isOn)
    {
        var label = layer.GetDefaultLabelParams();

        if (label is null)
            return;

        label.IsSelected = isOn;

        var toggle = layer.Commands?.OfType<LegendToggleCommand>().FirstOrDefault();

        if (toggle is not null && toggle.IsSelected != isOn)
            toggle.IsSelected = isOn;
    }

    //private static void Map_OnZoomChanged(object? sender, double e)
    //{
    //    throw new NotImplementedException();
    //}
}
