using System.Globalization;
using System.Text.RegularExpressions;

using IRI.Maptor.Core.Common.Helpers;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

/// <summary>
/// Reads a feature id from what a user typed or pasted into a feature-id box: Persian or Arabic digits, spaces,
/// thousands separators, or a copied text whose only whole number is the id ("PipeLine — 241158", a copied
/// "Id ⇥ 241158" row). A text with no number, or with more than one, is not an id.
/// </summary>
public static class FeatureIdText
{
    private static readonly Regex _thousandsSeparator = new(@"(?<=[0-9])[,٬'](?=[0-9]{3}(?![0-9]))", RegexOptions.Compiled);

    private static readonly Regex _number = new("[0-9]+", RegexOptions.Compiled);

    public static bool TryParse(string? text, out long featureId)
    {
        featureId = 0;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var normalized = _thousandsSeparator.Replace(CoordinateTextParser.NormalizeDigits(text), string.Empty);

        var numbers = _number.Matches(normalized);

        return numbers.Count == 1
            && long.TryParse(numbers[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out featureId)
            && featureId > 0;
    }
}
