using MaptorIconKind = IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind;
using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.Models;

public class FeatureTableCommand : Notifier, IFeatureTableCommand
{

    private RelayCommand _command;
    public RelayCommand Command
    {
        get { return _command; }
        set
        {
            _command = value;
            RaisePropertyChanged();
        }
    }


    public MaptorIconKind IconKind { get; init; }

    private string _pathMarkup;
    public string PathMarkup
    {
        get { return _pathMarkup; }
        set
        {
            _pathMarkup = value;
            RaisePropertyChanged();
        }
    }


    private bool _isEnabled = true;
    public bool IsEnabled
    {
        get { return _isEnabled; }
        set
        {
            _isEnabled = value;
            RaisePropertyChanged();
        }
    }


    private string _toolTip;
    public string ToolTip
    {
        get { return _toolTip; }
        set
        {
            _toolTip = value;
            RaisePropertyChanged();
        }
    }


    private bool _isCommandVisible = true;
    public bool IsCommandVisible
    {
        get { return _isCommandVisible; }
        set
        {
            _isCommandVisible = value;
            RaisePropertyChanged();
        }
    }


    //public ILayer Layer { get; set; }


  
}
 
