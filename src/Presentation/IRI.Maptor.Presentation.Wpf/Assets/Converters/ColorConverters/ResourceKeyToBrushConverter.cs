using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Converters;

/// <summary>
/// The brush a resource key names, for a view that is given the key by its view model (which knows no brushes).
/// Transparent for no key or a key that names no brush.
/// </summary>
public class ResourceKeyToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string key && key.Length > 0 && Application.Current?.TryFindResource(key) is Brush brush ? brush : Brushes.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
