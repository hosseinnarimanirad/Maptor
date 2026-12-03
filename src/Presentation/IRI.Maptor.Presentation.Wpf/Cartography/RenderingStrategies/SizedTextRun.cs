using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Wpf.Cartography;

/// <summary>
/// One piece of a label written in two sizes (see <c>VisualParameters.SmallTextMarker</c>): a
/// stretch of text and whether it is the small size.
/// </summary>
internal readonly struct SizedTextRun
{
    public SizedTextRun(string text, bool isSmall)
    {
        Text = text;
        IsSmall = isSmall;
    }

    public string Text { get; }

    public bool IsSmall { get; }

    /// <summary>
    /// Cuts a text at its markers. It starts full size and changes size at each marker; the markers
    /// are left out. A text with no marker, or no marker to look for, is one full-size run.
    /// </summary>
    public static List<SizedTextRun> Split(string text, char? marker)
    {
        var runs = new List<SizedTextRun>();

        if (!marker.HasValue || text.IndexOf(marker.Value) < 0)
        {
            runs.Add(new SizedTextRun(text, false));

            return runs;
        }

        var isSmall = false;

        var from = 0;

        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] != marker.Value)
                continue;

            if (i > from)
                runs.Add(new SizedTextRun(text.Substring(from, i - from), isSmall));

            isSmall = !isSmall;

            from = i + 1;
        }

        return runs;
    }
}
