using System;
using IRI.Maptor.Presentation.Wpf.Controls;
using System.Globalization;
using System.Windows.Data;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Presentation.Wpf.Converters;

public class SrsTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (targetType == typeof(MaptorIconKind))
            return value is CoordinateDisplayMode.GeodeticDecimal or CoordinateDisplayMode.GeodeticDms
                ? MaptorIconKind.DataCatalog : MaptorIconKind.MapDisplay;

        if (value is CoordinateDisplayMode srsType)
        {
            // Map icon for map projections (UTM, WebMercator)
            // Earth icon for geodetic coordinates
            return srsType switch
            {
                CoordinateDisplayMode.UTM => "Map",
                CoordinateDisplayMode.WebMercator => "Map",
                CoordinateDisplayMode.GeodeticDecimal => "Earth",
                CoordinateDisplayMode.GeodeticDms => "Earth",
                _ => "Map"
            };
        }
        return "Map";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}




