using System;
using System.Globalization;
using System.Windows.Data;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Controls;

namespace IRI.Maptor.Presentation.Wpf.Converters;

public class GeometryTypeToMaterialIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is GeometryType geometryType)
        {
            return geometryType switch
            {
                GeometryType.Point => MaptorIconKind.PointFeature,
                GeometryType.MultiPoint => MaptorIconKind.PointFeature,

                GeometryType.LineString => MaptorIconKind.PolylineFeature,
                GeometryType.MultiLineString => MaptorIconKind.PolylineFeature,

                GeometryType.Polygon => MaptorIconKind.PolygonFeature,
                GeometryType.MultiPolygon => MaptorIconKind.PolygonFeature,

                _ => MaptorIconKind.None// Default fallback
            };
        }
        return MaptorIconKind.None; // Default fallback
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}