using System.Globalization;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Presentation.Blazor.FeatureTable;

/// <summary>
/// Turns one attribute value into the text a Persian reader sees. Shared by the attribute table and
/// by a host's identify card, so the same value never reads two ways on one page.
/// </summary>
public static class FeatureValueFormatter
{
    public const string EmptyText = "—";

    public static string Format(object? value) =>
        value switch
        {
            null => EmptyText,

            // Servers store UTC; the reader wants their own day, in the Persian calendar.
            DateTime date => (date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date).ToPersianDate(),

            IFormattable formattable => ToPersianDigits(formattable.ToString(null, CultureInfo.InvariantCulture)),

            _ => ToPersianDigits(value.ToString() ?? string.Empty),
        };

    public static string ToPersianDigits(int value) =>
        ToPersianDigits(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Digits only: the decimal point and every other character stay as they are.</summary>
    public static string ToPersianDigits(string value)
    {
        Span<char> buffer = value.Length <= 512 ? stackalloc char[value.Length] : new char[value.Length];

        for (var i = 0; i < value.Length; i++)
        {
            buffer[i] = value[i] is >= '0' and <= '9'
                ? (char)(value[i] - '0' + '۰')
                : value[i];
        }

        return new string(buffer);
    }
}
