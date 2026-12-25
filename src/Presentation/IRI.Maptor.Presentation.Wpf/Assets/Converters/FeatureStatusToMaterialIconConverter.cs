using System;
using MaptorIconKind = IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind;
using System.Globalization;
using System.Windows.Data;
using IRI.Maptor.Core.Common.Enums;

namespace IRI.Maptor.Presentation.Wpf.Converters;

public class FeatureStatusToMaterialIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            FeatureStatus.New => MaptorIconKind.NewFeature,
            FeatureStatus.Updated => MaptorIconKind.Edit,
            FeatureStatus.Removed or FeatureStatus.CanceledNew => MaptorIconKind.RemovedFeature,
            _ => MaptorIconKind.None
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}
