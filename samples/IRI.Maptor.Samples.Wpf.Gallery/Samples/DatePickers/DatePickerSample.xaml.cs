using System;
using System.Windows.Controls;
using IRI.Maptor.Presentation.Wpf.Localization;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.DatePickers;

public partial class DatePickerSample : UserControl
{
    public DatePickerSample()
    {
        InitializeComponent();

        languageCombo.DataContext = new LanguageSelectorViewModel();

        picker.SelectedDate = DateTime.Today;

        limitedPicker.EarliestDate = DateTime.Today;
        limitedPicker.LatestDate = DateTime.Today.AddDays(30);
        limitedPicker.SelectedDate = DateTime.Today;
    }
}
