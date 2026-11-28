using System.Windows;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>
/// Options for the header row of a card (<c>IRI.Maptor.Styles.Expander.Card</c>), set on the Expander.
/// </summary>
/// <remarks>
/// <see cref="IsCompactProperty"/>: a 24 px header row with smaller text and side padding, instead of 32 px. For a
/// card whose header holds controls rather than a title and whose body needs every row it can get (the attribute
/// table, whose header holds the tabs of the open tables; 2026-11-29).
/// </remarks>
public static class CardHeader
{
    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached(
        "IsCompact", typeof(bool), typeof(CardHeader), new PropertyMetadata(false));

    public static bool GetIsCompact(DependencyObject element) => (bool)element.GetValue(IsCompactProperty);

    public static void SetIsCompact(DependencyObject element, bool value) => element.SetValue(IsCompactProperty, value);
}
