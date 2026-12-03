using System;
using System.Text;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// Breaks a label's text into lines no wider than a given width, at its spaces. It does not know
/// fonts: the caller gives the function that measures a text.
/// </summary>
public static class LabelTextWrapper
{
    /// <summary>
    /// The text with a line break wherever a line would pass <paramref name="maxWidth"/>. Line
    /// breaks already in it are kept; a single word wider than the width stays whole, on its own line.
    /// </summary>
    public static string Wrap(string text, double maxWidth, Func<string, double> measureWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 0 || measureWidth is null)
            return text;

        var result = new StringBuilder();

        foreach (var line in text.Split('\n'))
        {
            if (result.Length > 0)
                result.Append('\n');

            if (line.IndexOf(' ') < 0 || measureWidth(line) <= maxWidth)
            {
                result.Append(line);
                continue;
            }

            var current = string.Empty;

            foreach (var word in line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var longer = current.Length == 0 ? word : current + " " + word;

                if (current.Length == 0 || measureWidth(longer) <= maxWidth)
                {
                    current = longer;
                    continue;
                }

                result.Append(current).Append('\n');

                current = word;
            }

            result.Append(current);
        }

        return result.ToString();
    }
}
