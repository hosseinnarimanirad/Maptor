using System;
using System.Globalization;
using System.Windows.Data;

namespace IRI.Maptor.Presentation.Wpf.Converters;

/// <summary>
/// Formats a value with a format string that is itself localized, which a plain
/// Binding cannot do (StringFormat is not bindable).
/// values[0] = the value, values[1] = the format string, e.g. "(also: {0})".
/// With a resource key as the converter parameter, the format is the text of that key and every value is one of
/// its arguments: ConverterParameter="geometryDetails_parts_format" with two values gives "Part 2 of 5".
/// </summary>
public class LocalizedFormatConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (parameter is string key && key.Length > 0)
            return FormatWithKey(key, values, culture);

        if (values is null || values.Length < 2)
            return string.Empty;

        var format = values[1] as string;

        if (string.IsNullOrEmpty(format))
            return values[0]?.ToString() ?? string.Empty;

        return string.Format(culture, format, values[0]);
    }

    private static string FormatWithKey(string key, object[] values, CultureInfo culture)
    {
        var format = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance[key];

        if (string.IsNullOrEmpty(format) || values is null)
            return string.Empty;

        try
        {
            return string.Format(culture, format, values);
        }
        catch (FormatException)
        {
            // a translation that asks for more values than were given: the text is still better than nothing
            return format;
        }
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
