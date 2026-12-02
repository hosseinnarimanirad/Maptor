using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows.Data;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Presentation.Wpf.Converters;

public class SrsTypeToDescriptionConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is CoordinateDisplayMode srsType)
        {
            // "short": the few letters a button has room for (the geometry details pane's coordinate system button)
            if (parameter as string == "short")
                return srsType switch
                {
                    CoordinateDisplayMode.UTM => "UTM",
                    CoordinateDisplayMode.WebMercator => "Web Mercator",
                    CoordinateDisplayMode.GeodeticDecimal => "DD",
                    CoordinateDisplayMode.GeodeticDms => "DMS",
                    _ => srsType.ToString()
                };

            return srsType switch
            {
                CoordinateDisplayMode.UTM => "UTM",
                CoordinateDisplayMode.WebMercator => "Web Mercator",
                CoordinateDisplayMode.GeodeticDecimal => "Geodetic (Decimal Degrees)",
                CoordinateDisplayMode.GeodeticDms => "Geodetic (DMS)",
                _ => srsType.ToString()
            };
        }
        return value?.ToString() ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}




